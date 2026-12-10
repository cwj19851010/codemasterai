<template>
  <div class="agent-workspace">
    <!-- 左栏：项目列表。选中项由内嵌对话组件持有，这里只做展示与转发。 -->
    <aside class="ws-sidebar">
      <div class="ws-sidebar-head">
        <div class="ws-title">
          <el-icon><MagicStick /></el-icon>
          <span>Agent 工作台</span>
        </div>
        <el-tooltip content="新建项目" placement="bottom">
          <el-button text circle :icon="Plus" aria-label="新建项目" @click="openCreateProject" />
        </el-tooltip>
      </div>

      <div class="ws-sidebar-label">
        <span>项目</span>
        <span class="ws-count">{{ projects.length }}</span>
      </div>

      <el-scrollbar class="ws-project-scroll">
        <div class="ws-project-list">
          <button
            v-for="project in projects"
            :key="project.id"
            type="button"
            class="ws-project"
            :class="{ 'is-active': sameId(project.id, selectedProjectId) }"
            @click="handleSelectProject(project.id)"
          >
            <span class="ws-project-icon">{{ projectInitial(project) }}</span>
            <span class="ws-project-text">
              <strong>{{ project.displayName || project.projectName }}</strong>
              <small>{{ project.projectName }}</small>
            </span>
          </button>

          <div v-if="!projects.length" class="ws-empty">
            还没有项目
            <el-button link type="primary" @click="openCreateProject">去创建</el-button>
          </div>
        </div>
      </el-scrollbar>
    </aside>

    <!-- 右栏：上方历史对话，下方对话区 -->
    <section class="ws-main">
      <div class="ws-conversations">
        <div class="ws-conversations-head">
          <div class="ws-conversations-title">
            <el-icon><ChatLineRound /></el-icon>
            <span>历史对话</span>
            <span v-if="conversations.length" class="ws-count">{{ conversations.length }}</span>
          </div>
          <el-button
            size="small"
            text
            :icon="EditPen"
            :disabled="!selectedProjectId"
            @click="handleNewConversation"
          >
            新对话
          </el-button>
        </div>

        <el-scrollbar class="ws-conversation-scroll">
          <div class="ws-conversation-list">
            <div
              v-for="conversation in conversations"
              :key="conversation.id"
              class="ws-conversation"
              :class="{ 'is-active': sameId(conversation.id, activeConversationId) }"
              @click="handleSelectConversation(conversation.id)"
            >
              <div class="ws-conversation-main">
                <strong>{{ conversation.title || '未命名对话' }}</strong>
                <small>{{ formatTime(conversation.updateTime || conversation.createTime) }}</small>
              </div>
              <el-button
                class="ws-conversation-delete"
                text
                circle
                size="small"
                :icon="Delete"
                aria-label="删除对话"
                @click.stop="handleRemoveConversation(conversation)"
              />
            </div>

            <div v-if="!conversations.length" class="ws-empty compact">
              {{ selectedProjectId ? '还没有对话，直接在下方向 Agent 描述需求' : '先在左侧选择一个项目' }}
            </div>
          </div>
        </el-scrollbar>
      </div>

      <div class="ws-chat">
        <agent-drawer ref="agentRef" embedded />
      </div>
    </section>

    <!-- Creating a project happens in place: closing this dialog leaves the user on the workspace. -->
    <project-create-wizard v-model="createWizardVisible" @initialized="handleProjectCreated" />
  </div>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { ElMessageBox } from 'element-plus'
import { ChatLineRound, Delete, EditPen, MagicStick, Plus } from '@element-plus/icons-vue'
import AgentDrawer from '@/components/AgentAssistant/AgentDrawer.vue'
import ProjectCreateWizard from '@/components/AgentAssistant/ProjectCreateWizard.vue'

const agentRef = ref()
const createWizardVisible = ref(false)

