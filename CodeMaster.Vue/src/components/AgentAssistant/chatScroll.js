export const BOTTOM_FOLLOW_THRESHOLD_PX = 48

/**
 * Whether a scroll container is close enough to the bottom to keep following new content.
 * Invalid / unmeasured containers are treated as being at the bottom so the first render
 * still scrolls to the latest message instead of silently leaving the user at the top.
 */
export function isNearBottom(
  { scrollTop = 0, clientHeight = 0, scrollHeight = 0 } = {},
  threshold = BOTTOM_FOLLOW_THRESHOLD_PX
) {
  if (!Number.isFinite(scrollTop) || !Number.isFinite(clientHeight) || !Number.isFinite(scrollHeight)) {
    return true
  }
  return scrollHeight - scrollTop - clientHeight <= threshold
}
