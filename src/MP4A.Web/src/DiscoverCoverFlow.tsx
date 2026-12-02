import { AnimatePresence, motion, useIsPresent, useReducedMotion } from 'motion/react'
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties } from 'react'
import { createPortal } from 'react-dom'
import { useAmbient } from './Ambient'
import { Artwork } from './Artwork'
import type { Album, Bridge } from './bridge'
import { useResource } from './player'

const dwellMilliseconds = 4000
const pageSize = 24
const pageFor = (index: number) => Math.floor(index / pageSize) * pageSize
const wrapIndex = (index: number, count: number) => (index % count + count) % count
const albumPage = (bridge: Bridge, offset: number) =>
  bridge.request('library', { kind: 'albums', discoverAlbums: true, offset, limit: pageSize })

function shuffledIndices(count: number) {
  const indices = Array.from({ length: count }, (_, index) => index)
  for (let index = count - 1; index > 0; index--) {
    const other = Math.floor(Math.random() * (index + 1))
    const value = indices[index]
    indices[index] = indices[other]
    indices[other] = value
  }
  return indices
}

function distanceFrom(position: number, center: number, count: number) {
  const radius = Math.floor(count / 2)
  return (position - center + count + radius) % count - radius
}

export function DiscoverCoverFlow({ bridge, open }: {
  bridge: Bridge
  open: (album: Album) => void
}) {
  const load = useCallback(() => albumPage(bridge, 0), [bridge])
  const { data } = useResource(load)
  if (!data?.total) return null
  return <CoverFlow key={data.total} bridge={bridge} count={data.total} initial={data.items as Album[]} open={open} />
}

function CoverFlow({ bridge, count, initial, open }: {
  bridge: Bridge; count: number; initial: Album[]; open: (album: Album) => void
}) {
  const [selection, setSelection] = useState({ index: 0, wraps: {} as Record<string, number> })
  const [order] = useState(() => shuffledIndices(count))
  const [pages, setPages] = useState(() => new Map([[0, initial]]))
  const [hovered, setHovered] = useState(false)
  const [focused, setFocused] = useState(false)
  const [ambientHost, setAmbientHost] = useState<Element | null>(null)
  const carousel = useRef<HTMLElement | null>(null)
  const attachAmbient = useCallback((node: HTMLElement | null) => {
    carousel.current = node
    if (node) setAmbientHost(node.closest('.main-panel'))
  }, [])
  const centeredCover = useRef<HTMLButtonElement>(null)
  const focusCentered = useRef(false)
  const reducedMotion = useReducedMotion()
  const routePresent = useIsPresent()
  const active = selection.index % count
  const getAlbum = (position: number) => pages.get(pageFor(order[position]))?.[order[position] % pageSize]
  const album = getAlbum(active)
  const { colors } = useAmbient(album?.artwork)
  const duration = reducedMotion ? 0 : .9
  const positions = Array.from({ length: Math.min(5, count) }, (_, i) =>
    (active + count + i - Math.floor(Math.min(5, count) / 2)) % count)

  useEffect(() => {
    const offsets = [...new Set(Array.from({ length: 9 }, (_, i) => pageFor(order[wrapIndex(active + i - 4, count)])))]
    const missing = offsets.filter(offset => !pages.has(offset))
    if (missing.length === 0) return
    let canceled = false
    void Promise.allSettled(missing.map(async offset => [offset, (await albumPage(bridge, offset)).items as Album[]] as const))
      .then(results => {
        const loaded = results.flatMap(result => result.status === 'fulfilled' ? [result.value] : [])
        if (!canceled && loaded.length) setPages(previous => new Map([...previous, ...loaded]))
      })
    return () => { canceled = true }
  }, [active, bridge, count, order, pages])

  useLayoutEffect(() => {
    if (focusCentered.current) centeredCover.current?.focus({ preventScroll: true })
    focusCentered.current = false
  }, [active])

  function move(step: number) {
    setSelection(previous => {
      const from = previous.index % count
      const index = (from + step + count) % count
      if (!getAlbum(index)) return previous
      const wraps = { ...previous.wraps }
      if (count <= 5) {
        order.forEach((albumIndex, position) => {
          const item = initial[albumIndex]
          if (Math.abs(distanceFrom(position, from, count) - distanceFrom(position, index, count)) > 1)
            wraps[item.id] = (wraps[item.id] ?? 0) + 1
        })
      }
      return { index, wraps }
    })
  }

  useEffect(() => {
    if (count < 2 || hovered || focused || reducedMotion) return
    const timer = window.setInterval(() => {
      if (!document.hidden && !carousel.current?.contains(document.activeElement)) move(1)
    }, dwellMilliseconds)
    const restart = () => { if (!document.hidden) setSelection(value => ({ ...value })) }
    document.addEventListener('visibilitychange', restart)
    return () => {
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', restart)
    }
  }, [selection, count, hovered, focused, reducedMotion, pages])

  return <section ref={attachAmbient}
    className="discover-cover-flow" aria-label="Featured album covers" aria-roledescription="carousel"
    onPointerEnter={event => { if (event.pointerType !== 'touch') setHovered(true) }}
    onPointerLeave={() => setHovered(false)}
    onFocus={() => setFocused(true)}
    onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) setFocused(false) }}
    onKeyDown={event => {
      if (count < 2 || (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight')) return
      event.preventDefault()
      focusCentered.current = true
      move(event.key === 'ArrowLeft' ? -1 : 1)
    }}>
    {ambientHost && createPortal(<motion.div className="cover-flow-ambient" aria-hidden="true"
      initial={{ opacity: 0 }} animate={{ opacity: routePresent ? 1 : 0 }}
      transition={{ duration: reducedMotion ? 0 : .16 }}>
      <div className="cover-flow-gradient" style={{
        '--player-glow-primary': 'rgb(' + colors[0] + ')',
        '--player-glow-secondary': 'rgb(' + colors[1] + ')'
      } as CSSProperties} />
    </motion.div>, ambientHost)}
    <div className="cover-flow-stage">
      {positions.map(position => {
        const item = getAlbum(position)
        if (!item) return null
        const distance = distanceFrom(position, active, count)
        const centered = position === active
        const wrap = selection.wraps[item.id] ?? 0
        return <button type="button" key={item.id + ':' + wrap} className="cover-flow-cover"
          ref={centered ? centeredCover : undefined}
          data-wrapped={count > 5 || wrap > 0 || undefined}
          style={{ '--distance': distance, '--angle': Math.sign(distance) * -32,
            '--depth': Math.abs(distance), zIndex: count - Math.abs(distance) } as CSSProperties}
          aria-label={'Open album ' + item.title} aria-current={centered || undefined}
          tabIndex={centered ? 0 : -1} onClick={() => open(item)}>
          <Artwork src={item.artwork} preview={item.artworkPreview} loading="eager" />
        </button>
      })}
    </div>
    <div className="cover-flow-caption" aria-live={focused ? 'polite' : 'off'}>
      <AnimatePresence initial={false}>
        {album && <motion.h2 key={album.id} initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }}
          transition={{ duration: duration / 2 }}>{album.title}</motion.h2>}
      </AnimatePresence>
    </div>
  </section>
}
