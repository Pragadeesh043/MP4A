import type { BookletAsset, BookletPage, Dsp, DspAction, DspView, LibrarySettings, ListeningProfilesView, LiveSignal,
  ImportResults, MetadataEdits, OutputConfiguration, OutputProfile, PlaybackHealthEvent, SignalReport, SmartFilter, TrackDetails } from './desktop'
export type { OutputConfiguration, OutputProfile } from './desktop'

export type Track = {
  id: string
  title: string
  artist: string
  albumId: string
  album: string
  artwork?: string
  artworkPreview?: string | null
  duration: number
  number: number
  codec?: string
  rate?: number
  sourceRate?: number
  bits?: number
  channels?: number
  bitRate?: number
}

export type Album = {
  id: string
  title: string
  artist: string
  year: number
  genre: string
  edition?: string
  artwork?: string
  artworkPreview?: string | null
  firstTrackId: string
}

export type Playlist = { id: string; title: string; description: string }
export type Lyric = { at: number; text: string }
export type DesktopAction = 'addFiles' | 'watchFolder' | 'reindex' | 'fullscreen' | 'shuffle' | 'repeatOne' | 'setupFFmpeg'
export type Playback = {
  track: Track | null
  playing: boolean
  pausing?: boolean
  position: number
  volume: number
  queue: Track[]
  queueIndex: number
  liveSignal?: boolean
  desktop?: { status: string; volumeEnabled: boolean; catalogRevision: number; queueRevision: number; output: string; shuffled: boolean; repeatOne?: boolean; fullscreen?: boolean; customCaption?: boolean; canGoNext?: boolean | null
    signalPath?: { mode: string; dsp: boolean; pcmRate?: number | null } | null; mediaToolsAvailable?: boolean; canResumeSource?: boolean }
}

export type LibraryQuery = {
  kind: 'albums' | 'tracks' | 'playlists'
  query?: string
  albumTitleOnly?: boolean
  albumId?: string
  playlistId?: string
  playlistCandidates?: boolean
  discoverAlbums?: boolean
  folder?: string
  offset: number
  limit: number
}

export type Page = { items: (Album | Track | Playlist)[]; total: number }
export type Commands = {
  createPlaylist: { args: { title: string; trackId?: string }; result: Playlist }
  editPlaylist: { args: { playlistId: string; trackId: string; action: 'add' | 'remove' }; result: boolean }
  deletePlaylist: { args: { id: string }; result: null }
  shufflePreview: { args: Record<string, never>; result: Track[] }
  jumpShuffle: { args: { id: string; anchorId: string; revision: number; catalogRevision: number }; result: null }
  resetLibrary: { args: Record<string, never>; result: null }
  taskbarWidget: { args: Record<string, never>; result: boolean }
  toggleTaskbarWidget: { args: Record<string, never>; result: boolean }
  importPlaylist: { args: Record<string, never>; result: { playlist: Playlist; skipped: number; remote?: number } | null }
  exportPlaylist: { args: { id: string }; result: null }
  appInfo: { args: Record<string, never>; result: { version: string | null; cavernAvailable?: boolean } }
  openRepository: { args: { page: 'repository' | 'releases' | 'issues' | 'cavern' | 'cavernLicense' | 'opra' | 'opraLicense' | 'opraNotices' }; result: null }
  state: { args: Record<string, never>; result: Playback }
  library: { args: LibraryQuery; result: Page }
  featuredAlbums: { args: Record<string, never>; result: Album[] }
  lyrics: { args: { id: string }; result: Lyric[] }
  play: { args: { id?: string; albumId?: string; playlistId?: string; query?: string; folder?: string }; result: null }
  pause: { args: Record<string, never>; result: null }
  seek: { args: { id: string; position: number }; result: null }
  volume: { args: { value: number }; result: null }
  next: { args: Record<string, never>; result: null }
  previous: { args: Record<string, never>; result: null }
  enqueue: { args: { id: string }; result: null }
  remove: { args: { index: number; id: string }; result: null }
  jump: { args: { index: number; id: string }; result: null }
  theme: { args: { dark: boolean }; result: null }
  desktop: { args: { action: DesktopAction }; result: null }
  outputSettings: { args: Record<string, never>; result: OutputConfiguration }
  probeOutput: { args: { id: string }; result: { formats: { rate: number; bits: number; channels: number }[]; note: string } }
  selectOutput: { args: { id: string }; result: null }
  saveOutput: { args: { id: string; profile: OutputProfile }; result: null }
  librarySettings: { args: Record<string, never>; result: LibrarySettings }
  saveLibrary: { args: { filter: SmartFilter; sort: number; descending: boolean; name: string }; result: null }
  importResults: { args: Record<string, never>; result: ImportResults }
  retryImport: { args: { id: string }; result: null }
  resumeSource: { args: Record<string, never>; result: null }
  metadataPeers: { args: { id: string }; result: { id: string; title: string; album: string }[] }
  saveLibraryMetadata: { args: { id: string; edits: MetadataEdits | null; peers?: string[]; shared?: MetadataEdits }; result: null }
  setLibraryArtwork: { args: { id: string; clear: boolean }; result: boolean }
  playbackHealth: { args: Record<string, never>; result: PlaybackHealthEvent[] }
  trackDetails: { args: { id: string }; result: TrackDetails }
  rateTrack: { args: { id: string; rating: number }; result: null }
  analyzeTrack: { args: { id: string; edition: boolean }; result: null }
  sourceQuality: { args: { id: string; request: string }; result: { summary: string; bandwidth: string; precision: string } | null }
  cancelSourceQuality: { args: { request: string }; result: null }
  booklet: { args: { id: string }; result: BookletAsset[] }
  bookletPage: { args: { id: string; index: number; page: number }; result: BookletPage }
  dsp: { args: Record<string, never>; result: DspView }
  editDsp: { args: { action: DspAction; name?: string; settings?: Dsp; confirmed?: boolean }; result: DspView }
  listeningProfiles: { args: Record<string, never>; result: ListeningProfilesView }
  saveListeningProfile: { args: { name: string; headphone: string; eqSource: string; target: string; dsp: Dsp }; result: ListeningProfilesView }
  deleteListeningProfile: { args: { name: string; confirmed: boolean }; result: ListeningProfilesView }
  applyListeningProfile: { args: { name: string; confirmed: boolean }; result: ListeningProfilesView }
  undoListeningProfile: { args: Record<string, never>; result: ListeningProfilesView }
  listenSignal: { args: { enabled: boolean }; result: LiveSignal | null }
  inspectChannel: { args: { channel: number }; result: null }
  signalReport: { args: Record<string, never>; result: SignalReport | null }
  hardwareMute: { args: { muted: boolean }; result: null }
}

