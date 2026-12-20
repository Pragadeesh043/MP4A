import { useEffect, useRef } from 'react'
import type { ReactNode } from 'react'
import { X } from 'lucide-react'
import { IconButton } from './NowPlaying'

export function ToolDialog({ title, close, children, compact }: { title: string; close: () => void; children: ReactNode; compact?: boolean }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const startedOutside = useRef(false)
  useEffect(() => {
    const element = dialog.current
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    element?.showModal()
    element?.querySelector<HTMLElement>('input, select, textarea, button:not([disabled]), [tabindex="0"]')?.focus()
    return () => {
      element?.close()
      if (opener?.isConnected) opener.focus()
    }
  }, [])
  function outside(element: HTMLDialogElement, x: number, y: number) {
    const { left, right, top, bottom } = element.getBoundingClientRect()
    return x < left || x > right || y < top || y > bottom
  }
  return <dialog ref={dialog} className="tool-dialog glass" data-compact={compact || undefined} aria-label={title}
    onCancel={event => { event.preventDefault(); close() }}
    onPointerDown={event => {
      startedOutside.current = event.target === event.currentTarget &&
        outside(event.currentTarget, event.clientX, event.clientY)
    }}
    onClick={event => {
      if (startedOutside.current && event.target === event.currentTarget &&
          outside(event.currentTarget, event.clientX, event.clientY)) close()
      startedOutside.current = false
    }}>
    <header className="tool-header"><h2>{title}</h2><IconButton label={'Close ' + title} action={close}><X size={19} /></IconButton></header>
    <div className="tool-content">{children}</div>
  </dialog>
}
