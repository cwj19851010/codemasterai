<template>
  <el-drawer
    v-model="visible"
    :size="embedded ? '100%' : '560px'"
    direction="rtl"
    :modal="!embedded"
    :append-to-body="!embedded"
    :show-close="false"
    :with-header="!embedded"
    :class="['codemaster-agent-drawer', { 'is-embedded': embedded }]"
  >
    <template #header>
      <div class="drawer-header">
        <div>
          <div class="drawer-title">CodeMaster Agent</div>
          <div class="drawer-subtitle">项目建模与代码生成助手</div>
        </div>
        <div class="drawer-actions">
          <el-tooltip v-if="tauriClient" content="打开 Agent 日志" placement="bottom">
            <el-button text circle aria-label="打开 Agent 日志" :icon="FolderOpened" @click="openDiagnosticLogs" />
          </el-tooltip>
          <el-tooltip v-if="!embedded" content="最大化到 Agent 工作台" placement="bottom">
            <el-button text circle aria-label="最大化到 Agent 工作台" :icon="FullScreen" @click="openWorkspace" />
          </el-tooltip>
          <el-tooltip content="新对话" placement="bottom">
            <el-button text circle aria-label="新对话" :icon="EditPen" @click="startNewConversation" />
          </el-tooltip>
          <el-tooltip content="模型配置" placement="bottom">
            <el-button text circle aria-label="模型配置" :icon="Setting" @click="providerDialogVisible = true" />
          </el-tooltip>
          <el-button text circle aria-label="关闭 AI 助手" :icon="Close" @click="visible = false" />
        </div>
      </div>
    </template>

    <div class="agent-layout" :class="{ 'is-embedded': embedded }">
      <div class="context-panel">
        <div v-if="!embedded" class="context-field project-field">
          <span class="context-label">所属项目</span>
          <el-select
            v-model="selectedProjectId"
            filterable
            placeholder="请选择项目"
            style="width: 100%"
            @change="handleProjectChange"
          >
            <el-option
              v-for="project in projects"
              :key="project.id"
              :label="project.displayName || project.projectName"
              :value="project.id"
            >
              <div class="project-option">
                <span>{{ project.displayName || project.projectName }}</span>
                <small>{{ project.projectName }}</small>
              </div>
            </el-option>
          </el-select>
        </div>

        <div class="context-field provider-field">
          <span class="context-label">模型</span>
          <el-select
            v-if="enabledProviders.length"
            v-model="selectedProviderId"
            style="width: 100%"
            :disabled="sending || confirmingWorkPlan || applyingWorkPlanMetadata"
            @change="handleProviderChange"
          >
            <el-option
              v-for="provider in enabledProviders"
              :key="provider.id"
              :label="provider.name"
              :value="provider.id"
            >
              <div class="provider-option">
                <span>{{ provider.name }}</span>
                <small>{{ provider.modelName }}</small>
              </div>
            </el-option>
          </el-select>
          <el-button v-else type="primary" plain style="width: 100%" @click="providerDialogVisible = true">
            请先配置模型
          </el-button>
        </div>

        <div v-if="selectedProjectId && !embedded" class="conversation-field">
          <el-select
            v-model="activeConversationId"
            class="conversation-select"
            placeholder="新对话"
            clearable
            style="width: 100%"
            @change="handleConversationChange"
          >
            <el-option
              v-for="conversation in conversations"
              :key="conversation.id"
              :label="conversation.title"
              :value="conversation.id"
            />
          </el-select>
          <el-tooltip v-if="activeConversationId" content="删除当前对话" placement="bottom">
            <el-button
              class="conversation-delete"
              text
              circle
              aria-label="删除当前对话"
              :icon="Delete"
              @click="archiveCurrentConversation"
            />
          </el-tooltip>
        </div>

      </div>

      <div
        ref="messagePanelRef"
        class="message-panel"
        @scroll.passive="onMessagePanelScroll"
        @wheel.passive="onUserScrollWheel"
        @touchmove.passive="onUserScrollTouchMove"
        @pointerdown.passive="onMessagePanelPointerDown"
        @keydown="onMessagePanelKeydown"
      >
        <div v-if="!selectedProjectId" class="empty-state">
          <el-icon><FolderOpened /></el-icon>
          <span>输入需求，自动创建新项目开始对话；或先选择已有项目</span>
          <el-button type="primary" @click="openCreateWizard">创建项目</el-button>
        </div>
        <div v-else-if="enabledProviders.length === 0" class="empty-state">
          <el-icon><Connection /></el-icon>
          <span>请先配置模型</span>
          <el-button type="primary" @click="providerDialogVisible = true">配置模型</el-button>
        </div>
        <template v-else>
          <div v-if="messages.length === 0" class="empty-state compact">
            <el-icon><ChatDotRound /></el-icon>
            <span>可以开始描述需求了</span>
          </div>

          <template v-for="item in conversationTimeline" :key="item.key">
            <div
              v-if="item.kind === 'message'"
              class="message-row"
              :class="item.value.role"
            >
              <div class="message-role">{{ item.value.role === 'user' ? '你' : isRequestFailure(item.value) ? '执行错误' : 'Agent' }}</div>
              <div class="message-bubble" :class="{ streaming: item.value.isStreaming }">
                <span v-if="item.value.content">{{ item.value.content }}</span>
                <div v-if="item.value.attachments?.length" class="message-attachments">
                  <span
                    v-for="attachment in item.value.attachments"
                    :key="attachment.token"
                    class="message-attachment-chip"
                    :title="`${attachment.name}（${formatAttachmentSize(attachment)}）`"
                  >
                    <el-icon><Paperclip /></el-icon>
                    {{ attachment.name }}
                    <em>{{ formatAttachmentSize(attachment) }}</em>
                  </span>
                </div>
                <div v-if="item.value.warnings?.length" class="message-warnings">
                  <div
                    v-for="(warning, warningIndex) in item.value.warnings"
                    :key="`warning-${warningIndex}`"
                    class="message-warning"
                  >
                    <el-icon><InfoFilled /></el-icon>
                    <span>{{ warning }}</span>
                  </div>
                </div>
                <span v-if="item.value.isStreaming && item.value.content" class="stream-cursor"></span>
                <div v-if="item.value.streamStatus" class="stream-status">
                  <span class="stream-status-dot"></span>
                  {{ item.value.streamStatus }}
                </div>
                <div v-if="item.value.compileProgress?.active" class="compile-progress-panel">
                  <div class="compile-progress-header">
                    <span>业务计划编译</span>
                    <span>{{ item.value.compileProgress.percent }}%</span>
                  </div>
                  <el-progress
                    :percentage="item.value.compileProgress.percent"
                    :show-text="false"
                    :stroke-width="8"
                  />
                  <div class="compile-progress-message">
                    {{ item.value.compileProgress.message || item.value.compileProgress.stage }}
                  </div>
                  <div v-if="item.value.compileProgress.totalTasks" class="compile-progress-meta">
                    预计任务数：{{ item.value.compileProgress.totalTasks }}
                    <span v-if="item.value.compileProgress.addedEntities"> · 已处理实体 {{ item.value.compileProgress.addedEntities }}</span>
                    <span v-if="item.value.compileProgress.addedViews"> · 已处理视图 {{ item.value.compileProgress.addedViews }}</span>
                  </div>
                </div>
                <div v-if="item.value.stageProgress?.length" class="stage-progress-panel">
                  <div class="stage-progress-title">阶段进度</div>
                  <ul class="stage-progress-list">
                    <li
                      v-for="stage in item.value.stageProgress"
                      :key="stage.key"
                      class="stage-progress-item"
                      :class="`stage-${stage.status}`"
                    >
                      <span class="stage-progress-dot" />
                      <span class="stage-progress-name">{{ stage.title }}</span>
                      <span class="stage-progress-status">{{ stageStatusLabel(stage.status) }}</span>
                    </li>
                  </ul>
                </div>
                <div v-if="item.value.taskProgress?.active" class="task-progress-panel">
                  <div class="task-progress-header">
                    <span>任务执行</span>
                    <span>{{ item.value.taskProgress.index || 1 }}/{{ item.value.taskProgress.total || '?' }}</span>
                  </div>
                  <div class="task-progress-title">{{ item.value.taskProgress.title || item.value.taskProgress.taskKey }}</div>
                  <el-progress
                    v-if="item.value.taskProgress.total"
                    :percentage="Math.round((item.value.taskProgress.index / item.value.taskProgress.total) * 100)"
                    :show-text="false"
                    :stroke-width="6"
                  />
                  <div v-if="item.value.taskProgress.errorMessage" class="task-progress-error">
                    {{ item.value.taskProgress.errorMessage }}
                  </div>
                </div>
                <div v-if="item.value.toolError" class="stream-tool-error">
                  <div class="tool-error-summary">
                    <el-icon class="tool-error-icon"><WarningFilled /></el-icon>
                    <span class="tool-error-title">
                      <template v-if="item.value.toolErrorDetail?.stageLabel">
                        {{ item.value.toolErrorDetail.stageLabel }}阶段失败
                      </template>
                      <template v-else>工具调用失败</template>
                    </span>
                    <el-tag v-if="item.value.toolErrorDetail?.kindLabel" :type="item.value.toolErrorDetail.kindTone" size="small">
                      {{ item.value.toolErrorDetail.kindLabel }}
                    </el-tag>
                  </div>
                  <div class="tool-error-message">{{ item.value.toolError }}</div>
                  <div v-if="item.value.toolErrorDetail?.exceptionType" class="tool-error-meta">
                    <span><strong>异常:</strong> {{ item.value.toolErrorDetail.exceptionType }}</span>
                    <span v-if="item.value.toolErrorDetail.exceptionSource"><strong>位置:</strong> {{ item.value.toolErrorDetail.exceptionSource }}</span>
                    <span v-if="item.value.toolErrorDetail.attempt > 1"><strong>第 {{ item.value.toolErrorDetail.attempt }} 次重试</strong></span>
                  </div>
                  <div v-if="item.value.toolErrorDetail?.nextAction" class="tool-error-action">
                    <el-icon><InfoFilled /></el-icon>
                    <span>{{ item.value.toolErrorDetail.nextAction }}</span>
                  </div>
                  <div v-if="item.value.toolErrorDetail?.stackSnippet" class="tool-error-stack">
                    <el-button size="small" link @click="toggleStack(item.value)">
                      {{ item.value.toolErrorDetail.stackOpen ? '收起堆栈' : '查看堆栈' }}
                    </el-button>
                    <pre v-if="item.value.toolErrorDetail.stackOpen">{{ item.value.toolErrorDetail.stackSnippet }}</pre>
                  </div>
                  <div class="tool-error-actions">
                    <el-button size="small" link @click="copyFailureDiagnostic(item.value)">
                      <el-icon><DocumentCopy /></el-icon>
                      复制诊断
                    </el-button>
                    <el-button size="small" link @click="clearToolError(item.value)">关闭</el-button>
                  </div>
                </div>
                <div v-if="isRequestFailure(item.value)" class="request-failure-actions">
                  <el-tag :type="requestFailureStatus(item.value) === 'Resolved' ? 'success' : 'danger'" size="small">
                    {{ requestFailureStatus(item.value) === 'Resolved' ? '重试后已恢复' : '本次请求未完成' }}
                  </el-tag>
                  <el-button v-if="requestFailureStatus(item.value) !== 'Resolved'" size="small" :disabled="sending || !canSend" @click="retryRequestFailure(item.value)">重试本次请求</el-button>
                </div>
              </div>
              <time>{{ formatTime(item.value.createTime) }}</time>
            </div>

            <div v-else-if="item.kind === 'work-plan-approval'" class="approval-card work-plan-confirmation">
              <div class="work-plan-confirmation-header">
                <div>
                  <strong>完整方案已准备</strong>
                  <span>确认后将按任务依赖顺序执行</span>
                </div>
                <div class="work-plan-change-summary">
                  <el-tag type="success" size="small">新增 {{ workPlan.changeSummary?.added || 0 }}</el-tag>
                  <el-tag type="primary" size="small">修改 {{ workPlan.changeSummary?.updated || 0 }}</el-tag>
                  <el-tag type="danger" size="small">删除 {{ workPlan.changeSummary?.deleted || 0 }}</el-tag>
                </div>
              </div>
              <div v-if="workPlanChanges.length" class="work-plan-change-list">
                <div v-for="change in workPlanChanges" :key="change.changeId" class="work-plan-change-item">
                  <div class="work-plan-change-main">
                    <el-tag :type="changeOperationType(change.operation)" size="small">
                      {{ changeOperationLabel(change.operation) }}
                    </el-tag>
                    <span class="work-plan-change-resource">{{ changeResourceLabel(change.resourceType) }}</span>
                    <strong>{{ changeDisplayTitle(change) }}</strong>
                  </div>
                  <div class="work-plan-change-fields">
                    <span v-if="changeTechnicalName(change)">字段名：{{ changeTechnicalName(change) }}</span>
                    <span v-if="changeDisplayName(change)">显示名称：{{ changeDisplayName(change) }}</span>
                    <span v-if="changeBusinessDescription(change)">业务说明：{{ changeBusinessDescription(change) }}</span>
                    <span v-if="changeDataType(change)">类型：{{ changeDataType(change) }}</span>
                    <span v-if="changeControlType(change)">控件：{{ changeControlType(change) }}</span>
                  </div>
                  <details v-if="change.differences || change.impacts" class="work-plan-change-details">
                    <summary>查看修改前后与影响</summary>
                    <pre>{{ formatJsonValue({ differences: change.differences, impacts: change.impacts }) }}</pre>
                  </details>
                </div>
              </div>
              <details class="work-plan-standard-json">
                <summary>查看将被确认的完整 JSON</summary>
                <pre>{{ formatJsonValue(workPlan.standardJson) }}</pre>
              </details>
              <div class="approval-actions">
                <span>确认一次后，后续任务会按依赖自动执行。</span>
                <el-button
                  type="primary"
                  :loading="confirmingWorkPlan"
                  :disabled="!workPlan.contentHash"
                  @click="confirmCurrentWorkPlan"
                >确认并开始执行</el-button>
              </div>
            </div>

            <div v-else-if="item.kind === 'approval'" class="approval-card">
              <div class="approval-header">
                <div>
                  <strong>{{ toolTitle(item.value.toolName) }}</strong>
                  <span>{{ approvalStatusLabel(item.value.status) }}</span>
                </div>
                <div class="approval-status-tags">
                  <el-tag v-if="!item.isCurrentPlan" size="small" type="info">历史变更</el-tag>
                  <el-tag size="small" type="warning">
                    {{ approvalStatusLabel(item.value.status) }}
                  </el-tag>
                </div>
              </div>
              <div v-if="item.isCurrentPlan && item.value.toolName === 'project_change_set'" class="change-set-overview">
                <strong>{{ changeSetOverview(item.value.inputJson).summary || '项目建模变更' }}</strong>
                <div class="change-set-counts">
                  <el-tag size="small">模块 {{ changeSetOverview(item.value.inputJson).modules }}</el-tag>
                  <el-tag size="small">实体 {{ changeSetOverview(item.value.inputJson).entities }}</el-tag>
                  <el-tag size="small">字段 {{ changeSetOverview(item.value.inputJson).fields }}</el-tag>
                  <el-tag size="small">关系 {{ changeSetOverview(item.value.inputJson).relations }}</el-tag>
                  <el-tag v-if="changeSetOverview(item.value.inputJson).dictionaries" size="small" type="info">
                    字典 {{ changeSetOverview(item.value.inputJson).dictionaries }}
                  </el-tag>
                  <el-tag v-if="changeSetOverview(item.value.inputJson).updates" size="small" type="warning">
                    更新 {{ changeSetOverview(item.value.inputJson).updates }}
                  </el-tag>
                  <el-tag v-if="changeSetOverview(item.value.inputJson).deletes" size="small" type="danger">
                    删除 {{ changeSetOverview(item.value.inputJson).deletes }}
                  </el-tag>
                  <el-tag v-if="changeSetOverview(item.value.inputJson).generationMode !== 'None'" size="small" type="success">
                    {{ changeSetOverview(item.value.inputJson).generationMode === 'Full' ? '全量生成' : '增量生成' }}
                  </el-tag>
                </div>
              </div>
              <div v-else-if="item.isCurrentPlan && item.value.toolName === 'project_work_batch'" class="change-set-overview">
                <strong>{{ workPlan?.activeBatch?.title || '当前阶段批量生成' }}</strong>
                <div class="change-set-counts">
                  <el-tag size="small">任务 {{ workPlan?.activeBatch?.taskIds?.length || 0 }}</el-tag>
                  <el-tag size="small" type="info">{{ workPlan?.activeBatch?.executionLocation || 'Client' }}</el-tag>
                  <el-tag size="small" type="info">{{ approvalStatusLabel(item.value.status) }}</el-tag>
                </div>
              </div>
              <div v-else-if="item.isCurrentPlan && isUiCompositionApproval(item.value.toolName)" class="change-set-overview">
                <strong>{{ compositionOverview(item.value.toolName, item.value.inputJson).summary }}</strong>
                <div class="change-set-counts">
                  <el-tag
                    v-for="tag in compositionOverview(item.value.toolName, item.value.inputJson).tags"
                    :key="tag"
                    size="small"
                  >{{ tag }}</el-tag>
                </div>
              </div>
              <details class="approval-details">
                <summary>查看完整变更</summary>
                <pre>{{ formatToolInput(item.value.inputJson) }}</pre>
              </details>
              <div class="approval-actions">
                <span>{{ approvalActionHint(item.value.status) }}</span>
                <el-button
                  v-if="item.value.status === 'PendingApproval'"
                  :loading="approvalLoadingId === item.value.id"
                  @click="rejectApproval(item.value)"
                >拒绝</el-button>
                <el-button
                  v-if="item.value.status === 'PendingApproval' || item.value.status === 'Approved'"
                  type="primary"
                  :loading="approvalLoadingId === item.value.id || isMetadataApplicationRunning(item.value.id)"
                  :disabled="item.value.status === 'Executing'"
                  @click="approveApproval(item.value)"
                >
                  {{ item.value.status === 'PendingApproval'
                    ? '确认并开始执行'
                    : (item.value.status === 'Approved' && !isMetadataApplicationRunning(item.value.id)
                        ? '继续执行'
                        : '正在执行') }}
                </el-button>
              </div>
            </div>

            <div v-else class="execution-error-card">
              <div class="approval-header">
                <div>
                  <strong>{{ toolTitle(item.value.toolName) }}</strong>
                  <span>{{ item.value.errorMessage || '执行失败' }}</span>
                </div>
                <el-tag size="small" type="danger">执行失败</el-tag>
              </div>
              <details v-if="item.value.outputJson" class="approval-details">
                <summary>查看错误详情</summary>
                <pre>{{ formatToolInput(item.value.outputJson) }}</pre>
              </details>
            </div>
          </template>

          <section v-if="workPlan" class="work-plan-panel" aria-label="项目任务列表">
            <div class="work-plan-header">
              <div>
                <strong>{{ workPlan.title }}</strong>
                <span>{{ workPlan.completedTasks }}/{{ workPlan.totalTasks }} 个任务完成</span>
              </div>
              <div class="work-plan-tags">
                <el-tag
                  size="small"
                  :type="agentPhaseType(currentAgentPhase)"
                  :title="agentPhaseLabel(currentAgentPhase)"
                  data-testid="agent-phase-tag"
                >{{ agentPhaseLabel(currentAgentPhase) }}</el-tag>
                <el-tag size="small" :type="workPlanStatusType(workPlan.status)">{{ workPlanStatusLabel(workPlan.status) }}</el-tag>
              </div>
            </div>
            <el-progress
              :percentage="workPlanProgress"
              :show-text="false"
              :status="workPlan.status === 'Failed' ? 'exception' : undefined"
            />
            <el-button
              v-if="workPlanCanResume"
              class="work-plan-resume"
              type="primary"
              plain
              :loading="applyingWorkPlanMetadata"
              @click="applyConfirmedWorkPlanMetadata"
            >继续执行任务</el-button>
            <div v-if="currentWorkTask" class="work-plan-current-task" aria-live="polite">
              <span class="work-plan-current-task-label">当前执行任务</span>
              <strong>{{ currentWorkTask.title }}</strong>
              <span>{{ taskStatusLabel(currentWorkTask.status) }}</span>
            </div>
            <div v-if="workPlan.repairPolicy?.canInspectCodeMasterSource" class="work-repair-policy">
              <el-tag size="small" type="warning">测试源码修复已授权</el-tag>
              <span>仅允许结构化补丁和服务器验证配置</span>
            </div>
            <div v-for="stage in workPlan.stages" :key="stage.id || stage.stageKey" class="work-stage">
              <div class="work-stage-header">
                <span class="work-stage-title">{{ stage.title }}</span>
                <span class="work-stage-count">{{ stage.completedTasks }}/{{ stage.totalTasks }}</span>
              </div>
              <div v-for="task in stage.tasks" :key="task.id || task.taskKey" class="work-task">
                <div class="work-task-row">
                  <span class="work-task-state" :class="`state-${String(task.status).toLowerCase()}`">
                    {{ taskStatusLabel(task.status) }}
                  </span>
                  <span class="work-task-title">{{ task.title }}</span>
                  <span v-if="task.unmetDependencyTaskKeys?.length" class="work-task-lock">
                    等待 {{ task.unmetDependencyTaskKeys.join('、') }}
                  </span>
                  <span
                    v-else-if="task.lastDiagnosis"
                    class="work-task-diagnosis"
                  >{{ task.lastDiagnosis }}</span>
                  <el-button
                    v-if="task.status === 'Failed'"
                    class="work-task-retry"
                    size="small"
                    type="primary"
                    plain
                    :loading="retryingTaskId === task.id"
                    :title="task.lastDiagnosis || '修复后重新执行该任务'"
                    @click="retryFailedTask(task)"
                  >修复并重试</el-button>
                </div>
                <details v-if="task.lastAttempt?.evidence" class="work-task-evidence">
                  <summary>
                    查看失败证据
                    <el-tag size="small" type="danger">
                      {{ failureCategoryLabel(task.lastAttempt.evidence.category) }}
                    </el-tag>
                  </summary>
                  <p>{{ task.lastAttempt.evidence.summary }}</p>
                  <ul v-if="task.lastAttempt.evidence.supportingEvidence?.length">
                    <li v-for="item in task.lastAttempt.evidence.supportingEvidence" :key="item">{{ item }}</li>
                  </ul>
                  <pre v-if="task.lastAttempt.evidence.diagnosticOutput">{{ task.lastAttempt.evidence.diagnosticOutput }}</pre>
                </details>
                <details v-if="task.lastAttempt?.repair" class="work-task-repair">
                  <summary>
                    源码修复记录
                    <el-tag size="small" :type="task.lastAttempt.repair.validationPassed ? 'success' : 'danger'">
                      {{ task.lastAttempt.repair.validationPassed ? '验证通过' : '验证未通过' }}
                    </el-tag>
                  </summary>
                  <p v-if="task.lastAttempt.repair.rationale">{{ task.lastAttempt.repair.rationale }}</p>
                  <p>Profile: {{ task.lastAttempt.repair.validationProfile }}</p>
                  <p v-if="task.lastAttempt.repair.diffSummary">{{ task.lastAttempt.repair.diffSummary }}</p>
                  <pre v-if="task.lastAttempt.repair.validationOutput">{{ task.lastAttempt.repair.validationOutput }}</pre>
                </details>
              </div>
            </div>
          </section>

          <div v-if="sending" class="typing-row">
            <template v-if="!streamingMessageVisible">
              <span></span><span></span><span></span>
            </template>
            <el-button
              v-if="canStopAgentRequest"
              class="stop-agent-button"
              text
              type="danger"
              @click="stopCurrentAgentRequest"
            >
              停止
            </el-button>
          </div>

          <div ref="messageEndRef" class="message-end-anchor" aria-hidden="true"></div>
        </template>
      </div>

      <div class="composer">
        <div v-if="pendingAttachments.length" class="composer-attachments">
          <el-tag
            v-for="attachment in pendingAttachments"
            :key="attachment.token"
            size="small"
            type="info"
            effect="plain"
            closable
            @close="removePendingAttachment(attachment.token)"
          >
            {{ attachment.name }} · {{ formatAttachmentSize(attachment) }}
          </el-tag>
        </div>
        <el-input
          v-model="draft"
          type="textarea"
          :rows="embedded ? 5 : 3"
          resize="none"
          maxlength="4000"
          :placeholder="agentModeCopyText.placeholder"
          :disabled="!canSend"
          @keydown.ctrl.enter.prevent="handleSend"
        />
        <div class="composer-footer">
          <div class="composer-footer-left">
            <el-button
              text
              :icon="Paperclip"
              :loading="uploadingAttachments"
              :disabled="!canSend || uploadingAttachments"
              title="上传 .md / .txt 需求文档，随本条消息一起交给 Agent"
              @click="triggerAttachmentPick"
            >
              文档
            </el-button>
            <span>{{ isCodeModeActive ? 'Ctrl + Enter' : agentModeCopyText.emptyTip }}</span>
          </div>
          <el-button
            type="primary"
            :icon="Promotion"
            :loading="sending"
            :disabled="!canSend || !draft.trim()"
            @click="handleSend"
          >
            发送
          </el-button>
        </div>
        <input
          ref="attachmentInputRef"
          class="composer-file-input"
          type="file"
          :accept="ATTACHMENT_ACCEPT"
          multiple
          @change="handleAttachmentPick"
        />
      </div>

      <!-- The whole delivery flow. Steps 1-2 happen in the conversation, steps 3-4 are manual
           buttons that run the generator and the migration for the selected project, so the
           Agent never looks like the thing that writes code. -->
      <div class="agent-flow">
        <div class="agent-flow-steps">
          <span class="flow-step is-here">1 发送需求</span>
          <span class="flow-arrow">→</span>
          <span class="flow-step is-here">2 生成数据关系</span>
          <span class="flow-arrow">→</span>
          <span class="flow-step is-here">3 生成代码</span>
          <span class="flow-arrow">→</span>
          <span class="flow-step is-here">4 迁移数据库</span>
          <span class="flow-note">3、4 需手动点击执行</span>
        </div>
        <div class="agent-flow-row">
          <span class="generate-action-tip">{{ generateActionTip }}</span>
          <div class="agent-flow-actions">
            <el-button
              v-if="!isCodeModeActive"
              size="small"
              type="primary"
              :icon="MagicStick"
              :loading="switchingMode"
              :disabled="!canSwitchToCodeMode || sending"
              @click="handleStartGeneration"
            >
              生成数据关系
            </el-button>
            <el-button
              size="small"
              type="success"
              :loading="generatingProjectCode"
              :disabled="!canRunProjectAction"
              @click="handleGenerateProjectCode"
            >
              生成代码
            </el-button>
            <el-button
              size="small"
              type="warning"
              :loading="migratingDatabase"
              :disabled="!canRunProjectAction"
              @click="handleMigrateDatabase"
            >
              迁移数据库
            </el-button>
          </div>
        </div>
      </div>
    </div>

    <provider-settings-dialog
      v-model="providerDialogVisible"
      :providers="providers"
      @refresh="loadProviders"
    />
    <project-create-wizard
      v-model="wizardVisible"
      @initialized="handleWizardInitialized"
    />
  </el-drawer>
