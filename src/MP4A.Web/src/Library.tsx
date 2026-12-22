import { useVirtualizer } from '@tanstack/react-virtual'
import { ArrowLeft, Info, ListMusic, Minus, Play, Plus } from 'lucide-react'
import { motion } from 'motion/react'
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { CSSProperties, RefObject } from 'react'
import { useAmbient } from './Ambient'
import { Artwork } from './Artwork'
import { DiscoverCoverFlow } from './DiscoverCoverFlow'
import type { Album, Bridge, LibraryQuery, Page, Playlist, Track } from './bridge'
import { timeLabel, useResource } from './player'

export type Route = 'Discover' | 'Browse' | 'Library' | 'Playlists'
export type Detail = { kind: 'album'; item: Album } | { kind: 'playlist'; item: Playlist }
export type BrowsePosition = { scope: string; top: number }
type Item = Album | Playlist | Track
const pageSize = 60
const discoverySize = 6
const recentPages = new WeakMap<Bridge, Map<string, Page>>()

export function CatalogView({ bridge, revision, route, query, folder, detail, open, back, play, enqueue, inspect, recent, playingTrackId, browsePosition, browseScope,
  playlists, openPlaylist, playlistTools, reportSearchStatus }: {
  bridge: Bridge
  revision: number
  route: Route
  query: string
  folder: string
  detail: Detail | null
  open: (detail: Detail) => void
  back: () => void
  play: (id: string, albumId?: string, playlistId?: string) => void
  enqueue: (id: string) => void
  inspect?: (id: string) => void
  recent: Track[]
  playingTrackId?: string
  browsePosition?: RefObject<BrowsePosition | null>
  browseScope: string
  playlists: Playlist[]
  openPlaylist: (item: Playlist) => void
  reportSearchStatus: (message: string) => void
  playlistTools?: { create: () => void; import: () => void; add: (item: Playlist) => void
    remove: (playlistId: string, trackId: string) => void; export: (id: string) => void; delete: (item: Playlist) => void }
}) {
  const [scrollElement, setScrollElement] = useState<HTMLDivElement | null>(null)
  const [initialTop] = useState(() => browsePosition?.current?.scope === browseScope ? browsePosition.current.top : 0)
  const [restoring, setRestoring] = useState(initialTop > 0)
  const restorePending = useRef(restoring)
  const finishRestore = useCallback(() => {
    restorePending.current = false
    setRestoring(false)
  }, [])
  const savePosition = useCallback((element: HTMLDivElement) => {
    if (browsePosition && !restorePending.current)
      browsePosition.current = { scope: browseScope, top: element.scrollTop }
  }, [browsePosition, browseScope])
  useLayoutEffect(() => {
    if (!scrollElement) return
    savePosition(scrollElement)
    return () => savePosition(scrollElement)
  }, [scrollElement, savePosition])
  const requested = useRef(new Set<number>())
  const active = useRef(false)
  const albumTitleOnly = route === 'Library' && !detail && !!query
  const kind = detail || (route === 'Library' && !albumTitleOnly) ? 'tracks' : route === 'Playlists' ? 'playlists' : 'albums'
  const albumId = detail?.kind === 'album' ? detail.item.id : undefined
  const albumAmbient = useAmbient(detail?.kind === 'album' ? detail.item.artwork : undefined)
  const playlistId = detail?.kind === 'playlist' ? detail.item.id : undefined
  const discover = route === 'Discover' && !query && !detail
  const argsFor = useCallback((offset: number): LibraryQuery => ({
    kind, offset, limit: discover ? discoverySize : pageSize, ...(query && { query }), ...(albumId && { albumId }),
    ...(playlistId && { playlistId }), ...(folder && { folder }), ...(albumTitleOnly && { albumTitleOnly }),
  }), [kind, query, folder, albumId, playlistId, discover, albumTitleOnly])
  const keyFor = useCallback((offset: number) => JSON.stringify([revision, argsFor(offset)]), [revision, argsFor])
  let cached = recentPages.get(bridge)
  if (!cached) recentPages.set(bridge, cached = new Map())
  const pageCache = cached
  const firstPage = pageCache.get(keyFor(0))
  const [pages, setPages] = useState(() => new Map<number, Item[]>(firstPage ? [[0, firstPage.items]] : []))
  const [total, setTotal] = useState<number | null>(() => firstPage?.total ?? null)
  const [firstPageSettled, setFirstPageSettled] = useState(false)
  const [errors, setErrors] = useState(new Map<number, string>())
  const first = pages.get(0)?.[0]
  const albums = discover ? (pages.get(0) ?? []).filter(item => 'firstTrackId' in item) : []
  const failure = errors.entries().next().value
  useEffect(() => {
    if (query && !detail && firstPageSettled && !errors.has(0) && total !== null)
      reportSearchStatus(total === 0 ? 'No matches found.' : `${total} ${total === 1 ? kind.slice(0, -1) : kind} found.`)
  }, [query, detail, firstPageSettled, errors, total, kind, reportSearchStatus])

  const load = useCallback((offset: number) => {
    const requests = requested.current
    if (requests.has(offset)) return
    requests.add(offset)
    const key = keyFor(offset)
    const cached = pageCache.get(key)
    if (cached) {
      pageCache.delete(key)
      pageCache.set(key, cached)
      setPages(previous => new Map(previous).set(offset, cached.items))
      setTotal(cached.total)
    }
    void bridge.request('library', argsFor(offset)).then(result => {
      pageCache.delete(key)
      pageCache.set(key, result)
      if (pageCache.size > 64) pageCache.delete(pageCache.keys().next().value!)
      if (!active.current || requests !== requested.current) return
      setPages(previous => new Map(previous).set(offset, result.items))
      setTotal(result.total)
      if (offset === 0) setFirstPageSettled(true)
    }, (error: Error) => {
      if (!active.current || requests !== requested.current) return
      setErrors(previous => new Map(previous).set(offset, error.message))
      if (offset === 0) setFirstPageSettled(true)
    })
  }, [bridge, argsFor, keyFor, pageCache])

  useLayoutEffect(() => {
    active.current = true
    requested.current = new Set()
    setErrors(new Map())
    setFirstPageSettled(false)
    load(0)
    return () => { active.current = false }
  }, [load])

  useLayoutEffect(() => {
    if (restoring && firstPageSettled && total === 0)
      finishRestore()
  }, [restoring, firstPageSettled, total, finishRestore])

  function retry(offset: number) {
    setErrors(previous => {
      const next = new Map(previous)
      next.delete(offset)
      return next
    })
    requested.current.delete(offset)
    load(offset)
  }

  return <div className="catalog-scroll" ref={setScrollElement} onScroll={browsePosition ? event => savePosition(event.currentTarget) : undefined}
    tabIndex={0} aria-label={detail?.item.title ?? route}>
    <div className="catalog-content" style={restoring && !failure ? { visibility: 'hidden' } : undefined}>
      {detail ? <header className={'detail-header' + (albumId ? ' album-detail-header' : '')}
        style={albumId ? { '--detail-glow': albumAmbient.colors[0] } as CSSProperties : undefined}>
        <button className="back-link" onClick={back}><ArrowLeft size={16} /> Back to {route}</button>
        <div className="detail-identity">
          {detail.kind === 'album' ? <Artwork src={detail.item.artwork} preview={detail.item.artworkPreview} loading="eager" /> : <span className="playlist-art"><ListMusic /></span>}
          <div><h1>{detail.item.title}</h1>
            <p>{detail.kind === 'album' ? [detail.item.artist, detail.item.year].filter(Boolean).join(' · ')
              : playlists.find(item => item.id === detail.item.id)?.description || detail.item.description}</p>
            {detail.kind === 'album' && detail.item.edition && <p className="album-edition-detail">{detail.item.edition}</p>}
            <div className="tool-actions">
              {first && <button className="primary-action" onClick={() => play(first.id, albumId, playlistId)}><Play size={15} fill="currentColor" /> Play</button>}
              {detail.kind === 'playlist' && playlistTools && <>
                <button className="load-more" onClick={() => playlistTools.add(detail.item)}>Add tracks</button>
                <button className="load-more" onClick={() => playlistTools.export(detail.item.id)}>Export playlist</button>
                <button className="load-more playlist-delete" onClick={() => playlistTools.delete(detail.item)}>Delete playlist</button>
              </>}
            </div>
          </div>
        </div>
      </header> : <header className="screen-heading">
        <h1>{query ? 'Search results' : route}</h1>
        {query && <p>Matches for “{query}”</p>}
        {route === 'Playlists' && playlistTools && <div className="tool-actions">
          <button className="primary-action" onClick={playlistTools.create}><Plus size={16} /> New playlist</button>
          <button className="load-more" onClick={playlistTools.import}>Import .m3u or .m3u8</button>
        </div>}
      </header>}

      {!detail && !discover && <div className="section-heading">
        <h2>{kind === 'tracks' ? 'Songs' : kind === 'albums' ? 'Albums' : 'Your playlists'}</h2>
        {total !== null && total > 0 && <span>{total} {total === 1 ? kind.slice(0, -1) : kind}</span>}
      </div>}

      {failure && <div className="catalog-message catalog-error" role="alert">{failure[1]}
        <button className="back-link ml-2" onClick={() => retry(failure[0])}>Retry</button>
      </div>}
      {discover && <Discover bridge={bridge} revision={revision} folder={folder} albums={albums} recent={recent}
        playlists={playlists} openPlaylist={openPlaylist}
        open={open} play={play} enqueue={enqueue} inspect={inspect} />}
      {!discover && total !== null && total > 0 && <VirtualCatalog
        pages={pages} total={total} load={load} kind={kind} scrollElement={scrollElement} open={open}
        albumTracks={Boolean(albumId)} playingTrackId={playingTrackId}
        restoreTop={restoring ? initialTop : undefined} canClampScroll={firstPageSettled} onScrollRestored={finishRestore}
        play={id => play(id, albumId, playlistId)} enqueue={enqueue} inspect={inspect}
        remove={playlistId && playlistTools ? id => playlistTools.remove(playlistId, id) : undefined} />}
      {!failure && total === null && <p className="catalog-message" role="status">Loading your library…</p>}
      {total === 0 && <p className="catalog-message">{query ? 'No matches found.' : playlistId
        ? 'This playlist is empty. Add tracks from your library.' : 'There’s nothing here yet.'}</p>}
    </div>
  </div>
}

