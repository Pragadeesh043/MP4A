import { useCallback, useEffect, useState } from 'react'
import type { DesktopAction } from './bridge'
import type { ImportResults } from './desktop'
import { Player, useResource } from './player'
import type { Notify } from './NowPlaying'

const repository = 'https://github.com/Pragadeesh043/MP4A'
const cavernRepository = 'https://github.com/VoidXH/Cavern'
const links = [['Repository', 'repository', ''], ['Releases', 'releases', '/releases'], ['Issues', 'issues', '/issues']] as const
const libraryActions = [['Add files', 'addFiles'], ['Add folder', 'watchFolder']] as const
const audioGuide = [
  ['Shared output', 'Windows mixes MP4A with other apps. Use this for everyday playback and virtual audio cables.'],
  ['Exclusive direct PCM', 'MP4A sends decoded samples straight to the selected Windows device at the track rate. DSP and app volume are bypassed.'],
  ['Exclusive DSP', 'MP4A can adjust EQ, volume, or sample rate before sending audio exclusively to the device.'],
  ['ASIO PCM', 'An alternate driver route for stereo PCM. Availability and supported rates depend on your installed ASIO driver.'],
  ['DSD and DoP', 'DSD needs a compatible DAC. DoP carries DSD inside a PCM-shaped stream; playing ordinary PCM does not verify DoP.'],
  ['Binaural and Cavern', 'Binaural turns supported surround sound into headphone stereo. Cavern can render supported local Dolby Digital Plus Atmos objects live.'],
  ['Equalizer and stereo width', 'EQ changes tonal balance. Width above 100% increases stereo separation and now reserves headroom to avoid width-only clipping.'],
  ['Crossfeed and FIR', 'Crossfeed blends some sound between ears. An FIR file can apply a filter you obtained elsewhere; MP4A does not measure a room.'],
  ['Resampling and dither', 'Resampling changes the output rate when needed. Dither can reduce low-level artifacts when processed audio is converted to integer PCM.'],
  ['Limiter and headroom', 'Headroom leaves room for processing boosts. The optional limiter catches peaks that might otherwise exceed the output ceiling.'],
  ['Live Signal', 'Waveform, spectrum, spectrogram, meters, loudness, true peak, and correlation show the signal MP4A is processing; they do not measure your DAC or ears.'],
] as const

export function Settings({ player, notify, open, desktopAction }: {
  player: Player; notify: Notify; open: (tool: 'Output settings' | 'DSP' | 'Keyboard shortcuts') => void
  desktopAction: (action: DesktopAction) => void
}) {
  const load = useCallback(() => player.bridge.request('appInfo', {}), [player])
  const { data, error } = useResource(load)
  const [widget, setWidget] = useState(false)
  const [widgetMessage, setWidgetMessage] = useState('')
  const [widgetBusy, setWidgetBusy] = useState(false)
  useEffect(() => {
    let active = true
    const refresh = () => void player.bridge.request('taskbarWidget', {}).then(shown => {
      if (active) setWidget(shown)
    }).catch(() => {})
    refresh()
    const timer = window.setInterval(refresh, 1500)
    return () => { active = false; window.clearInterval(timer) }
  }, [player])
  async function toggleWidget() {
    setWidgetBusy(true)
    setWidgetMessage('')
    try {
      setWidget(await player.bridge.request('toggleTaskbarWidget', {}))
    } catch (reason) {
      setWidgetMessage(reason instanceof Error ? reason.message : 'The taskbar widget is unavailable.')
    } finally {
      setWidgetBusy(false)
    }
  }
  return <section className="settings-page" aria-labelledby="settings-title">
    <h1 id="settings-title">Settings</h1>
    <section className="tool-card">
      <h2>About MP4A</h2>
      <dl className="tool-details">
        <dt>Build version</dt><dd>{data?.version ?? (error ? 'Unavailable' : 'Reading build version…')}</dd>
        <dt>GitHub repository</dt><dd>{repository}</dd>
      </dl>
      <div className="tool-actions">{links.map(([label, page, suffix]) =>
        <a className="load-more" key={page} href={repository + suffix} onClick={event => {
          event.preventDefault()
          notify(player.send('openRepository', { page }))
        }}>{label}</a>)}</div>
      {data?.cavernAvailable && <div className="settings-credit">
        <h3>A huge thank you to Bence Sgánetz and the Cavern project</h3>
        <p>MP4A uses Cavern to decode Dolby Digital Plus Atmos (E-AC-3 JOC) objects and render them live to binaural stereo for headphones.</p>
        <a className="load-more" href={cavernRepository} onClick={event => {
          event.preventDefault()
          notify(player.send('openRepository', { page: 'cavern' }))
        }}>Cavern on GitHub</a>
        <h3>Licenses</h3>
        <p>Permission was explicitly granted to use Cavern in the bounds of this application.</p>
        <a className="load-more" href={cavernRepository + '/blob/master/LICENSE.md'} onClick={event => {
          event.preventDefault()
          notify(player.send('openRepository', { page: 'cavernLicense' }))
        }}>Cavern license</a>
      </div>}
    </section>
    <section className="tool-card">
      <h2>Library</h2>
      <div className="tool-actions">{libraryActions.map(([label, action]) =>
        <button type="button" className="load-more" key={action} onClick={() => desktopAction(action)}>{label}</button>)}
        <button type="button" className="load-more" onClick={() => notify(player.send('resetLibrary', {}))}>Reset library…</button>
      </div>
      <LibraryImports player={player} />
    </section>
    <section className="tool-card">
      <h2>Player preferences</h2>
      <div className="tool-actions">{(['Output settings', 'DSP', 'Keyboard shortcuts'] as const).map(tool =>
        <button type="button" className="load-more" key={tool} onClick={() => open(tool)}>{tool}</button>)}
        <button type="button" className="load-more" disabled={widgetBusy} onClick={() => void toggleWidget()}>
          {widget ? 'Hide taskbar widget' : 'Show taskbar widget'}
        </button>
      </div>
      {widgetMessage && <p role="status">{widgetMessage}</p>}
    </section>
    <section className="tool-card" aria-labelledby="audio-guide-title">
      <h2 id="audio-guide-title">Audio features explained</h2>
      <div className="audio-guide">{audioGuide.map(([title, description]) =>
        <div key={title}><h3>{title}</h3><p>{description}</p></div>)}</div>
    </section>
  </section>
}

