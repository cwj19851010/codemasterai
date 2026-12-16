use chrono::{SecondsFormat, Utc};
use regex::Regex;
use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use std::{
    fs,
    io::{BufRead, BufReader, Write},
    path::PathBuf,
    process::{Child, ChildStdin, Command, Stdio},
    sync::{
        atomic::{AtomicBool, Ordering},
        mpsc::{self, RecvTimeoutError},
        Arc, LazyLock, Mutex,
    },
    thread,
    time::{Duration, Instant, SystemTime},
};
use tauri::{AppHandle, Emitter, Manager, State};

const DEFAULT_SERVER_BASE_URL: &str = "https://www.codemasterai.top";
const CLIENT_CONFIG_FILE_NAME: &str = "client-config.json";
const DIAGNOSTIC_LOG_RETENTION_DAYS: u64 = 14;
const AGENT_CHAT_TIMEOUT_SECONDS: u64 = 300;
const DEFAULT_SIDECAR_TIMEOUT_SECONDS: u64 = 300;

static DIAGNOSTIC_CLEANUP_COMPLETED: AtomicBool = AtomicBool::new(false);
static BEARER_TOKEN_PATTERN: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(r"(?i)Bearer\s+[A-Za-z0-9._~+/=-]+").expect("valid bearer token pattern")
});
static SENSITIVE_ASSIGNMENT_PATTERN: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(
        r#"(?i)(?<prefix>["']?(?:access[_-]?token|token|api[_-]?key|password|pwd|secret|authorization|connection[_-]?string)["']?\s*[:=]\s*["']?)[^"'\s,;}]+["']?"#,
    )
    .expect("valid sensitive assignment pattern")
});
static URI_CREDENTIAL_PATTERN: LazyLock<Regex> =
    LazyLock::new(|| Regex::new(r"://[^/@\s:]+:[^/@\s]+@").expect("valid URI credential pattern"));

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ClientConfigFile {
    server_base_url: String,
}

#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
struct ClientConfigResult {
    config: ClientConfigFile,
    file_path: String,
}

#[derive(Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct ClientDiagnosticEvent {
    level: Option<String>,
    event: String,
    message: Option<String>,
    request_id: Option<String>,
    transport_id: Option<String>,
    execution_id: Option<String>,
    action: Option<String>,
    stage: Option<String>,
    duration_ms: Option<u64>,
}

#[tauri::command]
fn client_diagnostic(app: AppHandle, entry: ClientDiagnosticEvent) -> Result<(), String> {
    let mut fields = serde_json::Map::new();
    insert_sanitized_string(&mut fields, "message", entry.message);
    insert_sanitized_string(&mut fields, "requestId", entry.request_id);
    insert_sanitized_string(&mut fields, "transportId", entry.transport_id);
    insert_sanitized_string(&mut fields, "executionId", entry.execution_id);
    insert_sanitized_string(&mut fields, "action", entry.action);
    insert_sanitized_string(&mut fields, "stage", entry.stage);
    if let Some(duration_ms) = entry.duration_ms {
        fields.insert("durationMs".to_string(), json!(duration_ms));
    }

    append_diagnostic_log(
        &app,
        entry.level.as_deref().unwrap_or("information"),
        &entry.event,
        Value::Object(fields),
    )
}

#[tauri::command]
fn get_diagnostic_log_directory(app: AppHandle) -> Result<String, String> {
    let directory = diagnostic_log_directory(&app)?;
    fs::create_dir_all(&directory)
        .map_err(|error| format!("Failed to create diagnostic log directory: {error}"))?;
    Ok(directory.to_string_lossy().into_owned())
}

#[tauri::command]
fn open_diagnostic_log_directory(app: AppHandle) -> Result<String, String> {
    let directory = diagnostic_log_directory(&app)?;
    fs::create_dir_all(&directory)
        .map_err(|error| format!("Failed to create diagnostic log directory: {error}"))?;

    #[cfg(target_os = "windows")]
    let mut command = Command::new("explorer");
    #[cfg(target_os = "macos")]
    let mut command = Command::new("open");
    #[cfg(target_os = "linux")]
    let mut command = Command::new("xdg-open");

    command
        .arg(&directory)
        .spawn()
        .map_err(|error| format!("Failed to open diagnostic log directory: {error}"))?;
    Ok(directory.to_string_lossy().into_owned())
}