</template>

<script setup>
import { computed, h, nextTick, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import {
  ChatDotRound,
  Close,
  Connection,
  Delete,
  DocumentCopy,
  EditPen,
  FolderOpened,
  FullScreen,
  InfoFilled,
  MagicStick,
  Paperclip,
  Promotion,
  Setting,
  WarningFilled
} from '@element-plus/icons-vue'
import { buildProject, testProject, enhanceUiPage, getList as getProjectList, migrateDatabase } from '@/api/codegen/project'
import { takePendingDraft } from './wizardDraft'
import { buildConversationTimeline } from './conversationTimeline'
import {
  AGENT_MODE,
  DEFAULT_AGENT_MODE,
  agentModeCopy,
  isCodeMode,
  normalizeAgentMode
} from './agentMode'
import {
  DEFAULT_AGENT_WORKFLOW_MODE,
  executionProgressKey,
  normalizeWorkflowMode,
  selectCurrentWorkTask
} from './workflowMode'
import request from '@/utils/request'
import {
  generateCode,
  generateIncrementalCode,
  generateSmartCode,
  generateProjectCode,
  generateProjectIncrementalCode,
  generateProjectSmartCode
} from '@/api/codegen/moduleEntity'
import {
  approveTool,
  cancelAgentRequest,
  completeToolClientActions,
  confirmWorkPlan,
  createConversation,
  deleteConversation,
  executeApprovedTool,
  getConversations,
  getActiveWorkPlan,
  getMessages,
  getProviders,
  getToolExecutions,
  isClientTimeout,
  rejectTool,
  resumeWorkPlan,
  retryWorkPlanTask,
  streamMessage,
  switchAgentMode,
  updateConversationPreferences,
  updateConversationProvider,
  uploadAgentAttachment
} from '@/api/agent'
import ProviderSettingsDialog from './ProviderSettingsDialog.vue'
import ProjectCreateWizard from './ProjectCreateWizard.vue'
import { isRequestFailure, requestFailureStatus, requestOutcome, keepRequestFailure, resolveRequestFailure } from './requestFailure'
import {
  cancelLocalCodegenExecution,
  executeCodegenAction,
  invalidateLocalAgentContext,
  isCodeMasterClient,
  openClientDiagnosticLogDirectory,
  writeClientDiagnostic
} from '@/utils/codegenExecution'
import { isTauriRuntime } from '@/utils/tauriBridge'
import { isNearBottom } from './chatScroll'

const props = defineProps({
  modelValue: { type: Boolean, default: false },
  // Embedded mode renders the same conversation surface as a block that fills its parent,
  // used by the full-page Agent workspace. Project and conversation pickers move to the
  // page shell in that mode, so the internal ones are hidden to avoid duplicated controls.
  embedded: { type: Boolean, default: false }
})

const emit = defineEmits(['update:modelValue'])
const router = useRouter()

const visible = ref(props.embedded || props.modelValue)
const projects = ref([])
const providers = ref([])
const conversations = ref([])
const messages = ref([])
const toolExecutions = ref([])
const workPlan = ref(null)
const selectedProjectId = ref('')
const selectedProviderId = ref('')
const activeConversationId = ref('')
const workflowMode = ref(DEFAULT_AGENT_WORKFLOW_MODE)
const autoApproveApprovals = ref(false)
// The mode the user is working in. It is persisted on the conversation by the server, so
// reloading the drawer or switching machines keeps the same page. Requirements is the safe
// default: nothing generates code until the user presses the generate action.
const agentMode = ref(DEFAULT_AGENT_MODE)
const switchingMode = ref(false)
// Steps 3 and 4 of the delivery flow. They run the generator and the migration for the selected
// project and are only ever started by the user pressing the button.
const generatingProjectCode = ref(false)
const migratingDatabase = ref(false)
const draft = ref('')
// Documents staged for the next message. They are uploaded immediately (so the server owns
// the bytes) but only reach the model when the message that carries them is sent.
const MAX_MESSAGE_ATTACHMENTS = 5
// Images are accepted too. Whether the selected model can actually read them is decided by the
// server, which explains the situation instead of failing the turn.
const ATTACHMENT_ACCEPT = '.md,.markdown,.txt,.text,.png,.jpg,.jpeg,.webp,.gif'
const pendingAttachments = ref([])
const uploadingAttachments = ref(false)
const attachmentInputRef = ref(null)
const sending = ref(false)
const retryRequestId = ref('')
const retryContent = ref('')
let workPlanPollTimer = null
let workPlanPollBusy = false
const providerDialogVisible = ref(false)
const wizardVisible = ref(false)
const pendingDraft = ref('')
const approvalLoadingId = ref('')
const metadataApplicationIds = ref(new Set())
const retryingTaskId = ref('')
const confirmingWorkPlan = ref(false)
const applyingWorkPlanMetadata = ref(false)
const automaticApprovalRunning = ref(false)
const automaticClientRecoveryRunning = ref(false)
const automaticPlanRepairKeys = ref(new Set())
const cancelRequested = ref(false)
const serverAbortController = ref(null)
const activeServerRequest = ref(null)
const messagePanelRef = ref()
const messageEndRef = ref()
// Auto-scroll follows new streaming content only while the user is already near the bottom.
// Scrolling up to read history turns following off; scrolling back down turns it on again.
let followBottom = true
// Programmatic scrolling also emits `scroll`; suppress those events so they cannot be
// mistaken for a user scrolling away from the bottom.
let programmaticScrollDepth = 0
const clientMode = isCodeMasterClient()
const tauriClient = isTauriRuntime()
const executionMode = clientMode ? 'Local' : 'Server'
const enabledProviders = computed(() => providers.value.filter(item =>
  item.isEnabled && (item.executionMode !== 'Local' || clientMode)
))
const selectedProvider = computed(() => providers.value.find(item => item.id === selectedProviderId.value))
const localAgentRequest = computed(() => tauriClient && selectedProvider.value?.executionMode === 'Local')
const canStopAgentRequest = computed(() => localAgentRequest.value || Boolean(activeServerRequest.value))
const pendingApprovals = computed(() => toolExecutions.value.filter(item =>
  item.status === 'PendingApproval' || item.status === 'Approved' ||
  item.status === 'Executing' || item.status === 'AwaitingClientExecution'
))
const currentPlanApprovals = computed(() => {
  if (!workPlan.value) return []
  return pendingApprovals.value.filter(item =>
    String(item.workPlanId || '') === String(workPlan.value.id) &&
    (!workPlan.value.activeBatchId || String(item.workBatchId || '') === String(workPlan.value.activeBatchId))
  )
})
const workPlanProgress = computed(() => {
  const total = Number(workPlan.value?.totalTasks || 0)
  return total ? Math.round(Number(workPlan.value.completedTasks || 0) * 100 / total) : 0
})
const workPlanChanges = computed(() => (workPlan.value?.stages || []).flatMap(stage =>
  (stage.tasks || []).flatMap(task => (task.changes || []).map(change => ({
    ...change,
    stageTitle: stage.title,
    taskTitle: task.title
  })))
))
const workPlanCanConfirm = computed(() => Boolean(workPlan.value?.requiresConfirmation))
// Auto-execution is deliberately disabled: a plan may only run after the user confirms it by
// hand. The switch was removed from the UI, and this stays false so an old conversation that
// still has the preference stored cannot resume automatic approval either.
const autoApprovalEnabled = computed(() => false)
// Doc phase 6: distinct agent phase tag (WaitingModel / WaitingUser / Blocked / Completed).
const currentAgentPhase = computed(() => deriveAgentPhase(
  workPlan.value,
  sending,
  pendingApprovals.value.length
))
const workPlanCanResume = computed(() => Boolean(
  workPlan.value?.status === 'Active' &&
  Number(workPlan.value?.completedTasks || 0) < Number(workPlan.value?.totalTasks || 0) &&
  (!workPlan.value?.activeBatchId || !workPlan.value?.activeBatch?.toolExecutionId)
))
const currentWorkTask = computed(() => selectCurrentWorkTask(workPlan.value))
const failedExecutions = computed(() => toolExecutions.value
  .filter(item => item.status === 'Failed')
)
const conversationTimeline = computed(() => buildConversationTimeline({
  messages: messages.value,
  pendingApprovals: pendingApprovals.value,
  failedExecutions: failedExecutions.value,
  currentPlanApprovalIds: new Set(currentPlanApprovals.value.map(item => String(item.id))),
  workPlanApproval: workPlanCanConfirm.value ? workPlan.value : null
}))
const approvalScrollSignature = computed(() => [
  ...conversationTimeline.value.map(item => `${item.key}:${item.value.status || ''}`)
].join('|'))
const streamingMessageVisible = computed(() => messages.value.some(message => message.isStreaming))
const canSend = computed(() => Boolean(selectedProviderId.value && !sending.value))
const isCodeModeActive = computed(() => isCodeMode(agentMode.value))
const agentModeCopyText = computed(() => agentModeCopy(agentMode.value))
// Generation only makes sense once the user has actually described something. Without this
// the button would happily start a run built from an empty conversation.
const hasRequirementContent = computed(() => messages.value.some(message =>
  String(message.role || '').toLowerCase() === 'user' && String(message.content || '').trim()
))
const canSwitchToCodeMode = computed(() => Boolean(
  selectedProviderId.value && !switchingMode.value && hasRequirementContent.value
))
const selectedProject = computed(() => projects.value.find(
  item => String(item.id) === String(selectedProjectId.value)
))
// Steps 3 and 4 need a project and must not overlap with each other or with a running turn.
const canRunProjectAction = computed(() => Boolean(
  selectedProjectId.value && !sending.value && !generatingProjectCode.value && !migratingDatabase.value
))
const activeConversation = computed(() => conversations.value.find(
  item => String(item.id) === String(activeConversationId.value)
))
// True when the last successful generation is older than every requirement message. A re-run
// in that state would rebuild the same metadata and generate nothing, so the server refuses
// the switch until the client acknowledges it.
const hasNewRequirementSinceGeneration = computed(() => {
  const lastGeneratedAt = activeConversation.value?.lastGeneratedAt
  if (!lastGeneratedAt) return true
  const since = new Date(lastGeneratedAt).getTime()
  if (!Number.isFinite(since)) return true
  return messages.value.some(message => {
    if (String(message.role || '').toLowerCase() !== 'user') return false
    if (!String(message.content || '').trim()) return false
    const created = new Date(message.createTime || 0).getTime()
    return Number.isFinite(created) && created > since
  })
})
const lastGeneratedAtLabel = computed(() => {
  const value = activeConversation.value?.lastGeneratedAt
  if (!value) return ''
  const parsed = new Date(value)
  return Number.isFinite(parsed.getTime()) ? parsed.toLocaleString() : ''
})
// The button states what it will do instead of just saying "generate", because this is the
// one place the user knowingly authorizes writes.
const generateActionTip = computed(() => {
  if (!selectedProjectId.value) return '请先选择项目'
  if (!selectedProviderId.value) return '请先选择模型'
  if (isCodeModeActive.value) return '数据关系已写入项目，接着用右侧按钮生成代码、迁移数据库'
  if (!hasRequirementContent.value) return '请先描述需求，发送后即可生成数据关系'
  if (!hasNewRequirementSinceGeneration.value) {
    return `上次生成后没有新需求（${lastGeneratedAtLabel.value}），重新生成不会有变化`
  }
  return '把对话中确认的实体、字段和它们之间的关系写入项目'
})

const openDiagnosticLogs = async () => {
  try {
    const path = await openClientDiagnosticLogDirectory()
    if (path) ElMessage.success(`日志目录：${path}`)
  } catch (error) {
    ElMessage.error(error?.message || '无法打开 Agent 日志目录')
  }
}

watch(() => props.modelValue, value => {
  if (props.embedded) return
  visible.value = value
})
watch(approvalScrollSignature, () => scheduleScrollToBottom(), { flush: 'post' })
watch(visible, async value => {
  if (!props.embedded) emit('update:modelValue', value)
  if (!value) stopWorkPlanPolling()
  if (value) {
    await loadInitialData()
  }
})

const loadInitialData = async () => {
  const [projectData] = await Promise.all([getProjectList({}), loadProviders()])
  projects.value = Array.isArray(projectData) ? projectData : []
}

const loadProviders = async () => {
  providers.value = await getProviders(executionMode)
  const selectedExists = enabledProviders.value.some(item => item.id === selectedProviderId.value)
  if (!selectedExists) {
    const preferred = enabledProviders.value.find(item => item.isDefault) || enabledProviders.value[0]
    selectedProviderId.value = preferred?.id || ''
  }
}

const loadWorkPlan = async () => {
  if (!selectedProjectId.value) {
    workPlan.value = null
    return
  }
  try {
    workPlan.value = await getActiveWorkPlan(selectedProjectId.value)
  } catch {
    workPlan.value = null
  }
}

onMounted(async () => {
  // The drawer loads when it opens; an embedded instance is open from the first paint, so it
  // has to load by itself or the workspace page would stay empty.
  if (props.embedded) {
    await loadInitialData()
  }
})

const workPlanProgressStatus = plan => {
  if (!plan) return '正在等待任务计划…'
  const completed = Number(plan.completedTasks || 0)
  const total = Number(plan.totalTasks || 0)
  const task = selectCurrentWorkTask(plan)
  if (task?.title) {
    return `已完成 ${completed}/${total}，正在处理：${task.title}`
  }
  if (plan.status === 'Completed') return `全部 ${total} 个任务已完成`
  if (plan.status === 'Blocked' || plan.status === 'Failed') return `已完成 ${completed}/${total}，存在阻塞任务`
  return `已完成 ${completed}/${total}，正在准备下一项任务`
}

const stopWorkPlanPolling = () => {
  if (workPlanPollTimer) {
    clearInterval(workPlanPollTimer)
    workPlanPollTimer = null
  }
  workPlanPollBusy = false
}

const startWorkPlanPolling = streamingMessage => {
  stopWorkPlanPolling()
  if (!selectedProjectId.value || !streamingMessage) return

  const poll = async () => {
    if (workPlanPollBusy || !selectedProjectId.value || !sending.value) return
    workPlanPollBusy = true
    try {
      const latest = await getActiveWorkPlan(selectedProjectId.value)
      if (latest) {
        workPlan.value = latest
        streamingMessage.streamStatus = workPlanProgressStatus(latest)
      }
    } catch {
      // A transient status-poll failure must not interrupt the model request.
    } finally {
      workPlanPollBusy = false
    }
  }

  void poll()
  workPlanPollTimer = setInterval(() => { void poll() }, 1500)
}

const retryFailedTask = async task => {
  if (!workPlan.value || !task?.id || retryingTaskId.value) return
  // The server treats an empty signature as "no staleness check". Older failures may only
  // carry the signature on the evidence object, so try both before falling back to empty.
  const failureSignature = task.lastAttempt?.failureSignature ||
    task.lastAttempt?.evidence?.failureSignature || ''
  retryingTaskId.value = task.id
  try {
    workPlan.value = await retryWorkPlanTask(workPlan.value.id, task.id, failureSignature) || workPlan.value
    ElMessage.success('任务已修复并重新排队，正在继续执行')
  } catch (error) {
    ElMessage.error(error?.message || '任务修复重试失败')
    await loadWorkPlan()
    return
  } finally {
    retryingTaskId.value = ''
  }
  // Requeue only resets the task to Ready; the plan needs an explicit resume to run it.
  try {
    await applyConfirmedWorkPlanMetadata()
  } catch (error) {
    ElMessage.error(error?.message || '任务已重新排队，但自动继续失败，请点「继续执行任务」')
    await loadWorkPlan()
  }
}

const confirmCurrentWorkPlan = async () => {
  if (!workPlan.value?.id || !workPlan.value?.contentHash) return
  confirmingWorkPlan.value = true
  try {
    const confirmedResult = await confirmWorkPlan(workPlan.value.id, {
      expectedStructureVersion: workPlan.value.structureVersion,
      contentHash: workPlan.value.contentHash
    })
    const confirmed = confirmedResult?.plan || confirmedResult
    workPlan.value = confirmed
    ElMessage.success('方案已确认，正在按任务顺序执行')
    await applyConfirmedWorkPlanMetadata(confirmedResult?.execution || null)
  } catch (error) {
    if (isClientTimeout(error)) {
      // The confirm request may well have succeeded server-side. Do not report a failure and do
      // not re-confirm blindly: re-read the plan and let the normal advance loop pick it up.
      ElMessage.warning('方案已提交，服务端仍在执行（客户端已停止等待），进度会自动同步')
      await loadWorkPlan()
      if (autoApprovalEnabled.value) scheduleAutomaticApprovalProcessing()
      return
    }
    ElMessage.error(error?.message || '确认工作计划失败')
    await loadWorkPlan()
  } finally {
    confirmingWorkPlan.value = false
  }
}

const applyConfirmedWorkPlanMetadata = async initialExecution => {
  if (!workPlan.value?.id || applyingWorkPlanMetadata.value) return
  applyingWorkPlanMetadata.value = true
  try {
    await advanceConfirmedWorkPlan(initialExecution)
    await loadWorkPlan()
    if (workPlan.value?.status !== 'Completed') {
      if (hasBlockedPlanTask(workPlan.value)) {
        scheduleAutomaticPlanRepair()
        return
      }
      if (workPlan.value?.status === 'Blocked' || workPlan.value?.status === 'Failed') {
        ElMessage.warning('当前任务未完成，已保留在任务列表中；修复后会继续执行')
        scheduleAutomaticPlanRepair()
      }
      return
    }
    ElMessage.success('元数据已全部应用；源代码请在项目页面手动生成')
  } catch (error) {
    if (isClientTimeout(error)) {
      // The plan keeps advancing server-side after the browser stops waiting. Re-read it and let
      // the resume loop continue; only surface an error if the plan genuinely failed.
      ElMessage.warning('服务端仍在执行工作计划（客户端已停止等待），进度稍后自动同步')
      await loadWorkPlan()
      if (autoApprovalEnabled.value && workPlanCanResume.value) scheduleAutomaticApprovalProcessing()
      return
    }
    ElMessage.error(error?.message || '应用工作计划元数据失败')
    await loadWorkPlan()
  } finally {
    applyingWorkPlanMetadata.value = false
  }
}

const advanceConfirmedWorkPlan = async initialExecution => {
  let execution = initialExecution || null
  const processedExecutions = new Set()
  let consecutiveTimeouts = 0
  while (workPlan.value?.id) {
    if (execution) {
      const progressKey = executionProgressKey(execution)
      if (progressKey && processedExecutions.has(progressKey)) {
        await loadWorkPlan()
        return
      }
      if (progressKey) processedExecutions.add(progressKey)
      updateExecution(execution)
      if (execution.status === 'Failed')
        throw new Error(execution.errorMessage || '工作计划执行失败')
      if (execution.status === 'AwaitingClientExecution') {
        execution = await executeClientActions(execution)
        continue
      }
    }

    await loadWorkPlan()
    if (!workPlanCanResume.value) return
    let resumed
    try {
      resumed = await resumeWorkPlan(workPlan.value.id, activeConversationId.value)
      consecutiveTimeouts = 0
    } catch (error) {
      // A resume call that outlives the client budget is still running on the server. Drop our
      // handle on it, re-read the plan, and let the loop decide — never report it as a failure.
      if (!isClientTimeout(error)) throw error
      consecutiveTimeouts += 1
      if (consecutiveTimeouts > 3) throw error
      execution = null
      continue
    }
    if (resumed?.plan) workPlan.value = resumed.plan
    execution = resumed?.execution || null
    if (!execution) {
      await loadWorkPlan()
      return
    }
  }
}

const handleProjectChange = async () => {
  activeConversationId.value = ''
  messages.value = []
  toolExecutions.value = []
  workPlan.value = null
  conversations.value = selectedProjectId.value
    ? await getConversations(selectedProjectId.value, executionMode)
    : []

  if (conversations.value.length > 0) {
    activeConversationId.value = conversations.value[0].id
    await loadConversation()
  } else {
    resetWorkflowPreferences()
    await loadWorkPlan()
  }
}

const handleProviderChange = async providerId => {
  if (!activeConversationId.value) return
  const conversation = conversations.value.find(item => item.id === activeConversationId.value)
  if (!conversation || String(conversation.providerId) === String(providerId)) return

  const previousProviderId = conversation.providerId
  try {
    const updated = await updateConversationProvider(activeConversationId.value, providerId)
    conversations.value = conversations.value.map(item =>
      String(item.id) === String(activeConversationId.value)
        ? { ...item, ...updated }
        : item
    )
    selectedProviderId.value = updated.providerId
    await loadConversation()
    ElMessage.success(`当前对话已切换到 ${selectedProvider.value?.name || '新模型'}`)
  } catch (error) {
    selectedProviderId.value = previousProviderId
    ElMessage.error(error?.message || '切换当前对话模型失败')
  }
}

const handleConversationChange = async () => {
  if (!activeConversationId.value) {
    messages.value = []
    toolExecutions.value = []
    resetWorkflowPreferences()
    await loadWorkPlan()
    return
  }

  const conversation = conversations.value.find(item => item.id === activeConversationId.value)
  if (conversation) {
    selectedProviderId.value = conversation.providerId
  }
  await loadConversation()
}

const loadConversation = async () => {
  if (!activeConversationId.value) return
  const [messageData, executionData] = await Promise.all([
    getMessages(activeConversationId.value),
    getToolExecutions(activeConversationId.value),
    loadWorkPlan()
  ])
  messages.value = messageData || []
  toolExecutions.value = executionData || []
  const conversation = conversations.value.find(item => String(item.id) === String(activeConversationId.value))
  if (conversation) {
    selectedProviderId.value = conversation.providerId
  }
  workflowMode.value = normalizeWorkflowMode(conversation?.workflowMode)
  agentMode.value = normalizeAgentMode(conversation?.agentMode)
  autoApproveApprovals.value = Boolean(conversation?.autoApproveApprovals)
  await scrollToBottom({ force: true })
  if (autoApprovalEnabled.value) scheduleAutomaticApprovalProcessing()
  scheduleAutomaticClientActionRecovery()
}

const resetWorkflowPreferences = () => {
  workflowMode.value = DEFAULT_AGENT_WORKFLOW_MODE
  agentMode.value = DEFAULT_AGENT_MODE
  autoApproveApprovals.value = false
}

const handleWorkflowPreferencesChange = async () => {
  workflowMode.value = normalizeWorkflowMode(workflowMode.value)
  if (!activeConversationId.value) return
  try {
    const conversation = await updateConversationPreferences(activeConversationId.value, {
      workflowMode: workflowMode.value,
      autoApproveApprovals: autoApproveApprovals.value
    })
    workflowMode.value = normalizeWorkflowMode(conversation?.workflowMode || workflowMode.value)
    autoApproveApprovals.value = Boolean(conversation?.autoApproveApprovals)
    conversations.value = conversations.value.map(item => String(item.id) === String(activeConversationId.value)
      ? { ...item, ...conversation }
      : item)
    ElMessage.success('Agent 工作模式已更新')
    if (autoApprovalEnabled.value) scheduleAutomaticApprovalProcessing()
  } catch (error) {
    ElMessage.error(error?.message || '更新 Agent 工作模式失败')
    await loadConversation()
  }
}

const ensureConversation = async () => {
  if (activeConversationId.value) return activeConversationId.value
  const conversation = await createConversation({
    projectId: selectedProjectId.value,
    providerId: selectedProviderId.value,
    workflowMode: workflowMode.value,
    agentMode: agentMode.value,
    autoApproveApprovals: autoApproveApprovals.value
  })
  activeConversationId.value = conversation.id
  workflowMode.value = normalizeWorkflowMode(conversation.workflowMode || workflowMode.value)
  agentMode.value = normalizeAgentMode(conversation.agentMode || agentMode.value)
  autoApproveApprovals.value = Boolean(conversation.autoApproveApprovals)
  conversations.value.unshift(conversation)
  return conversation.id
}

const openCreateWizard = () => {
  wizardVisible.value = true
}

const openWorkspace = () => {
  visible.value = false
  router.push('/agent/workspace')
}

const handleWizardInitialized = async (projectId) => {
  const queuedDraft = takePendingDraft(pendingDraft)
  wizardVisible.value = false
  projects.value = await getProjectList({}) || []
  selectedProjectId.value = String(projectId)
  await handleProjectChange()
  if (queuedDraft) {
    draft.value = queuedDraft
    await handleSend()
  }
}

watch(wizardVisible, value => {
  if (!value && pendingDraft.value) {
    draft.value = pendingDraft.value
    pendingDraft.value = ''
  }
})

const applyAgentResult = async (result, requestId) => {
  if (isRequestFailure(result?.message)) {
    const error = new Error(result.message.content)
    error.agentTerminal = true
    throw error
  }
  messages.value = resolveRequestFailure(messages.value, requestId)
  // Warnings are explanations, not failures: the turn succeeded, but the user must know that
  // something was left out (for example images the model cannot read).
  const assistantMessage = Array.isArray(result?.warnings) && result.warnings.length
    ? { ...result.message, warnings: result.warnings }
    : { ...result.message }
  const assistantIndex = messages.value.findIndex(message =>
    message.role === 'assistant' && message.requestId === requestId
  )
  if (assistantIndex >= 0) {
    // Preserve frontend-only transient progress state from the streaming message
    // so that compile / stage / task progress panels remain visible after the
    // server-side message replaces the local placeholder.
    const oldMessage = messages.value[assistantIndex]
    if (oldMessage.compileProgress) assistantMessage.compileProgress = oldMessage.compileProgress
    if (oldMessage.stageProgress?.length) assistantMessage.stageProgress = oldMessage.stageProgress
    if (oldMessage.taskProgress) assistantMessage.taskProgress = oldMessage.taskProgress
    messages.value[assistantIndex] = assistantMessage
  } else {
    messages.value.push(assistantMessage)
  }
  if (Array.isArray(result.pendingApprovals)) {
    const otherExecutions = toolExecutions.value.filter(item =>
      item.status !== 'PendingApproval' && item.status !== 'AwaitingClientExecution'
    )
    toolExecutions.value = [...otherExecutions, ...result.pendingApprovals]
  }
  await loadWorkPlan()
  try {
    conversations.value = await getConversations(selectedProjectId.value, executionMode)
  } catch {
    // The saved assistant message is authoritative even when refreshing the list fails.
  }
  retryRequestId.value = ''
  retryContent.value = ''
  await scrollToBottom({ force: true })
  if (autoApprovalEnabled.value) scheduleAutomaticApprovalProcessing()
}

const waitForServerCompletion = async (conversationId, requestId, streamingMessage) => {
  const deadline = Date.now() + 10 * 60 * 1000
  if (streamingMessage) {
    streamingMessage.streamStatus = '连接已中断，后台 Agent 仍在继续处理…'
  }

  while (Date.now() < deadline) {
    if (cancelRequested.value) return null
    try {
      const serverMessages = await getMessages(conversationId)
      const assistant = requestOutcome(serverMessages || [], requestId)
      if (assistant) {
        const executions = await getToolExecutions(conversationId)
        return {
          message: assistant,
          pendingApprovals: (executions || []).filter(item =>
            item.status === 'PendingApproval' || item.status === 'AwaitingClientExecution'
          )
        }
      }
    } catch {
      // A transient poll failure should not restart the model request.
    }
    await new Promise(resolve => setTimeout(resolve, 1500))
  }
  return null
}

/**
 * A client-side timeout means "we stopped waiting", not "the server failed".
 *
 * The backend keeps executing the request after axios aborts, so the only correct reaction is
 * to stop treating the aborted promise as the source of truth and poll the persisted execution
 * instead. Returns the settled execution, or `null` if it never left a transient state.
 */
const waitForExecutionSettled = async (executionId, { timeoutMs = 10 * 60 * 1000, intervalMs = 2000 } = {}) => {
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    await new Promise(resolve => setTimeout(resolve, intervalMs))
    if (cancelRequested.value) return null
    try {
      const executions = await getToolExecutions(activeConversationId.value)
      const current = (executions || []).find(item => String(item.id) === String(executionId))
      if (!current) continue
      toolExecutions.value = executions
      updateExecution(current)
      // Executing/Approved are the server's in-flight states; anything else is a real outcome.
      if (!['Executing', 'Approved'].includes(current.status)) return current
    } catch {
      // A transient poll failure says nothing about the run itself — keep waiting.
    }
  }
  return null
}