export type Command = keyof Commands
export type Request = { [K in Command]: { v: 1; id: number; method: K; args: Commands[K]['args'] } }[Command]
export type PlayerEvent =
  | { v: 1; event: 'state'; data: Playback }
  | { v: 1; event: 'progress'; data: { id: string; position: number } }
  | { v: 1; event: 'signal'; data: LiveSignal }

export interface Bridge {
  request<K extends Command>(method: K, args: Commands[K]['args']): Promise<Commands[K]['result']>
  subscribe(listener: (event: PlayerEvent) => void): () => void
}

type Response = { v: 1; id: number; ok: boolean; result?: unknown; error?: string }
type WebView = {
  postMessage(request: Request): void
  addEventListener(type: 'message', listener: (message: MessageEvent<Response | PlayerEvent>) => void): void
}

class DesktopBridge implements Bridge {
  private nextId = 0
  private listeners = new Set<(event: PlayerEvent) => void>()
  private pending = new Map<number, { resolve: (value: unknown) => void; reject: (error: Error) => void }>()

  constructor(private webview: WebView) {
    webview.addEventListener('message', ({ data }) => {
      if (data?.v !== 1) return
      if ('event' in data) {
        this.listeners.forEach(listener => listener(data))
        return
      }
      const pending = this.pending.get(data.id)
      if (data.ok) pending?.resolve(data.result)
      else pending?.reject(new Error(data.error ?? 'The player could not complete this action.'))
    })
  }

  request<K extends Command>(method: K, args: Commands[K]['args']): Promise<Commands[K]['result']> {
    if (this.pending.size >= (method === 'state' ? 65 : 64))
      return Promise.reject(new Error('The player is busy. Wait for an operation to finish and try again.'))
    const id = ++this.nextId
    const timeout = method === 'analyzeTrack' || method === 'sourceQuality' || method === 'importPlaylist' || method === 'exportPlaylist' ? 1_800_000
      : ['library', 'featuredAlbums', 'play', 'seek', 'next', 'previous', 'jump', 'selectOutput', 'saveOutput', 'editDsp', 'booklet'].includes(method) ? 120_000 : 8000
    return new Promise<unknown>((resolve, reject) => {
      const timer = window.setTimeout(() => {
        this.pending.delete(id)
        reject(new Error('The desktop player did not confirm this request. Check the current state before trying again.'))
      }, timeout)
      const cleanup = () => {
        window.clearTimeout(timer)
        this.pending.delete(id)
      }
      this.pending.set(id, {
        resolve: value => { cleanup(); resolve(value) },
        reject: error => { cleanup(); reject(error) },
      })
      try {
        this.webview.postMessage({ v: 1, id, method, args } as Request)
      } catch (error) {
        cleanup()
        reject(error)
      }
    }) as Promise<Commands[K]['result']>
  }

  subscribe(listener: (event: PlayerEvent) => void) {
    this.listeners.add(listener)
    return () => { this.listeners.delete(listener) }
  }
}

export async function createBridge(): Promise<Bridge> {
  const webview = (window as Window & { chrome?: { webview?: WebView } }).chrome?.webview
  if (webview) return new DesktopBridge(webview)
  const { DemoBridge } = await import('./demo')
  return new DemoBridge()
}
