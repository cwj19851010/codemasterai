import test from 'node:test'
import assert from 'node:assert/strict'
import { isNearBottom } from '../src/components/AgentAssistant/chatScroll.js'

test('chat stays pinned to bottom when the panel is at the end', () => {
  assert.equal(isNearBottom({ scrollTop: 900, clientHeight: 100, scrollHeight: 1000 }), true)
})

test('chat stops following after the user scrolls meaningfully above the bottom', () => {
  assert.equal(isNearBottom({ scrollTop: 700, clientHeight: 100, scrollHeight: 1000 }), false)
})

test('small gaps still count as bottom so streaming updates keep following', () => {
  assert.equal(isNearBottom({ scrollTop: 970, clientHeight: 100, scrollHeight: 1100 }), true)
})

test('unmeasured panels are treated as bottom-following', () => {
  assert.equal(isNearBottom({}), true)
})