const persistAgentMode = async (target, force = false) => {
  // A conversation is only created on the first message, so a mode chosen before that is
  // carried into createConversation instead of needing its own request.
  if (!activeConversationId.value) {
    agentMode.value = target
    return true
  }
  const conversation = await switchAgentMode(activeConversationId.value, target, force)
  agentMode.value = normalizeAgentMode(conversation?.agentMode || target)
  conversations.value = conversations.value.map(item =>
    String(item.id) === String(activeConversationId.value)
      ? { ...item, agentMode: agentMode.value, lastGeneratedAt: conversation?.lastGeneratedAt }
      : item
  )
  return true
}

/**
 * The single authorization action in the workflow. Everything before it is read-only, so
 * this confirmation is the one place the user knowingly hands over write access. The server
 * independently refuses the switch when the conversation holds no requirement.
 */
const handleStartGeneration = async () => {
  if (!canSwitchToCodeMode.value || sending.value) return

  // Ask once more when nothing new arrived, because a re-run would not change anything.
  let force = false
  if (!hasNewRequirementSinceGeneration.value) {
    try {
      await ElMessageBox.confirm(
        `上次生成时间是 ${lastGeneratedAtLabel.value}，此后没有新的需求内容，强制重新生成不会带来变化。确定继续吗？`,
        '没有检测到新需求',
        { type: 'warning', confirmButtonText: '仍然生成', cancelButtonText: '返回需求设计' }
      )
    } catch {
      return
    }
    force = true
  }

  try {
    await ElMessageBox.confirm(
      '接下来会把对话中确认的实体、字段和它们之间的关系写入项目。这一步会真正修改项目，代码不会在这里生成。确定继续吗？',
      '确认生成数据关系',
      { type: 'warning', confirmButtonText: '开始写入', cancelButtonText: '再想想' }
    )
  } catch {
    return
  }

  try {
    switchingMode.value = true
    await persistAgentMode(AGENT_MODE.CODE, force)
  } catch (error) {
    ElMessage.error(error?.message || '切换到结构生成页失败')
    return
  } finally {
    switchingMode.value = false
  }

  // Code mode is the authorization itself, so this message starts the real work without
  // asking the user to confirm again.
  await handleSend('确认，按已讨论的需求生成数据关系')
}

