namespace CodeMaster.Application.Dtos.Auth;

/// <summary>
/// 登录请求DTO
/// </summary>
public class LoginDto
{
    /// <summary>
    /// 用户名
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// 密码
    /// </summary>
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// 登录响应DTO
/// </summary>
public class LoginResultDto
{
    /// <summary>
    /// 访问令牌
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>
    /// 令牌类型
    /// </summary>
    public string TokenType { get; set; } = "Bearer";

    /// <summary>
    /// 过期时间（秒）
    /// </summary>
    public int ExpiresIn { get; set; }

    /// <summary>
    /// 用户信息
    /// </summary>
    public UserInfoDto? UserInfo { get; set; }

    /// <summary>
    /// 注册成功后自动发放的 MCP token（仅注册接口返回；明文只出现这一次）。
    /// </summary>
    public string? McpToken { get; set; }

    /// <summary>
    /// MCP token 短前缀，便于在个人中心识别这一条。
    /// </summary>
    public string? McpTokenPrefix { get; set; }
}