fn diagnostic_log_directory(app: &AppHandle) -> Result<PathBuf, String> {
    app.path()
        .app_local_data_dir()
        .map(|path| path.join("logs"))
        .map_err(|error| format!("Failed to resolve diagnostic log directory: {error}"))
}

fn append_diagnostic_log(
    app: &AppHandle,
    level: &str,
    event: &str,
    fields: Value,
) -> Result<(), String> {
    let directory = diagnostic_log_directory(app)?;
    fs::create_dir_all(&directory)
        .map_err(|error| format!("Failed to create diagnostic log directory: {error}"))?;
    cleanup_expired_diagnostic_logs(&directory);

    let now = Utc::now();
    let path = directory.join(format!("client-{}.jsonl", now.format("%Y%m%d")));
    let entry = json!({
        "timestamp": now.to_rfc3339_opts(SecondsFormat::Millis, true),
        "level": normalize_level(level),
        "source": "tauri-client",
        "event": event.trim(),
        "processId": std::process::id(),
        "fields": fields
    });
    let mut file = fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(&path)
        .map_err(|error| format!("Failed to open diagnostic log: {error}"))?;
    writeln!(file, "{entry}").map_err(|error| format!("Failed to write diagnostic log: {error}"))
}

fn cleanup_expired_diagnostic_logs(directory: &PathBuf) {
    if DIAGNOSTIC_CLEANUP_COMPLETED.swap(true, Ordering::Relaxed) {
        return;
    }

    let cutoff = SystemTime::now()
        .checked_sub(Duration::from_secs(
            DIAGNOSTIC_LOG_RETENTION_DAYS * 24 * 60 * 60,
        ))
        .unwrap_or(SystemTime::UNIX_EPOCH);
    let Ok(entries) = fs::read_dir(directory) else {
        return;
    };

    for entry in entries.flatten() {
        let path = entry.path();
        let Some(name) = path.file_name().and_then(|value| value.to_str()) else {
            continue;
        };
        if !(name.starts_with("client-") || name.starts_with("local-agent-"))
            || !name.ends_with(".jsonl")
        {
            continue;
        }
        let Ok(modified) = entry.metadata().and_then(|metadata| metadata.modified()) else {
            continue;
        };
        if modified < cutoff {
            let _ = fs::remove_file(path);
        }
    }
}

fn normalize_level(level: &str) -> &'static str {
    match level.trim().to_ascii_lowercase().as_str() {
        "debug" => "debug",
        "warning" | "warn" => "warning",
        "error" => "error",
        _ => "information",
    }
}

fn sanitize_diagnostic_text(value: &str) -> String {
    let sanitized = BEARER_TOKEN_PATTERN.replace_all(value, "Bearer [REDACTED]");
    let sanitized = SENSITIVE_ASSIGNMENT_PATTERN.replace_all(&sanitized, "${prefix}[REDACTED]");
    let sanitized = URI_CREDENTIAL_PATTERN.replace_all(&sanitized, "://[REDACTED]@");
    sanitized.chars().take(12_000).collect()
}

fn insert_sanitized_string(
    fields: &mut serde_json::Map<String, Value>,
    name: &str,
    value: Option<String>,
) {
    if let Some(value) = value.filter(|value| !value.trim().is_empty()) {
        fields.insert(name.to_string(), json!(sanitize_diagnostic_text(&value)));
    }
}

#[tauri::command]
fn load_client_config() -> Result<ClientConfigResult, String> {
    let path = resolve_client_config_path()?;
    let config = if path.exists() {
        let content = fs::read_to_string(&path)
            .map_err(|error| format!("Failed to read client config: {error}"))?;
        serde_json::from_str::<ClientConfigFile>(&content)
            .map_err(|error| format!("Invalid client config JSON: {error}"))?
    } else {
        let config = ClientConfigFile {
            server_base_url: DEFAULT_SERVER_BASE_URL.to_string(),
        };
        if let Err(error) = write_client_config(&path, &config) {
            eprintln!("Failed to create client config beside executable: {error}");
        }
        config
    };

    Ok(ClientConfigResult {
        config,
        file_path: path.to_string_lossy().into_owned(),
    })
}

#[tauri::command]
fn save_client_config(config: ClientConfigFile) -> Result<ClientConfigResult, String> {
    let server_base_url = config.server_base_url.trim().trim_end_matches('/');
    if !(server_base_url.starts_with("http://") || server_base_url.starts_with("https://")) {
        return Err("Server address must start with http:// or https://".to_string());
    }

    let normalized = ClientConfigFile {
        server_base_url: server_base_url.to_string(),
    };
    let path = resolve_client_config_path()?;
    write_client_config(&path, &normalized)?;

    Ok(ClientConfigResult {
        config: normalized,
        file_path: path.to_string_lossy().into_owned(),
    })
}

