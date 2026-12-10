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

// The composer copy is the only thing left that differs between the two modes: the switch
// itself is driven by the generate action, not by a tab.
export const agentModeCopy = value => {
  if (normalizeAgentMode(value) === AGENT_MODE.CODE) {
    return {
      placeholder: '补充结构要求，或说明要调整的地方',
      emptyTip: '需求已确认，可以开始生成数据关系'
    }
  }
  return {
    placeholder: '描述业务需求，例如：工程项目、材料入库、付款对账等',
    emptyTip: '先把需求聊清楚，确认后再生成数据关系'
  }
}

// Generation is only meaningful once the user has told us where the project lives.
export const canStartGeneration = (conversationId, providerId) =>
  Boolean(conversationId && providerId)
