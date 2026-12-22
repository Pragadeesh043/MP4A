import { useCallback, useEffect, useRef, useState } from 'react'
import { Artwork } from './Artwork'
import type { BookletPage, MetadataEdits, TrackDetails } from './desktop'
import { Player, timeLabel, useResource } from './player'

export function FileTools({ player, id }: { player: Player; id: string }) {
  const [revision, setRevision] = useState(0)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [booklet, setBooklet] = useState(false)
  const load = useCallback(() => player.bridge.request('trackDetails', { id }), [id, player, revision])
  const { data, error } = useResource(load)

  function update(operation: Promise<unknown>, result: string) {
    setMessage('')
    setBusy(true)
    void operation.then(() => { setRevision(value => value + 1); setMessage(result) }, failure => setMessage(failure.message))
      .finally(() => setBusy(false))
  }

  return <div className="tool-form">
    {data ? <TrackFields key={id} player={player} id={id} update={update} track={data} busy={busy} /> :
      <p role="status">{error ?? 'Reading track details…'}</p>}
    <div className="tool-actions">
      <button className="load-more" disabled={busy} onClick={() => update(player.bridge.request('analyzeTrack', { id, edition: false }), 'Track analysis complete.')}>Scan track</button>
      <button className="load-more" disabled={busy} onClick={() => update(player.bridge.request('analyzeTrack', { id, edition: true }), 'Edition loudness scan complete.')}>Scan edition</button>
      <button className="load-more" onClick={() => setBooklet(open => !open)} aria-expanded={booklet}>Artwork and booklet</button>
      <span role="status">{busy ? 'Working…' : message}</span>
    </div>
    {data && <SourceQuality key={id} player={player} id={id} busy={busy} />}
    {booklet && <Booklet player={player} id={id} />}
  </div>
}

function SourceQuality({ player, id, busy }: { player: Player; id: string; busy: boolean }) {
  const active = useRef<string | null>(null)
  const [running, setRunning] = useState(false)
  const [result, setResult] = useState<{ summary: string; bandwidth: string; precision: string } | null>(null)
  const [message, setMessage] = useState('')
  const bridge = player.bridge

  useEffect(() => () => {
    const request = active.current
    active.current = null
    if (request) void bridge.request('cancelSourceQuality', { request }).catch(() => {})
  }, [bridge])

  async function scan() {
    const request = crypto.randomUUID()
    active.current = request
    setResult(null)
    setRunning(true)
    setMessage('Sampling audio…')
    try {
      const quality = await bridge.request('sourceQuality', { id, request })
      if (active.current !== request) return
      setResult(quality)
      setMessage(quality ? '' : 'Source quality check canceled.')
    } catch (error) {
      if (active.current === request)
        setMessage(error instanceof Error ? error.message : 'Source quality check failed.')
    } finally {
      if (active.current === request) {
        active.current = null
        setRunning(false)
      }
    }
  }

  async function cancel() {
    const request = active.current
    if (!request) return
    try {
      await bridge.request('cancelSourceQuality', { request })
    } catch {
      if (active.current === request)
        setMessage('Could not confirm cancellation. The scan may still be running. Try Cancel again.')
    }
  }

  return <section className="tool-form">
    <h3>Source Quality</h3>
    <div className="tool-actions">
      <button className="load-more" disabled={busy || running} onClick={() => void scan()}>Check source quality</button>
      {running && <button className="load-more" onClick={() => void cancel()}>Cancel</button>}
    </div>
    <div role="status">
      {message && <p>{message}</p>}
      {result && <p>{result.summary}</p>}
    </div>
    {result && <p>Read this as a clue about the file. A sharp drop in high frequencies can come from mastering or an earlier conversion. Unused low bits can mean a lower bit depth was stored in a larger format.</p>}
    {result && <details>
      <summary>Technical details</summary>
      <p>{result.bandwidth}</p>
      <p>{result.precision}</p>
      <p>These observations describe sampled audio. They cannot verify the original master.</p>
    </details>}
  </section>
}

function TrackFields({ player, id, update, track, busy }: {
  player: Player; id: string; track: TrackDetails; busy: boolean
  update: (operation: Promise<unknown>, result: string) => void
}) {
  return <>
    <div className="tool-track"><Artwork src={track.artwork} preview={track.artworkPreview} loading="eager" /><div><h3>{track.title}</h3><p>{track.artist} · {track.album}</p></div></div>
    <dl className="tool-details">
      <dt>File</dt><dd>{track.path}</dd><dt>Container</dt><dd>{track.format} · {track.fileSize.toLocaleString()} bytes</dd>
      <dt>Audio</dt><dd>{[track.codec, track.sourceRate.toLocaleString() + ' Hz', track.bits ? track.bits + ' bit' : '',
        track.bitRate ? (track.bitRate / 1000).toFixed(1) + ' kbps' : '', track.channels + ' channels', track.layout].filter(Boolean).join(' · ')}</dd>
      <dt>Length</dt><dd>{timeLabel(track.duration)} · {track.playCount} plays</dd>
      {track.analysis && <>
        <dt>Analysis</dt><dd>{[
          [track.analysis.lufs, 'LUFS'], [track.analysis.truePeak, 'dBTP'], [track.analysis.dynamicRange, 'dB DR'],
          [track.analysis.replayGain, 'dB track ReplayGain'], [track.analysis.albumLufs, 'album LUFS'],
          [track.analysis.albumReplayGain, 'dB album ReplayGain'],
        ].filter(([value]) => value != null).map(([value, label]) => Number(value).toFixed(1) + ' ' + label).join(' · ')}
        <p>{track.analysis.spectrum}</p><p>{track.analysis.integrity}</p></dd>
      </>}
    </dl>
    <label>Rating<select disabled={busy} value={track.rating} onChange={event =>
      update(player.send('rateTrack', { id, rating: Number(event.target.value) }), 'Rating saved.')}>
      <option value={0}>Unrated</option>{[1, 2, 3, 4, 5].map(value => <option key={value}>{value}</option>)}
    </select></label>
    <MetadataEditor player={player} id={id} track={track} busy={busy} update={update} />
    {Object.keys(track.tags).length > 0 && <details><summary>Metadata tags</summary><dl className="tool-details">
      {Object.entries(track.tags).sort(([left], [right]) => left.localeCompare(right)).map(([tag, value]) =>
        <div className="contents" key={tag}><dt>{tag}</dt><dd>{value}</dd></div>)}
    </dl></details>}
  </>
}

