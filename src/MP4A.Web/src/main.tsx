import { createRoot } from 'react-dom/client'
import { App } from './App'
import { createBridge } from './bridge'
import { Player } from './player'
import '@fontsource-variable/inter/wght.css'
import './style.css'

const root = createRoot(document.getElementById('root')!)
void createBridge().then(async bridge => {
  const player = new Player(bridge)
  await player.ready
  root.render(<App player={player} />)
}).catch(() => {
  const webview = (window as Window & { chrome?: { webview?: { postMessage: (message: unknown) => void } } }).chrome?.webview
  if (webview) {
    webview.postMessage({ v: 1, event: 'startupFailed' })
    return
  }
  root.render(<main className="startup-error">
    <p role="alert">Glassroom could not start.</p>
    <button className="primary-action" onClick={() => window.location.reload()}>Retry</button>
  </main>)
})
