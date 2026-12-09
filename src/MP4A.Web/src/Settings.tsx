import { useCallback, useEffect, useState } from 'react'
import type { DesktopAction } from './bridge'
import { Player, useResource } from './player'
import type { Notify } from './NowPlaying'

const repository = 'https://github.com/Pragadeesh043/MP4A'
const cavernRepository = 'https://github.com/VoidXH/Cavern'
const links = [['Repository', 'repository', ''], ['Releases', 'releases', '/releases'], ['Issues', 'issues', '/issues']] as const
const libraryActions = [['Add files', 'addFiles'], ['Add folder', 'watchFolder']] as const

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
  </section>
}