const selectedProjectName = () => selectedProject.value?.displayName ||
  selectedProject.value?.projectName ||
  '当前项目'

/**
 * Step 3. The Agent only maintains metadata, so the code itself is produced by the generator
 * the user starts here for the whole project.
 */
const handleGenerateProjectCode = async () => {
  if (!canRunProjectAction.value) return

  const projectName = selectedProjectName()
  try {
    await ElMessageBox.confirm(
      `将对项目「${projectName}」的全部实体重新生成前后端代码，生成的文件会被覆盖。确定继续吗？`,
      '生成代码',
      { type: 'warning', confirmButtonText: '开始生成', cancelButtonText: '取消' }
    )
  } catch {
    return
  }

  generatingProjectCode.value = true
  const loadingMessage = ElMessage({
    message: `正在为「${projectName}」生成代码，请稍候...`,
    type: 'info',
    duration: 0
  })

  try {
    // The endpoint answers with a boolean, while local execution answers with a result object.
    const result = await generateProjectCode(selectedProjectId.value)
    if (result === false || result?.success === false) {
      throw new Error(result?.message || '代码生成失败')
    }
    ElMessage.success(result?.message || `「${projectName}」代码生成完成`)
  } catch (error) {
    ElMessage.error(`代码生成失败：${error?.message || ''}`)
  } finally {
    loadingMessage.close()
    generatingProjectCode.value = false
  }
}

/**
 * Step 4. Creates the migration and applies it to the target database.
 */
const handleMigrateDatabase = async () => {
  if (!canRunProjectAction.value) return

  const projectName = selectedProjectName()
  try {
    await ElMessageBox.confirm(
      `确认对项目「${projectName}」执行数据库迁移？系统将自动生成迁移脚本并更新数据库。`,
      '迁移数据库',
      { type: 'warning', confirmButtonText: '确认迁移', cancelButtonText: '取消' }
    )
  } catch {
    return
  }

  migratingDatabase.value = true
  const loadingMessage = ElMessage({
    message: `正在迁移「${projectName}」数据库，请稍候...`,
    type: 'info',
    duration: 0
  })

  try {
    const result = await migrateDatabase(selectedProjectId.value)
    if (result?.success === false) {
      await ElMessageBox.alert(
        h('div', null, [
          h('strong', result.message || '数据库迁移失败'),
          result.output
            ? h('pre', {
              style: 'margin: 8px 0 0; max-height: 300px; overflow-y: auto; white-space: pre-wrap; font-size: 12px;'
            }, result.output)
            : null
        ]),
        '迁移失败',
        { type: 'error' }
      ).catch(() => {})
      return
    }
    ElMessage.success(result?.message || '数据库迁移成功')
  } catch (error) {
    ElMessage.error(`迁移请求失败：${error?.message || ''}`)
  } finally {
    loadingMessage.close()
    migratingDatabase.value = false
  }
}

const formatAttachmentSize = attachment => {
  if (attachment?.kind === 'image') {
    const kilobytes = Math.max(1, Math.round(Number(attachment.size || 0) / 1024))
    return `${kilobytes} KB`
  }
  const chars = Number(attachment?.chars || 0)
  if (chars >= 10000) return `${(chars / 10000).toFixed(1)} 万字`
  if (chars >= 1000) return `${(chars / 1000).toFixed(1)} 千字`
  return `${chars} 字`
}

const triggerAttachmentPick = () => {
  if (uploadingAttachments.value || sending.value) return
  if (pendingAttachments.value.length >= MAX_MESSAGE_ATTACHMENTS) {
    ElMessage.warning(`一条消息最多附加 ${MAX_MESSAGE_ATTACHMENTS} 个文档`)
    return
  }
  attachmentInputRef.value?.click()
}

/**
 * Uploads the picked documents right away. The server keeps the bytes and returns a token;
 * the token is what the message carries, so a later turn can page through the document with
 * read_attachment without the client having to keep the file in memory.
 */
const handleAttachmentPick = async event => {
  const files = Array.from(event?.target?.files || [])
  if (event?.target) event.target.value = ''
  if (!files.length) return

  if (!selectedProjectId.value) {
    ElMessage.warning('请先选择或创建一个项目，再上传需求文档')
    openCreateWizard()
    return
  }

  uploadingAttachments.value = true
  try {
    const conversationId = await ensureConversation()
    for (const file of files) {
      if (pendingAttachments.value.length >= MAX_MESSAGE_ATTACHMENTS) {
        ElMessage.warning(`一条消息最多附加 ${MAX_MESSAGE_ATTACHMENTS} 个文档`)
        break
      }
      const attachment = await uploadAgentAttachment(conversationId, file)
      if (attachment?.token) pendingAttachments.value.push(attachment)
    }
  } catch {
    // The shared response interceptor already surfaced the failure message (validation,
    // auth or transport), so this catch only stops an unhandled rejection.
  } finally {
    uploadingAttachments.value = false
  }
}

const removePendingAttachment = token => {
  pendingAttachments.value = pendingAttachments.value.filter(item => item.token !== token)
}

/**
 * Puts staged documents back after a failed or cancelled send, so the user does not have to
 * pick them again. Tokens are unique, so a document already re-picked is not duplicated.
 */
const restorePendingAttachments = attachments => {
  if (!attachments?.length) return
  const existing = new Set(pendingAttachments.value.map(item => item.token))
  pendingAttachments.value = [
    ...attachments.filter(item => !existing.has(item.token)),
    ...pendingAttachments.value
  ].slice(0, MAX_MESSAGE_ATTACHMENTS)
}

const handleSend = async (contentOverride = null, requestIdOverride = '') => {
  const hasContentOverride = typeof contentOverride === 'string'
  const content = String(hasContentOverride ? contentOverride : draft.value).trim()
  if (!content || !canSend.value) return false

  if (!selectedProjectId.value) {
    pendingDraft.value = content
    if (!hasContentOverride) draft.value = ''
    openCreateWizard()
    return false
  }

  const requestId = requestIdOverride || (retryRequestId.value && retryContent.value === content
    ? retryRequestId.value
    : createRequestId())

  sending.value = true
  cancelRequested.value = false
  if (!hasContentOverride) draft.value = ''
  // Staged documents always travel with the next message, including the generated
  // "start generating" confirmation — the user attached them to be read, not to be skipped.
  const attachedDocuments = pendingAttachments.value.slice()
  if (attachedDocuments.length) pendingAttachments.value = []
  let streamingMessage
  try {
    const conversationId = await ensureConversation()
    const existingUserMessage = messages.value.some(message =>
      message.role === 'user' && message.requestId === requestId
    )
    if (!existingUserMessage) {
      messages.value.push({
        id: `local-${Date.now()}`,
        requestId,
        role: 'user',
        content,
        attachments: attachedDocuments,
        createTime: new Date().toISOString()
      })
    }
    await scrollToBottom({ force: true })

    const payload = attachedDocuments.length
      ? { conversationId, requestId, content, attachments: attachedDocuments }
      : { conversationId, requestId, content }
    streamingMessage = {
      id: `stream-${requestId}`,
      requestId,
      role: 'assistant',
      content: '',
      createTime: new Date().toISOString(),
      isStreaming: true,
      streamStatus: selectedProvider.value?.executionMode === 'Local'
        ? '正在连接本地 Agent…'
        : '正在连接服务器 Agent…'
    }
    const existingAssistantIndex = messages.value.findIndex(message =>
      message.role === 'assistant' && message.requestId === requestId
    )
    if (existingAssistantIndex >= 0) {
      messages.value[existingAssistantIndex] = streamingMessage
      streamingMessage = messages.value[existingAssistantIndex]
    } else {
      messages.value.push(streamingMessage)
      streamingMessage = messages.value[messages.value.length - 1]
    }
    await scrollToBottom({ force: true })
    startWorkPlanPolling(streamingMessage)

    if (selectedProvider.value?.executionMode !== 'Local') {
      serverAbortController.value = new AbortController()
      activeServerRequest.value = { conversationId, requestId }
    }
    const result = selectedProvider.value?.executionMode === 'Local'
      ? await executeCodegenAction(
        'agentChat',
        payload,
        () => Promise.reject(new Error('本机模型只能在 CodeMaster 客户端中使用')),
        { onProgress: progress => updateStreamingMessage(streamingMessage, progress) }
      )
      : await streamMessage(payload, {
        signal: serverAbortController.value.signal,
        onProgress: progress => updateStreamingMessage(streamingMessage, progress)
      })
    await applyAgentResult(result, requestId)
    return true
  } catch (error) {
    if (cancelRequested.value) {
      removeStreamingMessage(streamingMessage)
      retryRequestId.value = requestId
      retryContent.value = content
      draft.value = content
      restorePendingAttachments(attachedDocuments)
      ElMessage.info('已停止本次 Agent 请求')
      return false
    }
    if (!error?.agentTerminal && selectedProvider.value?.executionMode !== 'Local') {
      const recovered = await waitForServerCompletion(activeServerRequest.value?.conversationId || activeConversationId.value, requestId, streamingMessage)
      if (cancelRequested.value) {
        removeStreamingMessage(streamingMessage)
        retryRequestId.value = requestId
        retryContent.value = content
        draft.value = content
        restorePendingAttachments(attachedDocuments)
        ElMessage.info('已停止本次 Agent 请求')
        return false
      }
      if (recovered) {
        if (isRequestFailure(recovered.message)) {
          error = new Error(recovered.message.content)
          error.agentTerminal = true
        } else {
          await applyAgentResult(recovered, requestId)
          return true
        }
      }
    }
    try {
      await loadConversation()
      const completed = messages.value.some(message =>
        message.role === 'assistant' && message.requestId === requestId
      )
      if (completed) {
        retryRequestId.value = ''
        retryContent.value = ''
        return true
      }
    } catch {
      // Keep the original request id so retrying the same text remains idempotent.
    }
    retryRequestId.value = requestId
    retryContent.value = content
    draft.value = content
    restorePendingAttachments(attachedDocuments)
    const diagnostic = error?.message || 'AI 请求失败，请检查客户端模型配置和本地 Agent 状态'
    messages.value = keepRequestFailure(messages.value, requestId, diagnostic)
    await scrollToBottom({ force: true })
    ElMessage.error('本次请求失败，具体原因已保留在对话中')
    return false
  } finally {
    stopWorkPlanPolling()
    activeServerRequest.value = null
    serverAbortController.value = null
    sending.value = false
  }
}

