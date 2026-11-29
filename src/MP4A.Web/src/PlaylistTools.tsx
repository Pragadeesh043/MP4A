import { useCallback, useState } from 'react'
import type { Bridge, Playlist } from './bridge'
import { useResource } from './player'

export function CreatePlaylist({ create }: { create: (title: string) => Promise<unknown> }) {
  const [title, setTitle] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  return <form className="tool-form" onSubmit={event => {
    event.preventDefault()
    setBusy(true)
    void create(title.trim()).catch((failure: Error) => setError(failure.message)).finally(() => setBusy(false))
  }}>
    <label>Playlist name<input autoFocus required maxLength={120} value={title} onChange={event => setTitle(event.target.value)} /></label>
    <button className="primary-action" disabled={busy || !title.trim()}>Create playlist</button>
    {error && <p role="alert">{error}</p>}
  </form>
}

const pageSize = 30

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