fn resolve_client_config_path() -> Result<PathBuf, String> {
    let executable = std::env::current_exe()
        .map_err(|error| format!("Failed to resolve client executable path: {error}"))?;
    let executable_dir = executable
        .parent()
        .ok_or_else(|| "Client executable directory is unavailable".to_string())?;
    Ok(executable_dir.join(CLIENT_CONFIG_FILE_NAME))
}

fn write_client_config(path: &PathBuf, config: &ClientConfigFile) -> Result<(), String> {
    let content = serde_json::to_string_pretty(config)
        .map_err(|error| format!("Failed to serialize client config: {error}"))?;
    fs::write(path, format!("{content}\n"))
        .map_err(|error| format!("Failed to write client config: {error}"))
}

#[derive(Default)]
struct SidecarControl {
    child: Mutex<Option<Arc<Mutex<Child>>>>,
}

#[derive(Default)]
struct SidecarState {
    child: Option<Arc<Mutex<Child>>>,
    stdin: Option<ChildStdin>,
    receiver: Option<mpsc::Receiver<String>>,
}

#[tauri::command]
async fn codegen_execution(
    app: AppHandle,
    state: State<'_, Arc<Mutex<SidecarState>>>,
    control: State<'_, Arc<SidecarControl>>,
    request: Value,
) -> Result<Value, String> {
    let app = app.clone();
    let state = state.inner().clone();
    let control = control.inner().clone();

    tauri::async_runtime::spawn_blocking(move || {
        execute_sidecar_request(&app, &state, &control, request)
    })
    .await
    .map_err(|error| error.to_string())?
}

#[tauri::command]
fn cancel_codegen_execution(
    app: AppHandle,
    control: State<'_, Arc<SidecarControl>>,
) -> Result<bool, String> {
    let process_id = control.cancel()?;
    let cancelled = process_id.is_some();
    let _ = append_diagnostic_log(
        &app,
        if cancelled { "warning" } else { "information" },
        "sidecar.request.cancelled",
        json!({ "processId": process_id, "cancelled": cancelled }),
    );
    Ok(cancelled)
}