const retryRequestFailure = async message => {
  const original = messages.value.find(item => item.role === 'user' && item.requestId === message.requestId)
  if (!original || sending.value) return
  await handleSend(original.content, message.requestId)
}

const streamPhaseTitle = phase => ({
  connected: '已连接 Agent，正在准备上下文…',
  loading_context: '正在读取对话和项目上下文…',
  generating: '正在生成回复…',
  completing_answer: '正在完成正文…',
  saving: '正在保存回复…',
  stream_fallback: '流式连接不稳定，正在切换兼容模式…',
  completed: ''
}[phase] ?? 'Agent 正在处理…')

const streamToolTitle = name => ({
  get_project_summary: '正在读取项目摘要…',
  get_project_structure: '正在读取项目结构…',
  get_codegen_catalog: '正在读取控件与代码生成规则…',
  get_entity_blueprint: '正在读取实体字段…',
  get_ui_page_blueprint: '正在读取页面设计…',
  get_project_dictionaries: '正在读取项目字典…',
  get_ui_composition_context: '正在读取数据源与复杂页面…',
  get_view_builder_context: '正在读取视图构建上下文…',
  preview_openapi_import: '正在预览 OpenAPI 变更…',
  propose_project_change_set: '正在整理项目变更方案…',
  propose_dictionary_change: '正在整理字典变更方案…',
  propose_ui_page_enhancement: '正在整理页面变更方案…',
  propose_view_data_source_plan: '正在校验视图数据源方案…',
  propose_openapi_import: '正在校验 OpenAPI 导入方案…',
  get_complex_page_context: '正在读取复杂页面上下文…',
  propose_complex_page_plan: '正在校验复杂页面方案…'
}[name] || `正在调用 ${name}…`)

const updateStreamingMessage = (message, progress) => {
  if (!message || !progress) return

  if (progress.event === 'text_delta' && progress.text) {
    message.content += progress.text
    message.streamStatus = '正在生成回复…'
  } else if (progress.event === 'text_replace') {
    message.content = progress.text || ''
    message.streamStatus = '正在保存回复…'
  } else if (progress.event === 'tool_started') {
    message.streamStatus = streamToolTitle(progress.toolName)
  } else if (progress.event === 'tool_completed') {
    message.streamStatus = '工具返回完成，正在继续分析…'
  } else if (progress.event === 'tool_failed') {
    message.toolError = progress.message || '工具调用失败，服务端未返回具体诊断。'
    message.toolErrorDetail = buildToolErrorDetail(progress)
    message.streamStatus = '工具调用失败，正在处理错误…'
  } else if (progress.event === 'status') {
    message.streamStatus = streamPhaseTitle(progress.phase)
  } else if (progress.event === 'compile_progress') {
    applyCompileProgress(message, progress)
  } else if (progress.event === 'stage_started') {
    applyStageEvent(message, progress, 'started')
  } else if (progress.event === 'stage_completed') {
    applyStageEvent(message, progress, 'completed')
  } else if (progress.event === 'task_started') {
    applyTaskEvent(message, progress, 'started')
  } else if (progress.event === 'task_completed') {
    applyTaskEvent(message, progress, 'completed')
  }

  scrollToBottom()
}

const ensureProgressState = message => {
  if (!message.compileProgress) {
    message.compileProgress = {
      active: false,
      stage: '',
      percent: 0,
      message: '',
      addedEntities: 0,
      addedViews: 0,
      totalTasks: 0
    }
  }
  if (!message.stageProgress) {
    message.stageProgress = []
  }
  if (!message.taskProgress) {
    message.taskProgress = {
      active: false,
      planId: '',
      taskKey: '',
      title: '',
      index: 0,
      total: 0,
      success: false,
      errorMessage: ''
    }
  }
  return message
}

const stageStatusLabel = status => ({
  pending: '待开始',
  in_progress: '进行中',
  completed: '已完成',
  failed: '失败'
}[status] || status)

const applyCompileProgress = (message, progress) => {
  ensureProgressState(message)
  const cp = message.compileProgress
  cp.active = true
  cp.stage = progress.stage || cp.stage
  cp.percent = Number(progress.percent || cp.percent || 0)
  cp.message = progress.message || cp.message
  if (progress.addedEntities != null) cp.addedEntities = Number(progress.addedEntities)
  if (progress.addedViews != null) cp.addedViews = Number(progress.addedViews)
  if (progress.totalTasks != null) cp.totalTasks = Number(progress.totalTasks)
  message.streamStatus = cp.message || cp.stage || '正在编译业务计划…'
}

const applyStageEvent = (message, progress, kind) => {
  ensureProgressState(message)
  const stages = message.stageProgress
  const key = progress.stageKey || progress.stage || progress.toolStage
  let entry = stages.find(item => item.key === key)
  if (!entry) {
    entry = {
      key,
      title: progress.stage || progress.message || key,
      status: kind === 'started' ? 'in_progress' : 'pending',
      startedAt: null,
      completedAt: null
    }
    stages.push(entry)
  }
  if (kind === 'started') {
    entry.status = 'in_progress'
    entry.startedAt = entry.startedAt || new Date().toISOString()
  } else if (kind === 'completed') {
    entry.status = 'completed'
    entry.completedAt = new Date().toISOString()
  }
  message.streamStatus = `${entry.title}: ${kind === 'started' ? '开始' : '完成'}`
}

const applyTaskEvent = (message, progress, kind) => {
  ensureProgressState(message)
  const tp = message.taskProgress
  tp.active = true
  tp.planId = progress.planId || tp.planId
  if (kind === 'started') {
    tp.taskKey = progress.taskKey || tp.taskKey
    tp.title = progress.title || tp.title
    tp.index = Number(progress.taskIndex || tp.index)
    tp.total = Number(progress.total || tp.total)
    tp.success = false
    tp.errorMessage = ''
  } else if (kind === 'completed') {
    tp.success = progress.taskSuccess !== false && !progress.errorMessage
    tp.errorMessage = progress.errorMessage || ''
  }
  message.streamStatus = kind === 'started'
    ? `正在执行 ${tp.index || 1}/${tp.total || '?'}：${tp.title || tp.taskKey}`
    : (tp.success
      ? `任务完成：${tp.title || tp.taskKey}`
      : `任务失败：${tp.taskKey}（${tp.errorMessage || ''}）`)
}

const removeStreamingMessage = message => {
  if (!message) return
  messages.value = messages.value.filter(item => item !== message)
}

const clearToolError = message => {
  if (!message) return
  message.toolError = ''
  message.toolErrorDetail = null
}

const toggleStack = message => {
  if (!message?.toolErrorDetail) return
  message.toolErrorDetail.stackOpen = !message.toolErrorDetail.stackOpen
}

const copyFailureDiagnostic = async message => {
  if (!message?.toolErrorDetail) return
  const detail = message.toolErrorDetail
  const lines = [
    `工具: ${detail.toolName || '(未知)'}`,
    `阶段: ${detail.stageLabel || detail.toolStage || '(未知)'}`,
    `异常类型: ${detail.exceptionType || '(未知)'}`,
    `出错位置: ${detail.exceptionSource || '(未知)'}`,
    `分类: ${detail.kindLabel || '(未知)'}`,
    `第 ${detail.attempt} 次重试`,
    `建议: ${detail.nextAction || '(无)'}`,
    '',
    '消息:',
    detail.message || '(无)',
    '',
    detail.stackSnippet ? '堆栈:\n' + detail.stackSnippet : ''
  ].filter(Boolean)
  const text = lines.join('\n')
  try {
    if (navigator?.clipboard?.writeText) {
      await navigator.clipboard.writeText(text)
    } else {
      const textarea = document.createElement('textarea')
      textarea.value = text
      document.body.appendChild(textarea)
      textarea.select()
      document.execCommand('copy')
      document.body.removeChild(textarea)
    }
    ElMessage.success('诊断已复制到剪贴板')
  } catch (error) {
    ElMessage.error('复制失败:' + (error?.message || error))
  }
}

const buildToolErrorDetail = progress => {
  const stage = progress?.toolStage || null
  const kind = progress?.failureKind || 'Unknown'
  const detail = {
    toolName: progress?.toolName || null,
    toolStage: stage,
    stageLabel: stage ? stageLabel(stage) : null,
    exceptionType: progress?.exceptionType || null,
    exceptionSource: progress?.exceptionSource || null,
    failureKind: kind,
    kindLabel: kindLabel(kind),
    kindTone: kindTone(kind),
    nextAction: progress?.nextAction || null,
    attempt: Math.max(1, Number(progress?.attempt) || 1),
    correlationId: progress?.correlationId || null,
    message: progress?.message || null,
    stackSnippet: progress?.stackSnippet || null,
    stackOpen: false
  }
  return detail
}

const stageLabels = {
  EntityFields: '实体与字段',
  Views: '视图',
  Relations: '关系',
  FieldControls: '字段控件',
  ComplexPages: '复杂页面',
  ConsistencyCheck: '一致性校验',
  GenerateCode: '代码生成',
  plan: '任务计划',
  Workflow: '工作流'
}
const stageLabel = key => stageLabels[key] || key || null

const kindLabels = {
  Infrastructure: '通道失败',
  Authorization: '权限不足',
  NotFound: '目标不存在',
  Validation: '元数据校验失败',
  ToolExecution: '工具异常',
  Unknown: '未知错误'
}
const kindLabel = key => kindLabels[key] || key || '未知错误'

const kindTone = key => ({
  Infrastructure: 'warning',
  Authorization: 'warning',
  NotFound: 'danger',
  Validation: 'warning',
  ToolExecution: 'danger',
  Unknown: 'info'
}[key] || 'danger')

const stopCurrentAgentRequest = async () => {
  if (!sending.value || !canStopAgentRequest.value || cancelRequested.value) return
  cancelRequested.value = true
  if (activeServerRequest.value) {
    try {
      const cancelled = await cancelAgentRequest(activeServerRequest.value)
      if (!cancelled) {
        cancelRequested.value = false
        ElMessage.info('本次 Agent 请求已结束，正在同步结果')
      }
      serverAbortController.value?.abort()
    } catch (error) {
      cancelRequested.value = false
      ElMessage.error(error?.message || '停止服务器 Agent 请求失败')
    }
    return
  }
  try {
    const cancelled = await cancelLocalCodegenExecution()
    if (!cancelled) {
      cancelRequested.value = false
      ElMessage.warning('当前没有可停止的本地 Agent 请求')
    }
  } catch (error) {
    cancelRequested.value = false
    ElMessage.error(error?.message || '停止 Agent 请求失败')
  }
}

const createRequestId = () => {
  if (globalThis.crypto?.randomUUID) return globalThis.crypto.randomUUID()
  return `${Date.now()}-${Math.random().toString(16).slice(2)}`
}

const isMetadataApplicationRunning = executionId => metadataApplicationIds.value.has(String(executionId))

const setMetadataApplicationRunning = (executionId, running) => {
  const next = new Set(metadataApplicationIds.value)
  if (running) next.add(String(executionId))
  else next.delete(String(executionId))
  metadataApplicationIds.value = next
}

const approveApproval = async approval => {
  if (approval.status === 'Executing' || isMetadataApplicationRunning(approval.id)) return
  if (approval.status === 'Approved') {
    void applyApprovedMetadata(approval)
    return
  }
  if (approval.status !== 'PendingApproval') return

  approvalLoadingId.value = approval.id
  try {
    const approvalResponse = await approveTool(approval.id)
    const approved = approvalResponse?.execution || approvalResponse
    updateExecution(approved)
    // The server rejects approvals belonging to a retired work plan before they execute, so this
    // is not a success: surface its reason and stop instead of queueing a doomed application.
    if (approved.status === 'Rejected') {
      ElMessage.warning(approved.errorMessage || '该变更已失效：所属工作计划已被取代')
      await loadConversation()
      return
    }
    ElMessage.success('变更已确认，正在应用到 CodeMaster')
    void applyApprovedMetadata(approved)
  } catch (error) {
    ElMessage.error(error?.message || '确认审批失败')
    await loadConversation()
  } finally {
    approvalLoadingId.value = ''
  }
}

const applyApprovedMetadata = async approval => {
  if (!approval?.id || isMetadataApplicationRunning(approval.id)) return false
  setMetadataApplicationRunning(approval.id, true)
  const startedAt = performance.now()
  await writeClientDiagnostic('agent.metadata_application.started', {
    executionId: approval.id,
    action: approval.toolName,
    stage: 'metadata-application'
  })
  try {
    const approvalResponse = await executeApprovedTool(approval.id)
    const result = approvalResponse?.execution || approvalResponse
    updateExecution(result)
    const automaticRepairScheduled = Boolean(
      approvalResponse?.repairMessage ||
      approvalResponse?.localRepairRequest ||
      (Array.isArray(approvalResponse?.pendingApprovals) && approvalResponse.pendingApprovals.length > 0)
    )
    if (approvalResponse?.localRepairRequest) {
      const repairResult = await executeCodegenAction(
        'agentChat',
        approvalResponse.localRepairRequest,
        () => Promise.reject(new Error('本地自动修复只能在 CodeMaster 客户端中执行'))
      )
      if (repairResult?.message) {
        await applyAgentResult(repairResult, approvalResponse.localRepairRequest.requestId)
      }
    } else if (Array.isArray(approvalResponse?.pendingApprovals)) {
      const otherExecutions = toolExecutions.value.filter(item =>
        item.status !== 'PendingApproval' && item.status !== 'AwaitingClientExecution'
      )
      toolExecutions.value = [...otherExecutions, ...approvalResponse.pendingApprovals]
    }
    if (result.status === 'Failed' && !automaticRepairScheduled) {
      throw new Error(result.errorMessage || '变更执行失败')
    }
    if (result.status === 'Failed') {
      await loadConversation()
      ElMessage.warning('变更执行失败，Agent 已收到诊断并开始自动修复')
      return false
    }
    if (result.status === 'Rejected') {
      // The server rejects approvals whose work plan was superseded; surface its reason instead
      // of a generic "already rejected".
      ElMessage.warning(result.errorMessage || '该变更已经被拒绝')
      return false
    }
    if (result.status === 'Executing') {
      ElMessage.info('元数据正在应用，请稍后刷新')
      return false
    }
    if (['project_change_set', 'propose_view_data_source_plan', 'propose_openapi_import'].includes(approval.toolName)
      && activeConversationId.value) {
      try {
        await invalidateLocalAgentContext(activeConversationId.value)
      } catch (error) {
        await writeClientDiagnostic('agent.context.invalidate.failed', {
          level: 'warning',
          executionId: approval.id,
          action: approval.toolName,
          stage: 'context-invalidation',
          message: error?.message || 'Local Agent context invalidation failed'
        })
      }
    }
    ElMessage.success('元数据已应用；代码生成和验证将在全局项目操作中统一执行')
    await writeClientDiagnostic('agent.metadata_application.completed', {
      executionId: approval.id,
      action: approval.toolName,
      stage: 'metadata-application',
      durationMs: performance.now() - startedAt
    })
    return true
  } catch (error) {
    if (isClientTimeout(error)) {
      // The browser gave up waiting, the server did not give up executing. Reporting a failure
      // here is what produced the bogus "timeout of 180000ms exceeded" error after a change set
      // that actually succeeded, so we switch to polling the persisted execution instead.
      await writeClientDiagnostic('agent.metadata_application.timeout', {
        level: 'warning',
        executionId: approval.id,
        action: approval.toolName,
        stage: 'metadata-application',
        durationMs: performance.now() - startedAt,
        message: error?.message || 'Client timeout'
      })
      ElMessage.warning('服务端仍在应用变更（客户端已停止等待），正在等待其完成…')
      const settled = await waitForExecutionSettled(approval.id)
      try {
        await loadConversation()
      } catch {
        // The persisted execution state stays authoritative on the next refresh.
      }
      if (!settled) {
        ElMessage.warning('变更仍在后台应用，结果稍后自动同步')
        return false
      }
      if (settled.status === 'Failed') {
        ElMessage.warning('变更执行失败，错误详情已保留在当前对话中')
        return false
      }
      if (settled.status === 'AwaitingClientExecution') {
        scheduleAutomaticClientActionRecovery()
        return true
      }
      // Mirror the success path: the local agent's cached context is now stale for change sets.
      if (['project_change_set', 'propose_view_data_source_plan', 'propose_openapi_import'].includes(approval.toolName)
        && activeConversationId.value) {
        try {
          await invalidateLocalAgentContext(activeConversationId.value)
        } catch {
          // A stale local context is recoverable; the metadata itself is already applied.
        }
      }
      ElMessage.success('元数据已应用（服务端完成，客户端等待超时）')
      return true
    }
    console.error('Agent metadata application failed:', error)
    await writeClientDiagnostic('agent.metadata_application.failed', {
      level: 'error',
      executionId: approval.id,
      action: approval.toolName,
      stage: 'metadata-application',
      durationMs: performance.now() - startedAt,
      message: getClientActionDiagnostic(error)
    })
    try {
      await loadConversation()
    } catch {
      // The server or sidecar already owns the real execution result.
    }
    ElMessage.error(error?.message || '元数据应用失败，错误详情已保留在当前对话中')
    return false
  } finally {
    setMetadataApplicationRunning(approval.id, false)
    await loadWorkPlan()
  }
}