// The embedded drawer owns this state. Reading it through the exposed proxy keeps a single
// source of truth instead of duplicating the project and conversation lists in the shell.
const projects = computed(() => agentRef.value?.projects || [])
const conversations = computed(() => agentRef.value?.conversations || [])
const selectedProjectId = computed(() => agentRef.value?.selectedProjectId || '')
const activeConversationId = computed(() => agentRef.value?.activeConversationId || '')

const sameId = (left, right) => String(left ?? '') === String(right ?? '')

// Opening the workspace with nothing selected shows an empty conversation surface, so the
// first project is picked once the drawer has loaded its list.
let autoSelected = false
watch(
  projects,
  list => {
    if (autoSelected || !list.length) return
    if (selectedProjectId.value) {
      autoSelected = true
      return
    }
    autoSelected = true
    agentRef.value?.selectProject(list[0].id)
  },
  { immediate: true }
)

const handleSelectProject = projectId => {
  agentRef.value?.selectProject(projectId)
}

const handleSelectConversation = conversationId => {
  agentRef.value?.selectConversation(conversationId)
}

const handleNewConversation = () => {
  agentRef.value?.startNewConversation()
}

const handleRemoveConversation = async conversation => {
  try {
    await ElMessageBox.confirm(
      `删除对话「${conversation.title || '未命名对话'}」及其待确认操作？`,
      '删除对话',
      { type: 'warning', confirmButtonText: '删除', cancelButtonText: '取消' }
    )
  } catch {
    return
  }
  await agentRef.value?.removeConversation(conversation.id)
}

const openCreateProject = () => {
  createWizardVisible.value = true
}

// The wizard owns creation and initialization. Once it reports the new project, refresh the
// drawer's list and select it, so the workspace stays put instead of sending the user away.
const handleProjectCreated = async projectId => {
  createWizardVisible.value = false
  await agentRef.value?.refreshProjects()
  await agentRef.value?.selectProject(String(projectId))
}

const projectInitial = project => {
  const name = project.displayName || project.projectName || '?'
  return name.trim().charAt(0).toUpperCase()
}

const formatTime = value => {
  if (!value) return ''
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return ''
  const now = new Date()
  const sameDay = date.toDateString() === now.toDateString()
  return sameDay
    ? date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    : date.toLocaleDateString([], { month: '2-digit', day: '2-digit' })
}
</script>