fn execute_sidecar_request(
    app: &AppHandle,
    state: &Arc<Mutex<SidecarState>>,
    control: &Arc<SidecarControl>,
    mut request: Value,
) -> Result<Value, String> {
    let id = ensure_request_id(&mut request);
    let action = request
        .get("action")
        .and_then(Value::as_str)
        .unwrap_or("unknown")
        .to_string();
    let business_request_id = request
        .get("payload")
        .and_then(|payload| payload.get("requestId"))
        .and_then(Value::as_str)
        .map(str::to_string);
    let project_id = request
        .get("payload")
        .and_then(|payload| payload.get("projectId").or_else(|| payload.get("id")))
        .cloned()
        .unwrap_or(Value::Null);
    let started = Instant::now();
    let _ = append_diagnostic_log(
        app,
        "information",
        "sidecar.request.started",
        json!({
            "transportId": id,
            "requestId": business_request_id,
            "action": action,
            "projectId": project_id
        }),
    );

    let result: Result<Value, String> = (|| -> Result<Value, String> {
        let mut guard = state
            .lock()
            .map_err(|_| "Sidecar state lock failed".to_string())?;
        guard.ensure_started(app, control)?;

        let stdin = guard
            .stdin
            .as_mut()
            .ok_or_else(|| "Sidecar stdin is unavailable".to_string())?;

        let line = serde_json::to_string(&request).map_err(|error| error.to_string())?;
        stdin
            .write_all(line.as_bytes())
            .and_then(|_| stdin.write_all(b"\n"))
            .and_then(|_| stdin.flush())
            .map_err(|error| format!("Failed to write sidecar request: {error}"))?;

        loop {
            let received = guard
                .receiver
                .as_ref()
                .ok_or_else(|| "Sidecar stdout receiver is unavailable".to_string())?
                .recv_timeout(sidecar_timeout(&action));
            let line = match received {
                Ok(line) => line,
                Err(RecvTimeoutError::Timeout) => {
                    guard.terminate(app, control, "request-timeout");
                    return Err(format!(
                        "Agent request produced no output for {} seconds; no pending metadata change was executed and the local Agent was restarted",
                        sidecar_timeout(&action).as_secs()
                    ));
                }
                Err(RecvTimeoutError::Disconnected) => {
                    guard.terminate(app, control, "response-channel-disconnected");
                    return Err("Sidecar response channel disconnected".to_string());
                }
            };

            let response: Value = match serde_json::from_str(&line) {
                Ok(value) => value,
                Err(_) => continue,
            };

            if response
                .get("id")
                .and_then(Value::as_str)
                .map(|response_id| response_id == id)
                .unwrap_or(false)
            {
                if is_progress_frame(&response) {
                    if let Err(error) = app.emit("codegen-execution-progress", response.clone()) {
                        let _ = append_diagnostic_log(
                            app,
                            "warning",
                            "sidecar.progress.emit_failed",
                            json!({
                                "transportId": id,
                                "action": action,
                                "message": error.to_string()
                            }),
                        );
                    }
                    continue;
                }
                break Ok(response);
            }

            let _ = append_diagnostic_log(
                app,
                "warning",
                "sidecar.response.discarded",
                json!({
                    "transportId": id,
                    "responseId": response.get("id").and_then(Value::as_str)
                }),
            );
        }
    })();

    let duration_ms = started.elapsed().as_millis() as u64;
    match &result {
        Ok(response) => {
            let success = response
                .get("success")
                .and_then(Value::as_bool)
                .unwrap_or(true);
            let message = response
                .get("message")
                .and_then(Value::as_str)
                .filter(|_| !success)
                .map(sanitize_diagnostic_text);
            let _ = append_diagnostic_log(
                app,
                if success { "information" } else { "warning" },
                if success {
                    "sidecar.request.completed"
                } else {
                    "sidecar.request.rejected"
                },
                json!({
                    "transportId": id,
                    "requestId": business_request_id,
                    "action": action,
                    "projectId": project_id,
                    "durationMs": duration_ms,
                    "success": success,
                    "message": message
                }),
            );
        }
        Err(error) => {
            let _ = append_diagnostic_log(
                app,
                "error",
                "sidecar.request.failed",
                json!({
                    "transportId": id,
                    "requestId": business_request_id,
                    "action": action,
                    "projectId": project_id,
                    "durationMs": duration_ms,
                    "message": sanitize_diagnostic_text(error)
                }),
            );
        }
    }

    result
}

impl SidecarState {
    fn ensure_started(
        &mut self,
        app: &AppHandle,
        control: &Arc<SidecarControl>,
    ) -> Result<(), String> {
        if let Some(child) = self.child.clone() {
            let status = child
                .lock()
                .map_err(|_| "Sidecar process lock failed".to_string())?
                .try_wait()
                .map_err(|error| error.to_string())?;
            if status.is_none() {
                return Ok(());
            }
            let _ = append_diagnostic_log(
                app,
                "warning",
                "sidecar.process.exited",
                json!({ "status": status.map(|value| value.to_string()) }),
            );
            self.clear_handles(control);
        }

        let sidecar_path = resolve_sidecar_path(app)?;
        let log_directory = diagnostic_log_directory(app)?;
        let module_directory = app
            .path()
            .resource_dir()
            .map_err(|error| format!("Failed to resolve bundled module directory: {error}"))?
            .join("modules");
        let _ = append_diagnostic_log(
            app,
            "information",
            "sidecar.process.starting",
            json!({
                "path": sidecar_path.to_string_lossy(),
                "logDirectory": log_directory.to_string_lossy(),
                "moduleDirectory": module_directory.to_string_lossy()
            }),
        );
        let mut sidecar_command = Command::new(&sidecar_path);
        sidecar_command
            .arg("--stdio")
            .env("CODEMASTER_LOCAL_AGENT_LOG_DIR", &log_directory)
            .env("CODEMASTER_LOCAL_AGENT_MODULE_PATHS", &module_directory)
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::piped());

        // LocalAgent is a console-subsystem .NET executable. When a packaged
        // Windows GUI client starts it, Windows may otherwise create a visible
        // console window even though all standard streams are redirected.
        // CREATE_NO_WINDOW keeps the sidecar headless while preserving stdio.
        #[cfg(target_os = "windows")]
        {
            use std::os::windows::process::CommandExt;

            const CREATE_NO_WINDOW: u32 = 0x08000000;
            sidecar_command.creation_flags(CREATE_NO_WINDOW);
        }