const scheduleAutomaticApprovalProcessing = () => {
  if (typeof requestAnimationFrame === 'function') {
    requestAnimationFrame(() => void processAutomaticApprovals())
  } else {
    setTimeout(() => void processAutomaticApprovals(), 0)
  }
}

const scheduleAutomaticClientActionRecovery = () => {
  if (typeof requestAnimationFrame === 'function') {
    requestAnimationFrame(() => void processAutomaticClientActionRecovery())
  } else {
    setTimeout(() => void processAutomaticClientActionRecovery(), 0)
  }
}

const processAutomaticClientActionRecovery = async () => {
  if (automaticClientRecoveryRunning.value || !activeConversationId.value) return
  const pending = toolExecutions.value.find(item => item.status === 'AwaitingClientExecution')
  if (!pending) return

  automaticClientRecoveryRunning.value = true
  try {
    await executeClientActions(pending)
  } catch (error) {
    if (isClientTimeout(error)) {
      ElMessage.warning('客户端任务仍在服务端执行，稍后自动同步结果')
      return
    }
    ElMessage.error(error?.message || '客户端任务恢复失败，错误详情已保留在当前对话中')
    try {
      await loadConversation()
    } catch {
      // Keep the persisted execution state visible on the next refresh.
    }
  } finally {
    automaticClientRecoveryRunning.value = false
  }
}

const processAutomaticApprovals = async () => {
  if (!autoApprovalEnabled.value || automaticApprovalRunning.value || !activeConversationId.value) return
  automaticApprovalRunning.value = true
  let appliedStandaloneMetadata = false
  const processedApprovals = new Set()
  try {
    while (true) {
      await loadWorkPlan()
      if (hasBlockedPlanTask(workPlan.value) || workPlan.value?.status === 'Blocked' || workPlan.value?.status === 'Failed') {
        scheduleAutomaticPlanRepair()
        break
      }
      if (workPlanCanConfirm.value) {
        confirmingWorkPlan.value = true
        try {
          const confirmedResult = await confirmWorkPlan(workPlan.value.id, {
            expectedStructureVersion: workPlan.value.structureVersion,
            contentHash: workPlan.value.contentHash
          })
          workPlan.value = confirmedResult?.plan || confirmedResult
          ElMessage.info('已自动确认方案，正在按任务顺序执行')
          await applyConfirmedWorkPlanMetadata(confirmedResult?.execution || null)
          return
        } catch (error) {
          // Auto-confirm runs without any user action, so a client timeout here must not turn
          // into a red "timeout of ...ms exceeded" toast for something that is still running.
          if (!isClientTimeout(error)) throw error
          ElMessage.warning('方案已自动提交，服务端仍在执行（客户端已停止等待），稍后自动同步进度')
          await loadWorkPlan()
          return
        } finally {
          confirmingWorkPlan.value = false
        }
      }
      if (workPlanCanResume.value) {
        await applyConfirmedWorkPlanMetadata()
        return
      }

      const executionData = await getToolExecutions(activeConversationId.value)
      toolExecutions.value = executionData || []
      // The server returns executions oldest-first, so a plain `find` hands us the stalest record
      // — typically a batch from a plan that has already been superseded. Prefer the newest
      // intent instead: that is the one the user is actually waiting on.
      const approval = [...toolExecutions.value].reverse().find(item =>
        item.status === 'PendingApproval' || item.status === 'Approved'
      )
      if (!approval) break
      const approvalKey = executionProgressKey(approval)
      if (approvalKey && processedApprovals.has(approvalKey)) break
      if (approvalKey) processedApprovals.add(approvalKey)

      let approved = approval
      if (approval.status === 'PendingApproval') {
        const approvalResponse = await approveTool(approval.id)
        approved = approvalResponse?.execution || approvalResponse
        updateExecution(approved)
      }
      if (approved.status === 'Rejected') {
        // Retired-plan approvals come back rejected; retrying execution would only repeat it.
        ElMessage.warning(approved.errorMessage || '该变更已失效：所属工作计划已被取代')
        return
      }
      const applied = await applyApprovedMetadata(approved)
      if (!applied) return
      appliedStandaloneMetadata = true
    }

    if (appliedStandaloneMetadata && autoApproveApprovals.value) {
      ElMessage.success('元数据已完成；源代码请在项目页面手动生成')
    }
  } catch (error) {
    ElMessage.error(error?.message || '自动应用变更失败，可手动继续')
    try {
      await loadConversation()
    } catch {
      // The saved execution state remains authoritative.
    }
  } finally {
    automaticApprovalRunning.value = false
  }
}

const hasBlockedPlanTask = plan => (plan?.stages || [])
  .flatMap(stage => stage.tasks || [])
  .some(task => task.status === 'Blocked' && task.lastDiagnosis)

const scheduleAutomaticPlanRepair = () => {
  if (!autoApprovalEnabled.value || !activeConversationId.value || !workPlan.value) return
  const blockedTask = (workPlan.value.stages || [])
    .flatMap(stage => stage.tasks || [])
    .find(task => task.status === 'Blocked' && task.lastDiagnosis)
  if (!blockedTask) return

  const repairKey = `${workPlan.value.id}:${workPlan.value.structureVersion}:${blockedTask.taskKey}`
  if (automaticPlanRepairKeys.value.has(repairKey)) return
  automaticPlanRepairKeys.value = new Set([...automaticPlanRepairKeys.value, repairKey])

  const prompt = `请自动修复当前任务计划。第一个阻塞任务是 ${blockedTask.taskKey}，原因是：${blockedTask.lastDiagnosis}。请读取该任务详情，补全最小必要的可执行定义，保留已完成任务和其他未指定任务，不要重新创建已完成的 Project 实体，然后继续执行后续任务，不要等待我确认。`
  ElMessage.info('发现后续任务定义不完整，Agent 正在自动修复并继续执行')
  setTimeout(() => {
    void handleSend(prompt)
  }, 0)
}

const executeClientActions = async execution => {
  const output = parseJson(execution.outputJson)
  const actions = Array.isArray(output?.clientActions) ? output.clientActions : []
  if (actions.length === 0) {
    throw new Error(execution.errorMessage || '审批结果缺少客户端执行动作，请重新提交本次变更')
  }
  const completedActions = []
  let currentAction = null
  try {
    for (const action of actions) {
      currentAction = action
      let actionResult
      const actionStartedAt = performance.now()
      await writeClientDiagnostic('agent.client_action.started', {
        executionId: execution.id,
        action: action.action,
        stage: 'client-action'
      })
      try {
        if (action.action === 'generateCode') {
          if (!action.entityId) throw new Error('全量生成任务缺少实体 ID')
          actionResult = await generateCode(action.entityId)
        } else if (action.action === 'generateIncrementalCode') {
          if (!action.entityId) throw new Error('增量生成任务缺少实体 ID')
          actionResult = await generateIncrementalCode(action.entityId)
        } else if (action.action === 'generateSmartCode') {
          if (!action.entityId) throw new Error('生成任务缺少实体 ID')
          actionResult = await generateSmartCode(action.entityId)
        } else if (action.action === 'generateProjectCode') {
          if (!action.projectId) throw new Error('全量生成任务缺少项目 ID')
          actionResult = await generateProjectCode(action.projectId, action.entityIds || [])
        } else if (action.action === 'generateProjectIncrementalCode') {
          if (!action.projectId) throw new Error('增量生成任务缺少项目 ID')
          actionResult = await generateProjectIncrementalCode(action.projectId, action.entityIds || [])
        } else if (action.action === 'generateProjectSmartCode') {
          if (!action.projectId) throw new Error('生成任务缺少项目 ID')
          actionResult = await generateProjectSmartCode(action.projectId, action.entityIds || [])
        } else if (action.action === 'buildProject') {
          actionResult = await buildProject(action.projectId)
        } else if (action.action === 'migrateDatabase') {
          actionResult = await migrateDatabase(action.projectId)
        } else if (action.action === 'testProject') {
          actionResult = await testProject(action.projectId)
        } else if (action.action === 'enhanceUiPage') {
          if (!action.projectId) throw new Error('界面优化任务缺少项目 ID')
          actionResult = await enhanceUiPage(action)
        } else if (action.action === 'generateComplexPage') {
          if (!action.projectId || !action.pageId) throw new Error('复杂页面生成任务缺少项目或页面 ID')
          actionResult = await executeCodegenAction(
            'generateComplexPage',
            { projectId: action.projectId, pageId: action.pageId, incremental: action.incremental !== false },
            () => request({
              url: `/codegen/complexpagegeneration/generate/${action.pageId}`,
              method: 'post',
              params: { incremental: action.incremental !== false },
              timeout: 600000
            })
          )
        } else {
          throw new Error(`不支持的客户端任务: ${action.action}`)
        }
        ensureClientActionSucceeded(action, actionResult)
        await writeClientDiagnostic('agent.client_action.completed', {
          executionId: execution.id,
          action: action.action,
          stage: 'client-action',
          durationMs: performance.now() - actionStartedAt
        })
      } catch (error) {
        error.failedAction ||= action.action
        await writeClientDiagnostic('agent.client_action.failed', {
          level: 'error',
          executionId: execution.id,
          action: action.action,
          stage: 'client-action',
          durationMs: performance.now() - actionStartedAt,
          message: getClientActionDiagnostic(error)
        })
        throw error
      }
      completedActions.push(action.entityId ? `${action.action}:${action.entityId}` : action.action)
    }

    const completion = await completeToolClientActions(execution.id, {
      success: true,
      output: completedActions.join(', ')
    })
    updateExecution(completion.execution || completion)
    if (completion.workPlan) workPlan.value = completion.workPlan
    if (completion.nextExecution) {
      updateExecution(completion.nextExecution)
      if (completion.nextExecution.status === 'AwaitingClientExecution') {
        await executeClientActions(completion.nextExecution)
      }
    }
    if (completion.workPlan && completion.workPlan.status === 'Active' && !completion.nextExecution) {
      const next = await resumeWorkPlan(completion.workPlan.id, activeConversationId.value)
      if (next?.plan) workPlan.value = next.plan
      if (next?.execution) {
        updateExecution(next.execution)
        if (next.execution.status === 'AwaitingClientExecution') await executeClientActions(next.execution)
      }
    }
    await loadConversation()
    return completion.nextExecution || completion.execution || completion
  } catch (error) {
    if (isClientTimeout(error)) {
      // Never write back `success: false` for a timeout: the server may be mid-generation and a
      // false report would mark a healthy run as failed and burn the automatic repair budget.
      ElMessage.warning('服务端仍在执行客户端任务（客户端已停止等待），正在等待其结果…')
      const settled = await waitForExecutionSettled(execution.id)
      try {
        await loadConversation()
      } catch {
        // Keep the persisted execution state visible on the next refresh.
      }
      if (settled) return settled
      throw error
    }
    try {
      const completion = await completeToolClientActions(execution.id, {
        success: false,
        output: completedActions.join(', '),
        errorMessage: error?.message || '客户端生成任务执行失败',
        failedAction: error?.failedAction || currentAction?.action || '',
        diagnosticOutput: getClientActionDiagnostic(error)
      })
      updateExecution(completion.execution || completion)
      if (completion.localRepairRequest) {
        const repairResult = await executeCodegenAction(
          'agentChat',
          completion.localRepairRequest,
          () => Promise.reject(new Error('本地自动修复只能在 CodeMaster 客户端中执行'))
        )
        if (Array.isArray(repairResult?.pendingApprovals)) {
          const otherExecutions = toolExecutions.value.filter(item => item.status !== 'PendingApproval')
          toolExecutions.value = [...otherExecutions, ...repairResult.pendingApprovals]
        }
      }
      await loadConversation()
    } catch {
      // Keep the original generation error visible to the user.
    }
    throw error
  }
}

const ensureClientActionSucceeded = (action, result) => {
  if (!result || result.success !== false) return

  const error = new Error(result.message || `${action.action} 执行失败`)
  error.failedAction = action.action
  error.diagnosticOutput = result.output || result.message || ''
  throw error
}

const getClientActionDiagnostic = error => {
  const responsePayload = error?.response?.data?.data || error?.response?.data
  const diagnostic = error?.diagnosticOutput ||
    responsePayload?.output ||
    responsePayload?.message ||
    error?.stack ||
    error?.message ||
    '未返回详细错误信息'
  return summarizeBuildDiagnostic(diagnostic, error?.message)
}

const summarizeBuildDiagnostic = (diagnostic, failureMessage = '') => {
  const text = String(diagnostic || '')
  const lines = text.replace(/\r\n/g, '\n').split('\n')
  const importantPattern = /(:\s*error\b|\berror\s+(?:CS|NU|NETSDK|MSB|TS|VITE)\d+|build failed|生成失败|error during build|failed to compile|exited with code|退出码)/i
  const important = []
  const metadataHints = []
  const appendDistinct = value => {
    const normalized = String(value || '').trimEnd()
    if (normalized && !important.includes(normalized)) important.push(normalized)
  }

  appendDistinct(failureMessage)
  lines.forEach((line, index) => {
    const missingMember = line.match(/(?:'|“)(?<type>[^'”]+)(?:'|”)(?:\s+does not contain a definition for\s+|未包含)(?:'|“)(?<member>[^'”]+)(?:'|”)/i)
    if (missingMember?.groups) {
      const hint = `缺少成员：${missingMember.groups.type}.${missingMember.groups.member}。请核对实体字段元数据和手写代码引用，再增量生成对应实体或项目。`
      if (!metadataHints.includes(hint)) metadataHints.push(hint)
    }
    if (/(?:error\s+CS0535|does not implement interface member|未实现接口成员)/i.test(line)) {
      const hint = '生成实体缺少接口成员，请检查实体能力开关及对应系统字段，再重新生成。'
      if (!metadataHints.includes(hint)) metadataHints.push(hint)
    }
    if (!importantPattern.test(line)) return
    const start = Math.max(0, index - 1)
    const end = Math.min(lines.length - 1, index + 2)
    for (let current = start; current <= end; current += 1) {
      appendDistinct(lines[current])
    }
  })

  const tail = lines.slice(-80).filter(line => line.trim())
  const sections = []
  if (metadataHints.length) sections.push(`=== CodeMaster 元数据检查 ===\n${metadataHints.join('\n')}`)
  if (important.length) sections.push(`=== Build errors ===\n${important.join('\n')}`)
  if (tail.length) sections.push(`=== Build log tail ===\n${tail.join('\n')}`)
  const summary = sections.join('\n') || failureMessage || text || '未返回详细错误信息'

  if (summary.length <= 12000) return summary
  const separator = '\n... diagnostic truncated ...\n'
  const headLength = 8000 - separator.length
  const tailLength = 12000 - headLength - separator.length
  return summary.slice(0, headLength) + separator + summary.slice(-tailLength)
}

const rejectApproval = async approval => {
  approvalLoadingId.value = approval.id
  try {
    const result = await rejectTool(approval.id)
    updateExecution(result)
    await loadWorkPlan()
    ElMessage.success('已拒绝')
  } finally {
    approvalLoadingId.value = ''
  }
}

const updateExecution = value => {
  const index = toolExecutions.value.findIndex(item => item.id === value.id)
  if (index >= 0) {
    toolExecutions.value.splice(index, 1, value)
  } else {
    toolExecutions.value.push(value)
  }
}