function Discover({ bridge, revision, folder, albums, recent, open, play, enqueue, inspect, playlists, openPlaylist }: {
  bridge: Bridge
  revision: number
  folder: string
  albums: Album[]
  recent: Track[]
  open: (detail: Detail) => void
  play: (id: string, albumId?: string) => void
  enqueue: (id: string) => void
  inspect?: (id: string) => void
  playlists: Playlist[]
  openPlaylist: (item: Playlist) => void
}) {
  const loadTracks = useCallback(() => bridge.request('library', { kind: 'tracks', offset: 0, limit: discoverySize,
    ...(folder && { folder }) }), [bridge, folder, revision])
  const { data, error } = useResource(loadTracks)
  const tracks = recent.length ? recent : data?.items.filter(item => 'albumId' in item)

  return <>
    <DiscoverCoverFlow key={revision} bridge={bridge} open={item => open({ kind: 'album', item })} />
    {!!playlists.length && <section className="home-playlists" aria-label="Playlists">
      <h2>Playlists</h2>
      <div className="home-playlist-grid">{playlists.map(item =>
        <PlaylistCard key={item.id} item={item} open={() => openPlaylist(item)} />)}</div>
    </section>}
    <div className="discover-sections">
      <section className="discover-tracks">
        <h2>{recent.length ? 'Recently Played' : 'Library Tracks'}</h2>
        {tracks?.map(track => <TrackRow key={track.id} item={track} play={play} enqueue={enqueue} inspect={inspect} />)}
        {!tracks && <p className="catalog-message">{error ?? 'Loading tracks…'}</p>}
        {tracks?.length === 0 && <p className="catalog-message">No tracks in this view.</p>}
      </section>
      {albums.length > 0 && <section className="discover-albums">
        <h2>From Your Library</h2>
        <div className="discover-album-grid">
          {albums.map(album => <AlbumCard key={album.id} item={album} open={() => open({ kind: 'album', item: album })} />)}
        </div>
      </section>}
    </div>
  </>
}