        let mut child = sidecar_command
            .spawn()
            .map_err(|error| format!("Failed to start CodeMaster sidecar: {error}"))?;
        let process_id = child.id();

        let stdin = child
            .stdin
            .take()
            .ok_or_else(|| "Failed to open sidecar stdin".to_string())?;
        let stdout = child
            .stdout
            .take()
            .ok_or_else(|| "Failed to open sidecar stdout".to_string())?;
        let stderr = child
            .stderr
            .take()
            .ok_or_else(|| "Failed to open sidecar stderr".to_string())?;

        let (sender, receiver) = mpsc::channel();
        thread::spawn(move || {
            let reader = BufReader::new(stdout);
            for line in reader.lines().map_while(Result::ok) {
                if sender.send(line).is_err() {
                    break;
                }
            }
        });

        let stderr_app = app.clone();
        thread::spawn(move || {
            let reader = BufReader::new(stderr);
            for line in reader.lines().map_while(Result::ok) {
                let _ = append_diagnostic_log(
                    &stderr_app,
                    "warning",
                    "sidecar.stderr",
                    json!({ "message": sanitize_diagnostic_text(&line) }),
                );
            }
        });

        let child = Arc::new(Mutex::new(child));
        control.set_child(child.clone());
        self.child = Some(child);
        self.stdin = Some(stdin);
        self.receiver = Some(receiver);

        let _ = append_diagnostic_log(
            app,
            "information",
            "sidecar.process.started",
            json!({ "processId": process_id }),
        );

        Ok(())
    }

    fn terminate(&mut self, app: &AppHandle, control: &Arc<SidecarControl>, reason: &str) {
        let child = self.child.take();
        self.stdin = None;
        self.receiver = None;
        control.clear_child(child.as_ref());

        let mut process_id = None;
        let mut kill_error = None;
        if let Some(child) = child {
            if let Ok(mut child) = child.lock() {
                process_id = Some(child.id());
                match child.try_wait() {
                    Ok(Some(_)) => {}
                    Ok(None) => {
                        if let Err(error) = child.kill() {
                            kill_error = Some(error.to_string());
                        }
                        let _ = child.wait();
                    }
                    Err(error) => kill_error = Some(error.to_string()),
                }
            }
        }

        let _ = append_diagnostic_log(
            app,
            if kill_error.is_some() {
                "error"
            } else {
                "warning"
            },
            "sidecar.process.terminated",
            json!({
                "processId": process_id,
                "reason": reason,
                "message": kill_error
            }),
        );
    }

    fn clear_handles(&mut self, control: &Arc<SidecarControl>) {
        let child = self.child.take();
        self.stdin = None;
        self.receiver = None;
        control.clear_child(child.as_ref());
    }
}

impl SidecarControl {
    fn set_child(&self, child: Arc<Mutex<Child>>) {
        if let Ok(mut current) = self.child.lock() {
            *current = Some(child);
        }
    }

    fn clear_child(&self, expected: Option<&Arc<Mutex<Child>>>) {
        let Ok(mut current) = self.child.lock() else {
            return;
        };
        let should_clear = match (expected, current.as_ref()) {
            (Some(expected), Some(current)) => Arc::ptr_eq(expected, current),
            (Some(_), None) => false,
            (None, _) => true,
        };
        if should_clear {
            *current = None;
        }
    }

    fn cancel(&self) -> Result<Option<u32>, String> {
        let child = self
            .child
            .lock()
            .map_err(|_| "Sidecar control lock failed".to_string())?
            .take();
        let Some(child) = child else {
            return Ok(None);
        };

        let mut child = child
            .lock()
            .map_err(|_| "Sidecar process lock failed".to_string())?;
        let process_id = child.id();
        if child
            .try_wait()
            .map_err(|error| error.to_string())?
            .is_none()
        {
            child
                .kill()
                .map_err(|error| format!("Failed to cancel sidecar process: {error}"))?;
            let _ = child.wait();
        }
        Ok(Some(process_id))
    }
}

impl Drop for SidecarState {
    fn drop(&mut self) {
        if let Some(child) = self.child.take() {
            if let Ok(mut child) = child.lock() {
                if child.try_wait().ok().flatten().is_none() {
                    let _ = child.kill();
                    let _ = child.wait();
                }
            }
        }
    }
}