const startNewConversation = () => {
  activeConversationId.value = ''
  messages.value = []
  toolExecutions.value = []
  resetWorkflowPreferences()
  void loadWorkPlan()
}

const archiveCurrentConversation = async () => {
  if (!activeConversationId.value) return

  await ElMessageBox.confirm('确认删除当前对话及其待确认操作吗？', '删除对话', {
    type: 'warning'
  })
  await deleteConversation(activeConversationId.value)
  activeConversationId.value = ''
  messages.value = []
  toolExecutions.value = []
  workPlan.value = null
  conversations.value = await getConversations(selectedProjectId.value, executionMode)
  if (conversations.value.length > 0) {
    activeConversationId.value = conversations.value[0].id
    await loadConversation()
  }
  ElMessage.success('对话已删除')
}

const onMessagePanelScroll = () => {
  if (programmaticScrollDepth > 0) return
  const panel = messagePanelRef.value
  if (!panel) return
  followBottom = isNearBottom(panel)
}

// Wheel / touch / keyboard intent is recorded immediately, before the resulting scroll event.
// A scheduled auto-scroll from an earlier frame therefore cannot drag the user back down
// just because its programmatic scroll guard is still active.
const onUserScrollWheel = event => {
  const panel = messagePanelRef.value
  if (event.deltaY < 0) {
    followBottom = false
  } else if (panel && isNearBottom(panel)) {
    followBottom = true
  }
}

const onUserScrollTouchMove = () => {
  followBottom = false
}

// Dragging the native scrollbar does not emit wheel events; the pointerdown target is the
// scroll container itself, so treat that as explicit navigation when it is not at the bottom.
const onMessagePanelPointerDown = event => {
  const panel = messagePanelRef.value
  if (panel && event.target === panel && !isNearBottom(panel)) followBottom = false
}

const onMessagePanelKeydown = event => {
  if (['ArrowUp', 'PageUp', 'Home'].includes(event.key)) followBottom = false
}

const scrollToBottom = async ({ force = false } = {}) => {
  if (!force && !followBottom) return
  await nextTick()
  const panel = messagePanelRef.value
  if (!panel) return
  programmaticScrollDepth += 1
  try {
    panel.scrollTop = panel.scrollHeight
    if (messageEndRef.value) messageEndRef.value.scrollIntoView({ block: 'end', behavior: 'auto' })
  } finally {
    // Scroll events are dispatched asynchronously; keep the guard through the next frame.
    requestAnimationFrame(() => {
      programmaticScrollDepth = Math.max(0, programmaticScrollDepth - 1)
    })
  }
  followBottom = true
}

const scheduleScrollToBottom = () => {
  void scrollToBottom()
  requestAnimationFrame(() => {
    void scrollToBottom()
    requestAnimationFrame(() => void scrollToBottom())
  })
}

const toolTitle = name => ({
  project_change_set: '项目变更单',
  project_work_batch: '当前阶段批量任务',
  dictionary_change: '项目字典变更',
  ui_page_enhancement: '页面设计变更',
  propose_view_data_source_plan: '视图数据源方案',
  propose_openapi_import: 'OpenAPI 导入方案',
  propose_complex_page_plan: '复杂页面方案',
  create_module: '创建模块',
  create_entity: '创建实体'
}[name] || name)

const approvalStatusLabel = status => ({
  PendingApproval: '需要你确认',
  Approved: '已确认，准备执行',
  Executing: '正在执行',
  AwaitingClientExecution: '正在完成项目任务'
}[status] || status)

const approvalActionHint = status => {
  if (status === 'PendingApproval') return '请确认这项变更，确认后会自动按任务依赖继续执行。'
  return '确认已记录，系统正在继续执行。'
}

const workPlanStatusLabel = status => ({
  Draft: '草稿',
  AwaitingConfirmation: '待整体确认',
  Active: '进行中',
  Completed: '已完成',
  Failed: '待修复',
  Blocked: '已阻塞',
  Cancelled: '已取消',
  Superseded: '已替换'
}[status] || status)

const workPlanStatusType = status => ({
  AwaitingConfirmation: 'warning',
  Completed: 'success',
  Failed: 'danger',
  Blocked: 'warning',
  Cancelled: 'info',
  Superseded: 'info'
}[status] || 'primary')

// Doc §6 §13 step 7: explicit "agent phase" so users can distinguish
// waiting-on-model, waiting-on-user, blocked, and completed.
const AGENT_PHASES = {
  IDLE: 'idle',
  WAITING_MODEL: 'waiting_model',
  WAITING_TOOL: 'waiting_tool',
  EXECUTING_PLAN: 'executing_plan',
  WAITING_USER: 'waiting_user',
  COMPLETED: 'completed',
  FAILED: 'failed',
  BLOCKED: 'blocked',
  CANCELLED: 'cancelled'
}

const agentPhaseLabel = phase => ({
  [AGENT_PHASES.IDLE]: '空闲',
  [AGENT_PHASES.WAITING_MODEL]: '等待模型',
  [AGENT_PHASES.WAITING_TOOL]: '等待工具',
  [AGENT_PHASES.EXECUTING_PLAN]: '执行计划',
  [AGENT_PHASES.WAITING_USER]: '等待用户',
  [AGENT_PHASES.COMPLETED]: '已完成',
  [AGENT_PHASES.FAILED]: '执行失败',
  [AGENT_PHASES.BLOCKED]: '已阻塞',
  [AGENT_PHASES.CANCELLED]: '已取消'
}[phase] || phase)

const agentPhaseType = phase => ({
  [AGENT_PHASES.WAITING_MODEL]: 'info',
  [AGENT_PHASES.WAITING_TOOL]: 'info',
  [AGENT_PHASES.EXECUTING_PLAN]: 'primary',
  [AGENT_PHASES.WAITING_USER]: 'warning',
  [AGENT_PHASES.COMPLETED]: 'success',
  [AGENT_PHASES.FAILED]: 'danger',
  [AGENT_PHASES.BLOCKED]: 'warning',
  [AGENT_PHASES.CANCELLED]: 'info'
}[phase] || '')

const deriveAgentPhase = (plan, sending, pendingToolCount) => {
  if (!plan) return sending.value ? AGENT_PHASES.WAITING_MODEL : AGENT_PHASES.IDLE
  if (plan.status === 'Completed') return AGENT_PHASES.COMPLETED
  if (plan.status === 'Cancelled') return AGENT_PHASES.CANCELLED
  if (plan.status === 'Failed') return AGENT_PHASES.FAILED
  if (plan.requiresConfirmation) return AGENT_PHASES.WAITING_USER
  if (pendingToolCount > 0) return AGENT_PHASES.WAITING_USER
  if (hasBlockedPlanTask(plan)) return AGENT_PHASES.BLOCKED
  if (plan.activeBatchId) return AGENT_PHASES.EXECUTING_PLAN
  return sending.value ? AGENT_PHASES.WAITING_MODEL : AGENT_PHASES.IDLE
}

const taskStatusLabel = status => ({
  Pending: '等待',
  Ready: '可执行',
  WaitingApproval: '需要确认',
  Applying: '应用中',
  Generating: '生成中',
  Migrating: '迁移中',
  Building: '构建中',
  Verifying: '验证中',
  Completed: '完成',
  Failed: '失败',
  Blocked: '阻塞',
  Rejected: '已拒绝',
  Cancelled: '已取消'
}[status] || status)

const failureCategoryLabel = category => ({
  PlanOrMetadata: '计划或元数据',
  GeneratorOrTemplate: '生成器或模板',
  GeneratedProjectIntegration: '生成项目集成',
  ExternalEnvironment: '外部环境',
  Unknown: '原因待确认'
}[category] || category)

const formatToolInput = value => {
  if (!value) return ''
  try {
    return JSON.stringify(JSON.parse(value), null, 2)
  } catch {
    return value
  }
}

const changeSetOverview = value => {
  try {
    const data = parseJson(value) || {}
    const entities = Array.isArray(data.entities) ? data.entities : []
    const entityUpdates = Array.isArray(data.entityUpdates) ? data.entityUpdates : []
    return {
      summary: data.summary || '',
      modules: Array.isArray(data.modules) ? data.modules.length : 0,
      entities: entities.length,
      fields: entities.reduce((total, entity) => total + (Array.isArray(entity.fields) ? entity.fields.length : 0), 0)
        + entityUpdates.reduce((total, entity) => total
          + (Array.isArray(entity.newFields) ? entity.newFields.length : 0)
          + (Array.isArray(entity.updatedFields) ? entity.updatedFields.length : 0)
          + (Array.isArray(entity.deletedFieldIds) ? entity.deletedFieldIds.length : 0), 0),
      relations: entities.reduce((total, entity) => total + (Array.isArray(entity.relations) ? entity.relations.length : 0), 0)
        + entityUpdates.reduce((total, entity) => total
          + (Array.isArray(entity.newRelations) ? entity.newRelations.length : 0)
          + (Array.isArray(entity.updatedRelations) ? entity.updatedRelations.length : 0)
          + (Array.isArray(entity.deletedRelationIds) ? entity.deletedRelationIds.length : 0), 0),
      dictionaries: Array.isArray(data.dictionaries) ? data.dictionaries.length : 0,
      updates: (Array.isArray(data.moduleUpdates) ? data.moduleUpdates.length : 0) + entityUpdates.length,
      deletes: (Array.isArray(data.deleteModuleIds) ? data.deleteModuleIds.length : 0)
        + (Array.isArray(data.deleteEntityIds) ? data.deleteEntityIds.length : 0),
      generationMode: data.generationMode || 'None'
    }
  } catch {
    return {
      summary: '',
      modules: 0,
      entities: 0,
      fields: 0,
      relations: 0,
      dictionaries: 0,
      updates: 0,
      deletes: 0,
      generationMode: 'None'
    }
  }
}

const formatJsonValue = value => JSON.stringify(value ?? null, null, 2)

const changeOperationLabel = operation => ({
  add: '新增',
  update: '修改',
  delete: '删除',
  unchanged: '不变'
}[String(operation || '').toLowerCase()] || operation)

const changeOperationType = operation => ({
  add: 'success',
  update: 'primary',
  delete: 'danger',
  unchanged: 'info'
}[String(operation || '').toLowerCase()] || 'info')

const changeResourceLabel = resourceType => ({
  module: '模块',
  entity: '实体',
  field: '字段',
  control: '控件',
  relation: '关系',
  dictionary: '字典',
  view: '视图',
  viewField: '视图字段',
  complexPage: '复杂页面',
  generation: '生成与验证'
}[resourceType] || resourceType || '资源')

const changeValue = (change, ...keys) => {
  for (const source of [change?.values, change?.target]) {
    if (!source || typeof source !== 'object') continue
    for (const key of keys) {
      const value = source[key]
      if (value !== undefined && value !== null && value !== '') return value
    }
  }
  return ''
}

const changeTechnicalName = change => changeValue(change, 'fieldName', 'name')
const changeDisplayName = change => changeValue(change, 'displayName', 'description', 'dictName', 'moduleDescription')
const changeBusinessDescription = change => changeValue(change, 'businessDescription')
const changeDataType = change => changeValue(change, 'dataType')
const changeControlType = change => changeValue(change, 'controlType', 'formControlType')
const changeDisplayTitle = change => {
  const entityName = changeValue(change, 'entityName')
  const technicalName = changeTechnicalName(change)
  const resourceName = changeValue(change, 'relationName', 'moduleName', 'dictType', 'viewName', 'pageName')
  if (entityName && technicalName && technicalName !== entityName) return `${entityName}.${technicalName}`
  return resourceName || technicalName || change.changeId
}

const isUiCompositionApproval = name => [
  'propose_view_data_source_plan',
  'propose_openapi_import',
  'propose_complex_page_plan'
].includes(name)

const compositionOverview = (toolName, value) => {
  const data = parseJson(value) || {}
  if (toolName === 'propose_view_data_source_plan') {
    return {
      summary: data.summary || '创建视图数据源',
      tags: [
        `视图 ${data.viewName || '-'}`,
        `只读实体 ${data.entityName || '-'}`,
        `字段 ${Array.isArray(data.expectedColumns) ? data.expectedColumns.length : 0}`
      ]
    }
  }
  if (toolName === 'propose_openapi_import') {
    return {
      summary: data.summary || '导入 OpenAPI 数据源',
      tags: [
        `文档 ${data.name || '-'}`,
        data.documentId ? '增量同步' : '首次导入',
        data.applyRemovals ? '确认移除缺失项' : '保留缺失项'
      ]
    }
  }

  return {
    summary: data.summary || '创建复杂页面',
    tags: [
      `数据源 ${Array.isArray(data.definition?.dataSources) ? data.definition.dataSources.length : 0}`,
      `绑定 ${Array.isArray(data.definition?.bindings) ? data.definition.bindings.length : 0}`,
      data.existingPageId ? '更新页面' : '新建页面'
    ]
  }
}

const parseJson = value => {
  if (!value) return null
  try {
    return typeof value === 'string' ? JSON.parse(value) : value
  } catch {
    return null
  }
}

const formatTime = value => {
  if (!value) return ''
  return new Date(value).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
}

// Embedded mode hands the project and conversation pickers to the page shell. The shell reads
// these refs (Vue unwraps them on the exposed proxy) and calls the selectors instead of keeping
// a second copy of the same data, so both surfaces always agree on what is selected.
defineExpose({
  projects,
  conversations,
  selectedProjectId,
  activeConversationId,
  selectedProviderId,
  selectProject: async projectId => {
    if (String(selectedProjectId.value) === String(projectId)) return
    selectedProjectId.value = projectId
    await handleProjectChange()
  },
  selectConversation: async conversationId => {
    if (String(activeConversationId.value) === String(conversationId)) return
    activeConversationId.value = conversationId
    await handleConversationChange()
  },
  startNewConversation,
  archiveCurrentConversation,
  // The workspace deletes any row in its own conversation list, not just the active one, and
  // it owns the confirmation dialog so the two surfaces cannot show it twice.
  removeConversation: async conversationId => {
    await deleteConversation(conversationId)
    if (String(activeConversationId.value) === String(conversationId)) {
      activeConversationId.value = ''
      messages.value = []
      toolExecutions.value = []
      workPlan.value = null
    }
    conversations.value = await getConversations(selectedProjectId.value, executionMode)
    if (!activeConversationId.value && conversations.value.length > 0) {
      activeConversationId.value = conversations.value[0].id
      await loadConversation()
    }
  },
  refreshProjects: async () => {
    projects.value = (await getProjectList({})) || []
  }
})
</script>