function Booklet({ player, id }: { player: Player; id: string }) {
  const load = useCallback(() => player.bridge.request('booklet', { id }), [player, id])
  const { data, error } = useResource(load)
  const [index, setIndex] = useState(0)
  const [page, setPage] = useState(0)
  const [image, setImage] = useState<BookletPage>()
  const [imageError, setImageError] = useState('')
  useEffect(() => {
    if (!data?.length) return
    let active = true
    setImage(undefined)
    setImageError('')
    void player.bridge.request('bookletPage', { id, index, page }).then(result => {
      if (active) setImage(result)
    }, failure => { if (active) setImageError(failure.message) })
    return () => { active = false }
  }, [player, id, data, index, page])

  if (error || !data?.length) return <p role="status">{error ?? (data ? 'No embedded artwork or folder booklets found.' : 'Finding artwork…')}</p>
  return <section className="tool-form">
    <label>Artwork or booklet<select value={index} onChange={event => { setIndex(Number(event.target.value)); setPage(0) }}>
      {data.map((item, i) => <option value={i} key={i}>{item.name}</option>)}
    </select></label>
    {image && <><img className="booklet-image" src={image.url} crossOrigin="anonymous" alt={data[index].name}
      onError={() => setImageError('The selected artwork could not be displayed.')} />
      {image.pages > 1 && <div className="tool-actions">
        <button className="load-more" disabled={page <= 0} onClick={() => setPage(page - 1)}>Previous page</button>
        <span>{image.page + 1} / {image.pages}</span>
        <button className="load-more" disabled={page + 1 >= image.pages} onClick={() => setPage(page + 1)}>Next page</button>
      </div>}</>}
    {imageError && <p role="alert">{imageError}</p>}
  </section>
}

type EditableTag = 'title' | 'artist' | 'album' | 'albumArtist'
const editableTags: [EditableTag, string][] = [['title', 'Title'], ['artist', 'Artist'], ['album', 'Album'], ['albumArtist', 'Album artist']]

function MetadataEditor({ player, id, track, busy, update }: {
  player: Player; id: string; track: TrackDetails; busy: boolean
  update: (operation: Promise<unknown>, result: string) => void
}) {
  const [fields, setFields] = useState<MetadataEdits>({})
  const [peersOpen, setPeersOpen] = useState(false)
  const [selected, setSelected] = useState<string[]>([])
  const loadPeers = useCallback(() => peersOpen ? player.bridge.request('metadataPeers', { id }) : Promise.resolve([]),
    [id, peersOpen, player])
  const peers = useResource(loadPeers)
  function save() {
    const edits = { ...track.metadataEdits, ...fields }
    const shared = { album: fields.album, albumArtist: fields.albumArtist }
    update(player.send('saveLibraryMetadata', { id, edits, peers: selected, shared }), 'Library details saved.')
  }
  return <details className="tool-card">
    <summary>Edit library details</summary>
    <p>Changes are saved in MP4A’s library.</p>
    <div className="tool-form">
      {editableTags.map(([field, label]) => <label key={field}>{label}
        <input maxLength={300} disabled={busy} value={fields[field] ?? track[field] ?? ''}
          onChange={event => setFields(values => ({ ...values, [field]: event.target.value }))} />
      </label>)}
      <details onToggle={event => setPeersOpen(event.currentTarget.open)}>
        <summary>Apply album changes to other tracks in this folder</summary>
        {!peers.data?.length && <p>{peers.error ?? (peers.data ? 'No other tracks in this folder.' : 'Reading tracks…')}</p>}
        {peers.data?.map(peer => <label key={peer.id}><input type="checkbox" checked={selected.includes(peer.id)} disabled={busy}
          onChange={event => {
            const checked = event.target.checked
            setSelected(current => checked ? [...current, peer.id] : current.filter(value => value !== peer.id))
          }} /> {peer.title}{peer.album ? ' · ' + peer.album : ''}</label>)}
      </details>
      <div className="tool-actions">
        <button className="load-more" disabled={busy || !Object.keys(fields).length} onClick={save}>Save library details</button>
        {track.metadataEdits && <button className="load-more" disabled={busy} onClick={() =>
          update(player.send('saveLibraryMetadata', { id, edits: null }), 'Restored file tags.')}>Revert to file tags</button>}
        <button className="load-more" disabled={busy} onClick={() => update(
          player.bridge.request('setLibraryArtwork', { id, clear: false }).then(changed => {
            if (!changed) throw new Error('Artwork selection canceled.')
          }), 'Library artwork saved.')}>Choose artwork…</button>
        {track.hasLibraryArtwork && <button className="load-more" disabled={busy} onClick={() =>
          update(player.send('setLibraryArtwork', { id, clear: true }), 'Restored source artwork.')}>Revert artwork</button>}
      </div>
    </div>
  </details>
}