fn sidecar_timeout(action: &str) -> Duration {
    Duration::from_secs(if action.eq_ignore_ascii_case("agentChat") {
        AGENT_CHAT_TIMEOUT_SECONDS
    } else {
        DEFAULT_SIDECAR_TIMEOUT_SECONDS
    })
}

fn ensure_request_id(request: &mut Value) -> String {
    let existing_id = request
        .get("id")
        .and_then(Value::as_str)
        .filter(|id| !id.is_empty())
        .map(str::to_string);

    if let Some(id) = existing_id {
        return id;
    }

    let id = format!(
        "{}-{}",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .map(|duration| duration.as_nanos())
            .unwrap_or_default()
    );

    if let Some(object) = request.as_object_mut() {
        object.insert("id".to_string(), json!(id));
    }

    id
}

fn is_progress_frame(response: &Value) -> bool {
    response
        .get("frameType")
        .and_then(Value::as_str)
        .map(|frame_type| frame_type == "progress")
        .unwrap_or(false)
}

fn resolve_sidecar_path(app: &AppHandle) -> Result<PathBuf, String> {
    let names = [
        platform_binary_name("codemaster-local-agent"),
        format!(
            "codemaster-local-agent-{}{}",
            target_triple(),
            std::env::consts::EXE_SUFFIX
        ),
    ];

    if let Ok(resource_dir) = app.path().resource_dir() {
        for name in names.iter() {
            let path = resource_dir.join(name);
            if path.exists() {
                return Ok(path);
            }
        }
    }

    let binaries_dir = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("binaries");
    for name in names.iter() {
        let path = binaries_dir.join(name);
        if path.exists() {
            return Ok(path);
        }
    }

    Err(format!(
        "CodeMaster sidecar was not found. Expected one of: {}",
        names.join(", ")
    ))
}

fn platform_binary_name(name: &str) -> String {
    format!("{name}{}", std::env::consts::EXE_SUFFIX)
}

fn target_triple() -> &'static str {
    match (std::env::consts::OS, std::env::consts::ARCH) {
        ("windows", "x86_64") => "x86_64-pc-windows-msvc",
        ("windows", "aarch64") => "aarch64-pc-windows-msvc",
        ("macos", "x86_64") => "x86_64-apple-darwin",
        ("macos", "aarch64") => "aarch64-apple-darwin",
        ("linux", "x86_64") => "x86_64-unknown-linux-gnu",
        ("linux", "aarch64") => "aarch64-unknown-linux-gnu",
        _ => "unknown",
    }
}

fn main() {
    tauri::Builder::default()
        .plugin(tauri_plugin_updater::Builder::new().build())
        .manage(Arc::new(Mutex::new(SidecarState::default())))
        .manage(Arc::new(SidecarControl::default()))
        .invoke_handler(tauri::generate_handler![
            codegen_execution,
            cancel_codegen_execution,
            client_diagnostic,
            get_diagnostic_log_directory,
            open_diagnostic_log_directory,
            load_client_config,
            save_client_config
        ])
        .run(tauri::generate_context!())
        .expect("error while running CodeMaster desktop client");
}

#[cfg(test)]
mod tests {
    use super::{is_progress_frame, sanitize_diagnostic_text, sidecar_timeout};
    use serde_json::json;

    #[test]
    fn sanitize_diagnostic_text_redacts_common_secret_formats() {
        let value =
            "Bearer abc.def token=plain apiKey=provider-secret https://user:pass@example.com";
        let sanitized = sanitize_diagnostic_text(value);

        assert!(sanitized.contains("Bearer [REDACTED]"));
        assert!(sanitized.contains("token=[REDACTED]"));
        assert!(sanitized.contains("apiKey=[REDACTED]"));
        assert!(sanitized.contains("https://[REDACTED]@example.com"));
        assert!(!sanitized.contains("abc.def"));
        assert!(!sanitized.contains("provider-secret"));
    }

    #[test]
    fn agent_chat_timeout_is_bounded_without_shortening_build_operations() {
        assert_eq!(300, sidecar_timeout("agentChat").as_secs());
        assert_eq!(300, sidecar_timeout("buildProject").as_secs());
    }

    #[test]
    fn only_progress_frames_are_forwarded_before_final_response() {
        assert!(is_progress_frame(&json!({
            "id": "transport-id",
            "frameType": "progress",
            "event": "text_delta"
        })));
        assert!(!is_progress_frame(&json!({
            "id": "transport-id",
            "success": true
        })));
    }
}
