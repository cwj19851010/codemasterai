export const AGENT_MODE = Object.freeze({
  REQUIREMENTS: 'Requirements',
  CODE: 'Code'
})

export const DEFAULT_AGENT_MODE = AGENT_MODE.REQUIREMENTS

export const normalizeAgentMode = value => {
  if (String(value || '').toLowerCase() === AGENT_MODE.CODE.toLowerCase()) {
    return AGENT_MODE.CODE
  }
  return AGENT_MODE.REQUIREMENTS
}

export const isCodeMode = value => normalizeAgentMode(value) === AGENT_MODE.CODE

export const agentModeLabel = value =>
  normalizeAgentMode(value) === AGENT_MODE.CODE ? '结构生成' : '需求设计'

// The two pages differ in far more than a title, so keep the copy in one place.
// "结构生成" rather than "生成代码": this stage writes entities, fields and relations into the
// project. Code generation is a later, separate step on the project page.
export const agentModeCopy = value => {
  if (normalizeAgentMode(value) === AGENT_MODE.CODE) {
    return {
      tab: '结构生成',
      hint: '已授权写入：对话会把确认的需求写成实体、字段和关系，不会直接生成代码。',
      placeholder: '补充结构要求，或说明要调整的地方',
      emptyTip: '需求已确认，可以开始生成数据关系'
    }
  }
  return {
    tab: '需求设计',
    hint: '此页只讨论需求，不会修改任何元数据，也不会生成代码。',
    placeholder: '描述业务需求，例如：工程项目、材料入库、付款对账等',
    emptyTip: '先把需求聊清楚，确认后再生成数据关系'
  }
}

// Generation is only meaningful once the user has told us where the project lives.
export const canStartGeneration = (conversationId, providerId) =>
  Boolean(conversationId && providerId)