<style scoped lang="scss">
.drawer-header {
  width: 100%;
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.drawer-title {
  color: var(--app-text, #111827);
  font-size: 17px;
  font-weight: 700;
}

.drawer-subtitle {
  margin-top: 2px;
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.drawer-actions {
  display: flex;
  align-items: center;
  gap: 4px;
}

.agent-layout {
  flex: 1 1 auto;
  min-height: 0;
  display: grid;
  grid-template-rows: auto minmax(0, 1fr) auto;
  background: var(--app-bg, #f4f7fb);
}

// Embedded mode gives the conversation most of the page height. The project and conversation
// pickers already live in the workspace shell, so only the model picker and the auto-execute
// switch remain here, sharing one compact row.
.agent-layout.is-embedded {
  .context-panel {
    grid-template-columns: minmax(0, 320px);
    gap: 18px;
    padding: 8px 16px;
    align-items: center;
  }

  // Label and control share one row here; stacked labels made the strip twice as tall as
  // the conversation surface could afford.
  .context-field {
    display: grid;
    grid-template-columns: auto minmax(0, 1fr);
    align-items: center;
    gap: 10px;
  }

  .context-label {
    font-size: 11px;
    white-space: nowrap;
  }
}

.context-panel {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 10px;
  padding: 14px 16px;
  background: var(--app-header-bg, #fff);
  border-bottom: 1px solid var(--app-border, #dbe4ef);
}

.context-field {
  min-width: 0;
}

.context-label {
  display: block;
  margin-bottom: 6px;
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.selected-provider {
  min-height: 32px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 5px 10px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 4px;
  background: var(--app-bg, #f8fafc);
}

.selected-provider strong,
.selected-provider small {
  display: block;
}

.selected-provider small {
  margin-top: 2px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.conversation-field {
  grid-column: 1 / -1;
  display: flex;
  align-items: center;
  gap: 6px;
}

.conversation-select {
  min-width: 0;
  flex: 1;
}

.conversation-delete {
  flex: 0 0 auto;
}

.project-option,
.provider-option {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.project-option small,
.provider-option small {
  color: var(--app-text-muted, #94a3b8);
}

.message-panel {
  min-height: 0;
  overflow-y: auto;
  padding: 18px 16px;
}

.message-end-anchor {
  width: 1px;
  height: 1px;
  margin: 0;
  padding: 0;
}

.work-plan-panel {
  margin-bottom: 18px;
  padding: 14px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 8px;
  background: var(--app-header-bg, #fff);
}

.work-plan-header,
.work-stage-header,
.work-task-row {
  display: flex;
  align-items: center;
}

.work-task-evidence {
  margin: 0 0 7px 56px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-task-evidence summary {
  display: flex;
  align-items: center;
  gap: 8px;
  width: fit-content;
  cursor: pointer;
}

.work-task-evidence p,
.work-task-evidence ul {
  margin: 7px 0;
  overflow-wrap: anywhere;
}

.work-task-evidence ul {
  padding-left: 18px;
}

.work-task-evidence pre {
  max-height: 180px;
  margin: 7px 0 0;
  padding: 8px;
  overflow: auto;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 4px;
  background: var(--app-bg, #f8fafc);
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.work-task-repair {
  margin: 0 0 7px 56px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-task-repair summary {
  display: flex;
  align-items: center;
  gap: 8px;
  width: fit-content;
  cursor: pointer;
}

.work-task-repair p {
  margin: 7px 0;
  overflow-wrap: anywhere;
}

.work-task-repair pre {
  max-height: 180px;
  margin: 7px 0 0;
  padding: 8px;
  overflow: auto;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 4px;
  background: var(--app-bg, #f8fafc);
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.work-plan-tags {
  display: flex;
  gap: 6px;
  align-items: center;
  flex-wrap: wrap;
  justify-content: flex-end;
}

.work-plan-header {
  justify-content: space-between;
  gap: 12px;
  margin-bottom: 10px;
}

.work-plan-header strong,
.work-plan-header span {
  display: block;
}

.work-plan-current-task {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: 10px 0;
  padding: 8px 10px;
  border-radius: 6px;
  background: color-mix(in srgb, var(--el-color-primary-light-9) 72%, var(--app-header-bg, #fff));
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.work-plan-current-task-label {
  color: var(--el-color-primary);
  font-weight: 600;
}

.work-plan-current-task strong {
  min-width: 0;
  overflow: hidden;
  color: var(--app-text, #111827);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.work-plan-header strong {
  color: var(--app-text, #111827);
  font-size: 14px;
}

.work-plan-header span {
  margin-top: 2px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-plan-confirmation {
  display: grid;
  gap: 10px;
  margin-top: 12px;
  padding: 12px;
  border: 1px solid color-mix(in srgb, var(--el-color-warning) 55%, var(--app-border, #dbe4ef));
  border-radius: 7px;
  background: color-mix(in srgb, var(--el-color-warning-light-9) 72%, var(--app-header-bg, #fff));
}

.work-plan-confirmation-header,
.work-plan-change-main,
.work-plan-change-summary {
  display: flex;
  align-items: center;
  gap: 8px;
}

.work-plan-confirmation-header {
  justify-content: space-between;
  align-items: flex-start;
}

.work-plan-confirmation-header strong,
.work-plan-confirmation-header span {
  display: block;
}

.work-plan-confirmation-header span {
  margin-top: 3px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-plan-change-summary {
  flex-wrap: wrap;
  justify-content: flex-end;
}

.work-plan-change-list {
  display: grid;
  gap: 7px;
  max-height: 360px;
  overflow-y: auto;
}

.work-plan-change-item {
  padding: 9px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 6px;
  background: var(--app-header-bg, #fff);
}

.work-plan-change-main strong {
  min-width: 0;
  color: var(--app-text, #1f2937);
  font-size: 12px;
  overflow-wrap: anywhere;
}

.work-plan-change-resource {
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-plan-change-fields {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 4px 12px;
  margin-top: 7px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-plan-change-fields span {
  overflow-wrap: anywhere;
}

.work-plan-change-details,
.work-plan-standard-json {
  margin-top: 7px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-plan-change-details summary,
.work-plan-standard-json summary {
  cursor: pointer;
}

.work-plan-change-details pre,
.work-plan-standard-json pre {
  max-height: 260px;
  margin: 7px 0 0;
  padding: 8px;
  overflow: auto;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 4px;
  background: var(--app-bg, #f8fafc);
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.work-stage {
  margin-top: 12px;
  border-top: 1px solid var(--app-border, #dbe4ef);
}

.work-repair-policy {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 9px;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-stage-header {
  justify-content: space-between;
  padding: 9px 0 5px;
}

.work-stage-title {
  color: var(--app-text, #1f2937);
  font-size: 13px;
  font-weight: 600;
}

.work-stage-count {
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.work-task-row {
  min-height: 32px;
  gap: 8px;
  padding: 5px 0;
  border-top: 1px dashed color-mix(in srgb, var(--app-border, #dbe4ef) 72%, transparent);
  font-size: 12px;
}

.work-task-state {
  flex: 0 0 48px;
  color: var(--app-text-muted, #64748b);
}

.work-task-state.state-completed { color: var(--el-color-success); }
.work-task-state.state-failed,
.work-task-state.state-rejected { color: var(--el-color-danger); }
.work-task-state.state-ready,
.work-task-state.state-waitingapproval { color: var(--el-color-warning); }

.work-task-title {
  min-width: 0;
  flex: 1;
  color: var(--app-text, #1f2937);
  overflow-wrap: anywhere;
}

.work-task-lock,
.work-task-diagnosis {
  max-width: 42%;
  color: var(--app-text-muted, #64748b);
  overflow-wrap: anywhere;
  text-align: right;
}

.work-task-diagnosis { color: var(--el-color-danger); }

.work-task-retry {
  flex: 0 0 auto;
  margin-left: auto;
}

.empty-state {
  height: 100%;
  min-height: 240px;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 12px;
  color: var(--app-text-muted, #64748b);
}

.empty-state.compact {
  min-height: 180px;
}

.empty-state .el-icon {
  font-size: 34px;
  color: var(--app-primary, #2563eb);
}

.message-row {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  margin-bottom: 18px;
}

.message-row.user {
  align-items: flex-end;
}

.message-role {
  margin: 0 4px 5px;
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.message-bubble {
  max-width: 88%;
  padding: 11px 13px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 8px;
  background: var(--app-header-bg, #fff);
  color: var(--app-text, #1f2937);
  line-height: 1.65;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.message-bubble.streaming {
  min-width: 140px;
}

.message-row.error .message-bubble {
  border-color: var(--el-color-danger-light-5);
}

.request-failure-actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 12px;
}

.stream-cursor {
  display: inline-block;
  width: 2px;
  height: 1em;
  margin-left: 2px;
  vertical-align: -2px;
  background: var(--app-primary, #2563eb);
  animation: stream-cursor 0.9s infinite;
}

.stream-status {
  display: flex;
  align-items: center;
  gap: 7px;
  margin-top: 5px;
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.message-bubble.streaming > .stream-status:first-child {
  margin-top: 0;
}

.stream-status-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--app-primary, #2563eb);
  animation: typing 1s infinite ease-in-out;
}

.compile-progress-panel,
.stage-progress-panel,
.task-progress-panel {
  margin-top: 10px;
  padding: 10px 12px;
  border-radius: 6px;
  background: rgba(37, 99, 235, 0.05);
  border-left: 3px solid var(--app-primary, #2563eb);
  display: flex;
  flex-direction: column;
  gap: 6px;
  font-size: 12px;
  color: var(--app-text, #1f2937);
}

.compile-progress-header,
.task-progress-header {
  display: flex;
  justify-content: space-between;
  font-weight: 600;
}

.compile-progress-message,
.task-progress-title,
.task-progress-error {
  color: var(--app-text-muted, #475569);
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.compile-progress-meta {
  font-size: 11px;
  color: var(--app-text-muted, #64748b);
}

.stage-progress-title {
  font-weight: 600;
  margin-bottom: 4px;
}

.stage-progress-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.stage-progress-item {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 12px;
}

.stage-progress-dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: #cbd5f5;
  flex-shrink: 0;
}

.stage-progress-item.stage-in_progress .stage-progress-dot {
  background: var(--app-primary, #2563eb);
  animation: typing 1.2s infinite ease-in-out;
}

.stage-progress-item.stage-completed .stage-progress-dot {
  background: #16a34a;
}

.stage-progress-item.stage-failed .stage-progress-dot {
  background: var(--el-color-danger);
}

.stage-progress-name {
  flex: 1;
  color: var(--app-text, #1f2937);
}

.stage-progress-status {
  font-size: 11px;
  color: var(--app-text-muted, #64748b);
}

.task-progress-error {
  color: var(--el-color-danger);
  font-weight: 500;
}

.stream-tool-error {
  margin-top: 7px;
  padding: 10px 12px;
  border-left: 3px solid var(--el-color-danger);
  border-radius: 4px;
  background: rgba(245, 108, 108, 0.06);
  color: var(--el-color-danger);
  font-size: 12px;
  line-height: 1.5;
  overflow-wrap: anywhere;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.stream-tool-error .tool-error-summary {
  display: flex;
  align-items: center;
  gap: 6px;
  font-weight: 600;
  color: var(--el-color-danger);
}

.stream-tool-error .tool-error-icon {
  font-size: 14px;
}

.stream-tool-error .tool-error-title {
  flex: 1;
}

.stream-tool-error .tool-error-message {
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 12px;
  color: var(--el-text-color-regular);
  background: rgba(0, 0, 0, 0.04);
  padding: 4px 6px;
  border-radius: 3px;
}

.stream-tool-error .tool-error-meta {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  color: var(--el-text-color-regular);
  font-size: 12px;
}

.stream-tool-error .tool-error-action {
  display: flex;
  align-items: center;
  gap: 4px;
  color: var(--el-color-warning);
  font-size: 12px;
}

.stream-tool-error .tool-error-stack pre {
  margin: 6px 0 0;
  padding: 8px;
  background: rgba(0, 0, 0, 0.04);
  border-radius: 3px;
  font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
  font-size: 11px;
  white-space: pre-wrap;
  word-break: break-all;
  color: var(--el-text-color-regular);
}

.stream-tool-error .tool-error-actions {
  display: flex;
  gap: 8px;
  margin-top: 4px;
}

.message-row.user .message-bubble {
  border-color: var(--app-primary, #2563eb);
  background: var(--app-primary, #2563eb);
  color: #fff;
}

.message-row time {
  margin: 4px 4px 0;
  color: var(--app-text-muted, #94a3b8);
  font-size: 11px;
}

.approval-card {
  margin: 0 0 18px;
  padding: 14px;
  border: 1px solid rgba(245, 158, 11, 0.48);
  border-radius: 8px;
  background: color-mix(in srgb, var(--app-header-bg, #fff) 92%, #f59e0b 8%);
}

.execution-error-card {
  margin: 0 0 18px;
  padding: 14px;
  border: 1px solid rgba(239, 68, 68, 0.52);
  border-radius: 8px;
  background: color-mix(in srgb, var(--app-header-bg, #fff) 92%, #ef4444 8%);
}

.approval-header,
.approval-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.approval-actions > span {
  margin-right: auto;
  color: var(--app-text-muted, #64748b);
  font-size: 11px;
}

.approval-status-tags {
  display: flex;
  align-items: center;
  gap: 6px;
}

.approval-header strong {
  display: block;
  color: var(--app-text, #111827);
}

.approval-header span {
  display: block;
  margin-top: 3px;
  color: var(--app-text-muted, #64748b);
  font-size: 12px;
}

.approval-card pre,
.execution-error-card pre {
  max-height: 220px;
  margin: 12px 0;
  padding: 10px;
  overflow: auto;
  border: 1px solid var(--app-border, #dbe4ef);
  background: var(--app-bg, #f4f7fb);
  color: var(--app-text, #1f2937);
  font-family: Consolas, monospace;
  font-size: 12px;
  line-height: 1.5;
  white-space: pre-wrap;
}

.change-set-overview {
  margin-top: 12px;
  padding: 10px;
  border: 1px solid var(--app-border, #dbe4ef);
  background: var(--app-bg, #f4f7fb);
}

.change-set-overview > strong {
  display: block;
  color: var(--app-text, #111827);
  line-height: 1.5;
}

.change-set-counts {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 8px;
}

.approval-details {
  margin: 10px 0 12px;
}

.approval-details summary {
  color: var(--app-primary, #2563eb);
  cursor: pointer;
  font-size: 12px;
}

.approval-details pre {
  margin-bottom: 0;
}

.approval-actions {
  justify-content: flex-end;
  gap: 8px;
}

.typing-row {
  display: flex;
  gap: 5px;
  padding: 10px 4px 18px;
}

.typing-row span {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--app-primary, #2563eb);
  animation: typing 1s infinite ease-in-out;
}

.typing-row span:nth-child(2) { animation-delay: 0.15s; }
.typing-row span:nth-child(3) { animation-delay: 0.3s; }

.stop-agent-button {
  margin-left: 8px;
}

.composer {
  padding: 12px 16px 14px;
  background: var(--app-header-bg, #fff);
  border-top: 1px solid var(--app-border, #dbe4ef);
}

.composer-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-top: 8px;
}

.composer-footer span {
  color: var(--app-text-muted, #94a3b8);
  font-size: 11px;
}

/* Staged documents: chips above the input, hidden native file picker. */
.composer-attachments {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-bottom: 8px;
}

.composer-footer-left {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}

.composer-footer-left :deep(.el-button) {
  height: 24px;
  padding: 0 6px;
  font-size: 12px;
}

.composer-file-input {
  display: none;
}

/* Documents a sent message carried, shown under its text. */
.message-attachments {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-top: 8px;
}

.message-attachment-chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 8px;
  border-radius: 10px;
  background: var(--app-surface-muted, rgba(148, 163, 184, 0.16));
  color: var(--app-text-secondary, #475569);
  font-size: 11px;
  line-height: 18px;
}

.message-attachment-chip em {
  font-style: normal;
  color: var(--app-text-muted, #94a3b8);
}

/* Explanations attached to a successful reply (for example: images were not sent). */
.message-warnings {
  display: flex;
  flex-direction: column;
  gap: 6px;
  margin-top: 10px;
}

.message-warning {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  padding: 6px 10px;
  border-radius: 8px;
  border: 1px solid var(--app-warning-border, #f5dab1);
  background: var(--app-warning-bg, #fdf6ec);
  color: var(--app-warning-text, #92680f);
  font-size: 12px;
  line-height: 18px;
}

.message-warning :deep(.el-icon) {
  margin-top: 2px;
  flex: 0 0 auto;
}

/* Delivery flow strip under the composer: steps 1-2 happen in the conversation, steps 3-4 are
   manual buttons, so the Agent never reads as the thing that writes code. */
.agent-flow {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 8px 16px 10px;
  background: var(--app-surface-soft, #f8fafc);
  border-top: 1px solid var(--app-border, #dbe4ef);
}

.agent-flow-steps {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 6px;
  color: var(--app-text-muted, #94a3b8);
  font-size: 11px;
  line-height: 1.7;
}

.flow-step {
  padding: 0 7px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 999px;
  white-space: nowrap;
}

.flow-step.is-here {
  color: var(--app-text, #334155);
  background: var(--app-header-bg, #fff);
  font-weight: 600;
}

.flow-arrow {
  opacity: 0.45;
}

.flow-note {
  margin-left: auto;
  white-space: nowrap;
}

.agent-flow-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.agent-flow-actions {
  flex: 0 0 auto;
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 8px;
}

.agent-flow-actions .el-button {
  flex: 0 0 auto;
  margin-left: 0;
}

.generate-action-tip {
  flex: 1 1 auto;
  min-width: 0;
  color: var(--app-text-muted, #94a3b8);
  font-size: 12px;
  line-height: 1.4;
}

@keyframes typing {
  0%, 60%, 100% { opacity: 0.35; transform: translateY(0); }
  30% { opacity: 1; transform: translateY(-3px); }
}

@keyframes stream-cursor {
  0%, 45% { opacity: 1; }
  46%, 100% { opacity: 0; }
}

@media (max-width: 640px) {
  .context-panel {
    grid-template-columns: minmax(0, 1fr);
  }

  .conversation-field {
    grid-column: auto;
  }
}
</style>

<style lang="scss">
.codemaster-agent-drawer .el-drawer__header {
  margin-bottom: 0;
  padding: 14px 16px;
  border-bottom: 1px solid var(--app-border, #dbe4ef);
}

.codemaster-agent-drawer .el-drawer__body {
  padding: 0;
  overflow: hidden;
  display: flex;
  flex-direction: column;
}

@media (max-width: 640px) {
  .codemaster-agent-drawer.el-drawer {
    width: 100% !important;
  }
}

// Embedded mode: Element Plus renders the drawer as a fixed-position panel. Inside the Agent
// workspace it must fill its parent block instead, so the fixed positioning is replaced here
// rather than duplicating the whole conversation surface in a second component.
.codemaster-agent-drawer.is-embedded {
  position: absolute !important;
  inset: 0 !important;
  width: 100% !important;
  height: 100% !important;
  border-radius: 0;
  box-shadow: none;
}
</style>