function pageOffset(index: number) {
  return Math.floor(index / pageSize) * pageSize
}

function VirtualCatalog({ pages, total, load, kind, scrollElement, open, play, enqueue, inspect, remove, albumTracks, playingTrackId, restoreTop, canClampScroll, onScrollRestored }: {
  pages: Map<number, Item[]>
  total: number
  load: (offset: number) => void
  kind: LibraryQuery['kind']
  scrollElement: HTMLDivElement | null
  open: (detail: Detail) => void
  play: (id: string) => void
  enqueue: (id: string) => void
  inspect?: (id: string) => void
  remove?: (id: string) => void
  albumTracks: boolean
  playingTrackId?: string
  restoreTop?: number
  canClampScroll: boolean
  onScrollRestored: () => void
}) {
  const list = useRef<HTMLDivElement>(null)
  const [geometry, setGeometry] = useState<{ width: number; margin: number }>()
  const { width, margin } = geometry ?? { width: 1000, margin: 0 }
  const grid = kind !== 'tracks'
  const columns = grid ? Math.max(1, Math.min(6, Math.floor((width + 16) / 145))) : 1
  const rowHeight = grid ? Math.floor((width - (columns - 1) * 16) / columns) + 66 : 64
  const rowCount = Math.ceil(total / columns)

  useLayoutEffect(() => {
    const element = list.current
    if (!element || !scrollElement) return
    const measure = () => {
      const margin = Math.round(element.getBoundingClientRect().top - scrollElement.getBoundingClientRect().top + scrollElement.scrollTop)
      const width = element.clientWidth
      setGeometry(previous => previous?.margin === margin && previous.width === width ? previous : { margin, width })
    }
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(scrollElement)
    if (element.parentElement) observer.observe(element.parentElement)
    return () => observer.disconnect()
  }, [scrollElement])

  const rows = useVirtualizer({
    count: rowCount,
    getScrollElement: () => scrollElement,
    estimateSize: () => rowHeight,
    scrollMargin: margin,
    initialOffset: restoreTop,
    overscan: 4,
  })

  useLayoutEffect(() => { rows.measure() }, [rows, rowHeight, columns])

  const gridHeight = rows.getTotalSize()
  useLayoutEffect(() => {
    if (restoreTop === undefined || !scrollElement || !geometry || gridHeight !== rowCount * rowHeight) return
    const maxTop = Math.max(0, scrollElement.scrollHeight - scrollElement.clientHeight)
    // A cached first page can report a shorter grid until the current catalog reply arrives.
    if (restoreTop > maxTop && !canClampScroll) return
    rows.scrollToOffset(Math.min(restoreTop, maxTop))
    onScrollRestored()
  }, [scrollElement, rows, restoreTop, geometry, gridHeight, rowCount, rowHeight, canClampScroll, onScrollRestored])

  const visible = rows.getVirtualItems()
  const firstRow = visible[0]?.index
  const lastRow = visible.at(-1)?.index
  useEffect(() => {
    if (firstRow === undefined || lastRow === undefined) return
    const start = pageOffset(firstRow * columns)
    const end = pageOffset(Math.min(total - 1, (lastRow + 1) * columns - 1))
    for (let offset = start; offset <= end; offset += pageSize)
      load(offset)
  }, [firstRow, lastRow, columns, total, load])

  return <div ref={list} role="list" className="virtual-catalog" style={{ height: gridHeight }}>
    {visible.map(row => <div key={row.key} role="presentation" className="virtual-row"
      style={{ transform: 'translateY(' + (row.start - margin) + 'px)', height: row.size, gridTemplateColumns: 'repeat(' + columns + ', minmax(0, 1fr))' }}>
      {Array.from({ length: Math.min(columns, total - row.index * columns) }, (_, column) => {
        const index = row.index * columns + column
        const offset = pageOffset(index)
        const item = pages.get(offset)?.[index - offset]
        if (!item) return <div key={index} aria-hidden="true" className={'catalog-placeholder ' + (grid ? 'catalog-placeholder-art' : 'catalog-placeholder-track')} />
        return <div role="listitem" key={item.id}>
          {'albumId' in item ? <TrackRow item={item} play={play} enqueue={enqueue} inspect={inspect} remove={remove}
            albumNumber={albumTracks ? item.number || index + 1 : undefined} playing={albumTracks && item.id === playingTrackId} />
            : 'firstTrackId' in item ? <AlbumCard item={item} open={() => open({ kind: 'album', item })} />
              : <PlaylistCard item={item} open={() => open({ kind: 'playlist', item })} />}
        </div>
      })}
    </div>)}
  </div>
}

