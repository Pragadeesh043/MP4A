import { CircleHelp } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'

export function HelpTip({ label, children }: { label: string; children: string }) {
  const [open, setOpen] = useState(false)
  const id = useId()
  const timer = useRef<number>(undefined)

  const show = () => {
    window.clearTimeout(timer.current)
    setOpen(true)
    timer.current = window.setTimeout(() => setOpen(false), 10000)
  }
  const hide = () => {
    window.clearTimeout(timer.current)
    setOpen(false)
  }

  useEffect(() => () => window.clearTimeout(timer.current), [])

  return <span className="help-tip" onMouseEnter={show} onMouseLeave={hide}>
    <button type="button" aria-label={`About ${label}`} aria-expanded={open} aria-describedby={open ? id : undefined}
      onFocus={show} onBlur={hide} onClick={show}>
      <CircleHelp size={13} aria-hidden="true" />
    </button>
    {open && <span id={id} className="help-tip-popup" role="tooltip">{children}</span>}
  </span>
}