function LibraryImports({ player }: { player: Player }) {
  const [data, setData] = useState<ImportResults>()
  const [error, setError] = useState('')
  const [retrying, setRetrying] = useState(false)
  const [limits, setLimits] = useState<Record<string, number>>({})
  useEffect(() => {
    let active = true
    let timer = 0
    async function refresh() {
      try {
        const result = await player.bridge.request('importResults', {})
        if (active) setData(result)
      } catch (failure) {
        if (active) setError((failure as Error).message)
      }
      if (active) timer = window.setTimeout(refresh, 1500)
    }
    void refresh()
    return () => { active = false; window.clearTimeout(timer) }
  }, [player])

  async function retry(id: string) {
    setRetrying(true)
    setError('')
    try {
      await player.bridge.request('retryImport', { id })
      setData(await player.bridge.request('importResults', {}))
    } catch (failure) {
      setError((failure as Error).message)
    } finally {
      setRetrying(false)
    }
  }

  return <>
    {Boolean(data?.sources.length) && <h3>Music sources and import results</h3>}
    {data?.sources.map(source => {
      const result = source.result
      const limit = limits[source.id] ?? 20
      const scanning = source.id ? data.scanningSourceId === source.id : data.importing
      return <details key={source.id}>
        <summary>{source.name} · {source.online ? 'Online' : 'Offline'}{scanning ? ' · Indexing…' : ''}</summary>
        {result && <>
          <p>{result.imported.toLocaleString()} tracks indexed · {result.skipped.toLocaleString()} files skipped · {result.failures.length.toLocaleString()} files failed</p>
          <p>{new Date(result.completedAt).toLocaleString()}</p>
          {result.failures.length > 0 && <>
            <ul>{result.failures.slice(0, limit).map((failure, index) =>
              <li key={index}><strong>{failure.file}</strong> · {failure.reason}</li>)}</ul>
            <div className="tool-actions">
              {result.failures.length > limit && <button className="load-more"
                onClick={() => setLimits(current => ({ ...current, [source.id]: limit + 20 }))}>Show more failures</button>}
              <button className="load-more" disabled={!source.online || retrying || data.importing || data.scanningSourceId !== null}
                onClick={() => void retry(source.id)}>Retry failed files</button>
            </div>
          </>}
        </>}
      </details>
    })}
    {error && <p role="alert">{error}</p>}
  </>
}