function AlbumCard({ item, open }: { item: Album; open: () => void }) {
  return <motion.button className="album-card" onClick={open} whileTap={{ scale: 0.97 }}>
    <Artwork src={item.artwork} preview={item.artworkPreview} />
    <strong>{item.title}</strong><span>{item.artist}</span>
    {item.edition && <span className="album-edition" title={item.edition}>{item.edition}</span>}
  </motion.button>
}

function PlaylistCard({ item, open }: { item: Playlist; open: () => void }) {
  return <motion.button className="album-card" onClick={open} whileTap={{ scale: 0.97 }}>
    <span className="playlist-art"><ListMusic /></span>
    <strong>{item.title}</strong><span>{item.description}</span>
  </motion.button>
}

function TrackRow({ item, play, enqueue, inspect, remove, albumNumber, playing = false }: {
  item: Track; play: (id: string) => void; enqueue: (id: string) => void; inspect?: (id: string) => void
  albumNumber?: number; playing?: boolean; remove?: (id: string) => void
}) {
  return <div className={['track-row', inspect && 'with-inspector', albumNumber !== undefined && 'album-track-row'].filter(Boolean).join(' ')}
    data-playing={playing || undefined}>
    <button className="track-link" onClick={() => play(item.id)} aria-label={'Play ' + item.title} aria-current={playing || undefined}>
      {albumNumber === undefined ? <Artwork src={item.artwork} preview={item.artworkPreview} />
        : <span className="album-track-number" aria-hidden="true">{playing
          ? <span className="track-equalizer"><i /><i /><i /></span>
          : String(albumNumber).padStart(2, '0')}</span>}
      <span className="min-w-0"><strong>{item.title}</strong><small>{item.artist}</small></span>
    </button>
    {albumNumber === undefined && <span className="track-album">{item.album}</span>}
    <time>{timeLabel(item.duration)}</time>
    {remove ? <button className="icon-button" aria-label={'Remove ' + item.title + ' from playlist'} title="Remove from playlist"
      onClick={() => remove(item.id)}><Minus size={16} /></button>
      : <button className="icon-button" aria-label={'Add ' + item.title + ' to queue'} title="Add to queue" onClick={() => enqueue(item.id)}><Plus size={16} /></button>}
    {inspect && <button className="icon-button" aria-label={'Details for ' + item.title} title="Track details" onClick={() => inspect(item.id)}><Info size={16} /></button>}
  </div>
}
