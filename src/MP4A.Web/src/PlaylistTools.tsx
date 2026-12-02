import { useCallback, useState } from 'react'
import type { Bridge, Playlist, Track } from './bridge'
import { useResource } from './player'

export function CreatePlaylist({ create }: { create: (title: string) => Promise<unknown> }) {
  const [title, setTitle] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  return <form className="tool-form" onSubmit={event => {
    event.preventDefault()
    if (busy || !title.trim()) return
    setBusy(true)
    void create(title.trim()).catch((failure: Error) => setError(failure.message)).finally(() => setBusy(false))
  }}>
    <label>Playlist name<input autoFocus required maxLength={120} value={title} onChange={event => setTitle(event.target.value)} /></label>
    <button className="primary-action" disabled={busy || !title.trim()}>Create playlist</button>
    {error && <p role="alert">{error}</p>}
  </form>
}

export function DeletePlaylist({ playlist, remove, cancel }: {
  playlist: Playlist; remove: () => Promise<unknown>; cancel: () => void
}) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  return <div className="tool-form">
    <p>Delete “{playlist.title}”? Your audio files will stay in the library.</p>
    <div className="tool-actions">
      <button autoFocus className="load-more" disabled={busy} onClick={cancel}>Cancel</button>
      <button className="load-more playlist-delete" disabled={busy} onClick={() => {
        setBusy(true)
        void remove().catch((failure: Error) => setError(failure.message)).finally(() => setBusy(false))
      }}>Delete playlist</button>
    </div>
    {error && <p role="alert">{error}</p>}
  </div>
}

const pageSize = 30

export function AddPlayingTrack({ bridge, track, complete }: {
  bridge: Bridge; track: Track; complete: (message: string) => void
}) {
  const [creating, setCreating] = useState(false)
  const [offset, setOffset] = useState(0)
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState('')
  const load = useCallback(() => bridge.request('library', { kind: 'playlists', offset, limit: pageSize }), [bridge, offset])
  const { data, error } = useResource(load)
  return <div className="tool-form">
    <p><strong>{track.title}</strong></p>
    {creating ? <CreatePlaylist create={title => bridge.request('createPlaylist', { title, trackId: track.id })
      .then(item => complete('Added to ' + item.title + '.'))} /> : <>
      <button autoFocus className="load-more" disabled={busy} onClick={() => setCreating(true)}>New playlist…</button>
      {data?.items.filter(item => 'description' in item).map(item =>
        <button className="playlist-picker-choice" key={item.id} disabled={busy} onClick={() => {
          setBusy(true)
          setFailure('')
          void bridge.request('editPlaylist', { playlistId: item.id, trackId: track.id, action: 'add' })
            .then(added => complete(added ? 'Added to ' + item.title + '.' : 'Already in ' + item.title + '.'),
              (reason: Error) => setFailure(reason.message)).finally(() => setBusy(false))
        }}>{item.title}</button>)}
      {data?.total === 0 && <p>No playlists yet.</p>}
      {(error || failure) && <p role="alert">{failure || error}</p>}
      <div className="tool-actions">
        {offset > 0 && <button className="load-more" disabled={busy} onClick={() => setOffset(offset - pageSize)}>Previous</button>}
        {data && offset + pageSize < data.total && <button className="load-more" disabled={busy} onClick={() => setOffset(offset + pageSize)}>Next</button>}
      </div>
    </>}
  </div>
}

export function AddPlaylistTracks({ bridge, playlist }: { bridge: Bridge; playlist: Playlist }) {
  const [query, setQuery] = useState('')
  const [offset, setOffset] = useState(0)
  const [added, setAdded] = useState<string[]>([])
  const [busy, setBusy] = useState<string>()
  const [failure, setFailure] = useState('')
  const load = useCallback(() => bridge.request('library', { kind: 'tracks', query, offset, limit: pageSize, playlistCandidates: true }),
    [bridge, query, offset])
  const { data, error } = useResource(load)
  return <div className="tool-form">
    <label>Search library<input type="search" autoFocus value={query} onChange={event => { setQuery(event.target.value); setOffset(0) }} /></label>
    {data?.items.filter(track => 'albumId' in track).map(track => <div className="playlist-picker-row" key={track.id}>
      <span><strong>{track.title}</strong><small>{track.artist}</small></span>
      <button className="load-more" disabled={busy !== undefined || added.includes(track.id)} onClick={() => {
        setBusy(track.id)
        setFailure('')
        void bridge.request('editPlaylist', { playlistId: playlist.id, trackId: track.id, action: 'add' })
          .then(() => setAdded(ids => [...ids, track.id]), (reason: Error) => setFailure(reason.message))
          .finally(() => setBusy(undefined))
      }}>{added.includes(track.id) ? 'Added' : 'Add'}</button>
    </div>)}
    {data?.total === 0 && <p>No matching tracks.</p>}
    {(error || failure) && <p role="alert">{failure || error}</p>}
    <div className="tool-actions">
      {offset > 0 && <button className="load-more" onClick={() => setOffset(offset - pageSize)}>Previous</button>}
      {data && offset + pageSize < data.total && <button className="load-more" onClick={() => setOffset(offset + pageSize)}>Next</button>}
    </div>
  </div>
}