<style scoped lang="scss">
.agent-workspace {
  display: flex;
  height: calc(100vh - 136px);
  min-height: 520px;
  background: var(--app-bg, #f4f7fb);
  color: var(--app-text, #1f2937);
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 12px;
  overflow: hidden;
}

/* ---------- 左栏 ---------- */
.ws-sidebar {
  width: 264px;
  flex: none;
  display: flex;
  flex-direction: column;
  min-height: 0;
  background: var(--app-header-bg, #fff);
  border-right: 1px solid var(--app-border, #dbe4ef);
}

.ws-sidebar-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding: 14px 14px 10px;

  .ws-title {
    display: flex;
    align-items: center;
    gap: 8px;
    font-size: 14px;
    font-weight: 650;
    letter-spacing: -0.01em;
    color: var(--app-text, #1f2937);

    .el-icon {
      color: var(--app-primary, #2563eb);
    }
  }
}

.ws-sidebar-label {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 16px 8px;
  font-size: 12px;
  font-weight: 600;
  color: var(--app-text-muted, #64748b);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}

.ws-count {
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  border-radius: 9px;
  background: rgba(var(--app-primary-rgb, 37, 99, 235), 0.1);
  color: var(--app-primary, #2563eb);
  font-size: 11px;
  line-height: 18px;
  text-align: center;
  letter-spacing: 0;
}

.ws-project-scroll {
  flex: 1 1 auto;
  min-height: 0;
}

.ws-project-list {
  padding: 0 8px 12px;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.ws-project {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  padding: 8px 10px;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition: background-color 0.15s ease;

  &:hover {
    background: rgba(var(--app-primary-rgb, 37, 99, 235), 0.06);
  }

  &.is-active {
    background: rgba(var(--app-primary-rgb, 37, 99, 235), 0.12);

    .ws-project-icon {
      background: var(--app-primary, #2563eb);
      color: #fff;
    }

    .ws-project-text strong {
      color: var(--app-primary, #2563eb);
    }
  }
}

.ws-project-icon {
  width: 28px;
  height: 28px;
  flex: none;
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: 8px;
  background: rgba(var(--app-primary-rgb, 37, 99, 235), 0.1);
  color: var(--app-primary, #2563eb);
  font-size: 13px;
  font-weight: 700;
  transition: background-color 0.15s ease, color 0.15s ease;
}

.ws-project-text {
  display: flex;
  flex-direction: column;
  min-width: 0;

  strong {
    font-size: 13px;
    font-weight: 600;
    color: var(--app-text, #1f2937);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  small {
    font-size: 11px;
    color: var(--app-text-muted, #64748b);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }
}

/* ---------- 右栏 ---------- */
.ws-main {
  flex: 1 1 auto;
  min-width: 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
}

.ws-conversations {
  flex: none;
  border-bottom: 1px solid var(--app-border, #dbe4ef);
  background: var(--app-header-bg, #fff);
}

.ws-conversations-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 10px 16px 6px;
}

.ws-conversations-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  font-weight: 650;
  color: var(--app-text, #1f2937);

  .el-icon {
    color: var(--app-primary, #2563eb);
  }
}

.ws-conversation-scroll {
  max-height: 132px;
}

.ws-conversation-list {
  display: flex;
  gap: 8px;
  padding: 2px 16px 12px;
  overflow-x: auto;
  scrollbar-width: thin;
}

.ws-conversation {
  position: relative;
  flex: 0 0 208px;
  display: flex;
  align-items: flex-start;
  gap: 6px;
  padding: 9px 10px;
  border: 1px solid var(--app-border, #dbe4ef);
  border-radius: 10px;
  background: var(--app-bg, #f8fafc);
  cursor: pointer;
  transition: border-color 0.15s ease, background-color 0.15s ease;

  &:hover {
    border-color: rgba(var(--app-primary-rgb, 37, 99, 235), 0.45);
  }

  &.is-active {
    border-color: var(--app-primary, #2563eb);
    background: rgba(var(--app-primary-rgb, 37, 99, 235), 0.08);
  }

  &:hover .ws-conversation-delete {
    opacity: 1;
  }
}

.ws-conversation-main {
  display: flex;
  flex-direction: column;
  gap: 3px;
  min-width: 0;
  flex: 1 1 auto;

  strong {
    font-size: 12.5px;
    font-weight: 600;
    color: var(--app-text, #1f2937);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  small {
    font-size: 11px;
    color: var(--app-text-muted, #64748b);
  }
}

.ws-conversation-delete {
  flex: none;
  opacity: 0;
  transition: opacity 0.15s ease;
}

.ws-chat {
  position: relative;
  flex: 1 1 auto;
  min-height: 0;
  overflow: hidden;
}

/* Element Plus wraps the drawer in a fixed-position overlay even when the mask is off. Inside
   the workspace that wrapper must stay within the conversation area, otherwise the drawer
   covers the project and conversation panes as well. */
.ws-chat :deep(.el-overlay),
.ws-chat :deep(.is-drawer) {
  position: absolute !important;
  inset: 0 !important;
  width: 100% !important;
  height: 100% !important;
  background: transparent !important;
}

.ws-empty {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 18px 12px;
  font-size: 12px;
  color: var(--app-text-muted, #64748b);

  &.compact {
    flex: none;
    padding: 10px 4px;
  }
}

@media (max-width: 900px) {
  .ws-sidebar {
    width: 200px;
  }

  .ws-conversation {
    flex-basis: 176px;
  }
}
</style>
