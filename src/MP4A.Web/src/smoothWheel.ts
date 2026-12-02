export function installSmoothWheel(root: HTMLElement) {
  const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)')
  let target: HTMLElement | undefined
  let frame = 0
  let destination = 0
  let position = 0
  let applied = 0
  let previousTime = 0

  function stop() {
    cancelAnimationFrame(frame)
    frame = 0
    target = undefined
  }

  function tick(now: number) {
    if (!target?.isConnected || reducedMotion.matches || Math.abs(target.scrollTop - applied) > 1) {
      stop()
      return
    }
    const elapsed = Math.max(0, Math.min(40, now - previousTime))
    previousTime = now
    position += (destination - position) * (1 - Math.exp(-elapsed / 75))
    const settled = Math.abs(destination - position) < 0.75
    // The event clamps the destination. Avoid measuring layout after writing each frame.
    applied = settled ? destination : position
    target.scrollTop = applied
    if (settled) stop()
    else frame = requestAnimationFrame(tick)
  }

  function wheel(event: WheelEvent) {
    if (event.defaultPrevented || reducedMotion.matches || event.ctrlKey || event.shiftKey ||
        Math.abs(event.deltaX) >= Math.abs(event.deltaY) || !(event.target instanceof Element) ||
        event.target.closest('select, textarea, input, [contenteditable], [role="slider"]')) return

    for (let element: Element | null = event.target; element && root.contains(element); element = element.parentElement) {
      if (!(element instanceof HTMLElement)) continue
      const max = element.scrollHeight - element.clientHeight
      if (max <= 1 || !/^(auto|scroll)$/.test(getComputedStyle(element).overflowY)) continue
      const unit = event.deltaMode === 1 ? 28 : event.deltaMode === 2 ? element.clientHeight : 1
      const delta = Math.max(-180, Math.min(180, event.deltaY * unit * 0.72))
      const current = element === target ? destination : element.scrollTop
      const next = Math.max(0, Math.min(max, current + delta))
      if (current === next) continue

      event.preventDefault()
      if (element !== target) {
        stop()
        target = element
        position = applied = element.scrollTop
        previousTime = performance.now()
        frame = requestAnimationFrame(tick)
      }
      destination = next
      return
    }
  }

  root.addEventListener('wheel', wheel, { passive: false })
  root.addEventListener('pointerdown', stop)
  root.addEventListener('keydown', stop)
  return () => {
    stop()
    root.removeEventListener('wheel', wheel)
    root.removeEventListener('pointerdown', stop)
    root.removeEventListener('keydown', stop)
  }
}
