import catalog from '../demo/catalog.json'
import type { Bridge, Command, Commands, LibraryQuery, Playback, PlayerEvent, Request, Track } from './bridge'
import type { Dsp, ListeningProfile, LiveSignal } from './desktop'

const tracks = catalog.albums.flatMap(album => album.tracks)
const byId = new Map(tracks.map(track => [track.id, track]))
const albums = catalog.albums.map(({ tracks, ...album }) => ({ ...album, firstTrackId: tracks[0].id }))
const playlists = catalog.playlists.map(({ id, title, description }) => ({ id, title, description }))
const catalogPreview = new URLSearchParams(window.location.search).has('catalog')

function catalogSignal(trackId: string, time: number): LiveSignal {
  const waveform = Array.from({ length: 512 }, (_, index) => {
    const phase = index / 512 * Math.PI * 24 + time * 3
    return (Math.sin(phase) * .21 + Math.sin(phase * 2.03) * .08 + Math.sin(phase * .37) * .06)
      * (.7 + .3 * Math.sin(time * 1.3 + index / 80))
  })
  const spectrum = Array.from({ length: 96 }, (_, index) => {
    const slope = -21 - index * .55
    const peaks = 10 * Math.sin(index * .28 + time * .7) + 5 * Math.sin(index * .79 - time * 1.1)
    return Math.max(-90, Math.min(-12, slope + peaks))
  })
  const peak = .31 + .08 * Math.sin(time * 1.8)
  return { trackId, waveform, waveChannel: 0, spectrum,
    source: [{ peak, rms: peak * .54, clips: 0 }, { peak: peak * .9, rms: peak * .49, clips: 0 }],
    output: [{ peak: peak * .8, rms: peak * .43, clips: 0 }, { peak: peak * .75, rms: peak * .41, clips: 0 }],
    sourceChannels: ['L', 'R'], outputChannels: ['L', 'R'], truePeak: peak * .83,
    lufs: -17.4 + Math.sin(time * .8) * 1.2, limiterReductionDb: 0,
    correlation: .44 + Math.sin(time * .5) * .1,
    phase: waveform.map((mid, index) => ({ mid, side: Math.sin(index * .39 + time) * .12 })) }
}

function library(args: LibraryQuery) {
  const query = args.query?.trim().toLowerCase() ?? ''
  const albumTitleOnly = args.kind === 'albums' && args.albumTitleOnly
  const items = args.kind === 'albums' ? albums : args.kind === 'playlists' ? playlists
    : args.playlistId ? (catalog.playlists.find(list => list.id === args.playlistId)?.trackIds ?? []).map(id => byId.get(id)!)
      : tracks.filter(track => !args.albumId || track.albumId === args.albumId)
  const filtered = items.filter(item => (
    albumTitleOnly ? [item.title]
      : 'artist' in item ? [item.title, item.artist, 'album' in item ? item.album : item.genre] : [item.title, item.description]
  ).some(value => value.toLowerCase().includes(query)))
  return { items: filtered.slice(args.offset, args.offset + args.limit), total: filtered.length }
}

class DemoAudio {
  private context?: AudioContext
  private master?: GainNode
  private analyser?: AnalyserNode
  private waveform = new Float32Array(512)
  private spectrum = new Float32Array(256)
  private voices: OscillatorNode[] = []
  private level = 0.7

  setVolume(level: number) {
    this.level = level
    if (this.context && this.master) this.master.gain.setTargetAtTime(level * 0.075, this.context.currentTime, 0.04)
  }

  async start(track: Track) {
    this.context ??= new AudioContext()
    await this.context.resume()
    this.stop()
    const context = this.context
    if (!this.master) {
      this.master = context.createGain()
      this.analyser = context.createAnalyser()
      this.analyser.fftSize = this.waveform.length
      this.master.connect(this.analyser).connect(context.destination)
    }
    this.setVolume(this.level)
    const root = 55 * 2 ** ((tracks.findIndex(item => item.id === track.id) % 12) / 12)
    this.voices = [1, 2, 2.998, 4.001].map((ratio, index) => {
      const voice = context.createOscillator()
      const envelope = context.createGain()
      const level = 0.22 / (1 + index)
      voice.type = index === 0 ? 'triangle' : 'sine'
      voice.frequency.value = root * ratio
      envelope.gain.setValueAtTime(0, context.currentTime)
      envelope.gain.setTargetAtTime(level, context.currentTime, 0.55 + index * 0.35)
      voice.connect(envelope).connect(this.master!)
      voice.onended = () => { voice.disconnect(); envelope.disconnect() }
      voice.start()
      return voice
    })
  }

  stop() {
    this.voices.forEach(voice => voice.stop())
    this.voices = []
  }

  signal(trackId: string): LiveSignal | null {
    if (!this.analyser) return null
    this.analyser.getFloatTimeDomainData(this.waveform)
    this.analyser.getFloatFrequencyData(this.spectrum)
    const waveform = Array.from(this.waveform)
    const peak = Math.max(...waveform.map(Math.abs))
    const rms = Math.sqrt(waveform.reduce((sum, value) => sum + value * value, 0) / waveform.length)
    const meter = { peak, rms, clips: 0 }
    const channels = ['L', 'R']
    return { trackId, waveform, waveChannel: 0, source: [meter, meter], output: [meter, meter],
      sourceChannels: channels, outputChannels: channels, truePeak: null, lufs: null, limiterReductionDb: null,
      correlation: rms > 0 ? 1 : null, phase: waveform.map(mid => ({ mid, side: 0 })),
      spectrum: Array.from({ length: 96 }, (_, index) => Math.max(-90, this.spectrum[Math.floor(255 ** (index / 95))])),
    }
  }
}

export class DemoBridge implements Bridge {
  private listeners = new Set<(event: PlayerEvent) => void>()
  private audio = new DemoAudio()
  private queue: Track[] = [...catalog.albums[0].tracks]
  private index = 0
  private position = 0
  private started = 0
  private playing = false
  private volume = 0.7
  private listening = false
  private demoDsp: Dsp = { enabled: true, preamp: -3, bass: 0, width: 100, crossfeed: 0,
    balance: 0, invert: false, dither: 0, normalization: 0, headroom: 3, limiter: true,
    parametric: [], graphic: Array(10).fill(0), graphicPreset: null }
  private demoPresets = new Map<string, { name: string; settings: Dsp }>()
  private demoProfiles: ListeningProfile[] = []
  private demoActive: string | null = null
  private demoPrevious: Dsp | null = null
  private featured = albums.map(album => ({ album, score: Math.random() }))
    .sort((a, b) => a.score - b.score).slice(0, 5).map(({ album }) => album)

  constructor() {
    window.setInterval(() => {
      if (!this.playing) return
      if (this.time() >= this.queue[this.index].duration) {
        if (this.index + 1 < this.queue.length) void this.change(this.index + 1).catch(() => this.pause())
        else this.pause()
        return
      }
      this.emit({ v: 1, event: 'progress', data: { id: this.queue[this.index].id, position: this.time() } })
      if (this.listening && !document.hidden) {
        const data = catalogPreview
          ? catalogSignal(this.queue[this.index].id, this.time())
          : this.audio.signal(this.queue[this.index].id)
        if (data) this.emit({ v: 1, event: 'signal', data })
      }
    }, catalogPreview ? 40 : 125)
  }

  private time() {
    return Math.min(this.queue[this.index].duration, this.position + (this.playing ? (performance.now() - this.started) / 1000 : 0))
  }

  private state(): Playback {
    return { track: this.queue[this.index], queue: [...this.queue], queueIndex: this.index, position: this.time(),
      playing: this.playing, volume: this.volume, liveSignal: true,
      desktop: catalogPreview
        ? { status: 'Synthetic catalog', volumeEnabled: true, catalogRevision: 0, queueRevision: 0,
          output: 'Demo headphones · 48 kHz', shuffled: false, canGoNext: true,
          signalPath: { mode: 'Shared binaural', dsp: true, pcmRate: 48000 } } : undefined }
  }

  private emit(event: PlayerEvent) {
    this.listeners.forEach(listener => listener(event))
  }

  private publish() {
    this.emit({ v: 1, event: 'state', data: this.state() })
  }

  private pause() {
    this.position = this.time()
    this.playing = false
    this.audio.stop()
    this.publish()
  }

  private async change(index: number, position = 0, queue = this.queue) {
    await this.audio.start(queue[index])
    this.queue = queue
    this.index = index
    this.position = position
    this.started = performance.now()
    this.playing = true
    this.publish()
  }

  subscribe(listener: (event: PlayerEvent) => void) {
    this.listeners.add(listener)
    return () => { this.listeners.delete(listener) }
  }

  private demoDspView(settings = this.demoDsp) {
    return { settings, impulse: null, presets: [...this.demoPresets.values()].map(item => item.name).sort(),
      curvePresets: [{ id: 'flat', label: 'Flat / Reference / Neutral',
        gains: Array(10).fill(0), trimDb: 0, isFlat: true, telephone: false }],
      left: Array(120).fill(settings.preamp), right: Array(120).fill(settings.preamp), bypassed: false }
  }

  private demoListeningProfiles() {
    return { profiles: this.demoProfiles, active: this.demoActive, canUndo: this.demoPrevious !== null,
      deviceId: 'demo-headphones', processed: true,
      devices: [{ id: 'demo-headphones', name: 'Demo headphones (synthetic)' }],
      current: { route: 0, volumeMode: 0, volume: 70, memory: false, memoryLimitMiB: 512,
        targetRate: 0, outputBits: 24, sharper: false, dopConfirmed: false, minimumPhase: false,
        asioDriver: null, pauseFadeMilliseconds: 400, dsp: this.demoDsp } }
  }

  async request<K extends Command>(method: K, args: Commands[K]['args']): Promise<Commands[K]['result']> {
    return await this.dispatch({ method, args } as Request) as Commands[K]['result']
  }

  private async dispatch({ method, args }: Request): Promise<unknown> {
    switch (method) {
      case 'appInfo': return { version: '1.0.11', cavernAvailable: true }
      case 'taskbarWidget': return false
      case 'outputSettings': return {
        devices: [{ id: 'demo-headphones', name: 'Demo headphones (synthetic)', rate: 48000, channels: 2, hardwareVolume: false }],
        selected: 'demo-headphones', followDefault: false, drivers: ['Demo ASIO driver'],
        rates: [0, 44100, 48000, 96000, 192000], minimumMemory: 64, maximumMemory: 4096,
        cavernAvailable: true, profile: { route: 0, volumeMode: 0, memory: true, memoryLimitMiB: 512,
          targetRate: 0, outputBits: 0, sharper: false, dopConfirmed: false, minimumPhase: false,
          asioDriver: null, pauseFadeMilliseconds: 30, cavernAtmos: false } }
      case 'probeOutput': return { formats: [{ rate: 44100, bits: 24, channels: 2 },
        { rate: 48000, bits: 24, channels: 2 }, { rate: 96000, bits: 24, channels: 2 }],
        note: 'Synthetic driver capabilities for catalog preview.' }
      case 'librarySettings': return { filter: { codec: '', minimumRate: 0, minimumBits: 0,
        minimumDr: 0, genre: '', year: '', rating: 0, plays: 0 }, sort: 0, descending: false,
        saved: {}, folders: ['Synthetic catalog'], sources: [{ id: 'demo', name: 'Synthetic catalog', online: true }] }
      case 'dsp': return this.demoDspView()
      case 'editDsp': {
        const name = args.name?.trim() ?? ''
        const key = name.toUpperCase()
        if (args.action === 'apply' && args.settings) this.demoDsp = args.settings
        if (args.action === 'save') {
          if (!name || name.length > 100) throw new Error('Enter a preset name of 1–100 characters.')
          this.demoPresets.set(key, { name, settings: this.demoDsp })
        }
        if (args.action === 'load') {
          const saved = this.demoPresets.get(key)
          if (!saved) throw new Error('That DSP preset is unavailable.')
          this.demoDsp = saved.settings
        }
        if (args.action === 'delete') {
          if (args.confirmed !== true) throw new Error('Confirm deletion of the saved DSP preset.')
          if (!this.demoPresets.delete(key)) throw new Error('That DSP preset is unavailable.')
        }
        return this.demoDspView(args.action === 'preview' && args.settings ? args.settings : this.demoDsp)
      }
      case 'listeningProfiles': return this.demoListeningProfiles()
      case 'saveListeningProfile': {
        const name = args.name.trim()
        const key = name.toUpperCase()
        this.demoProfiles = this.demoProfiles.filter(item => item.name.toUpperCase() !== key)
        if (this.demoActive?.toUpperCase() === key) this.demoActive = null
        this.demoProfiles.push({ name, headphone: args.headphone, eqSource: args.eqSource,
          target: args.target, deviceId: 'demo-headphones', output: { route: 0, volumeMode: 0, volume: 70,
            memory: false, memoryLimitMiB: 512, targetRate: 0, outputBits: 24, sharper: false,
            dopConfirmed: false, minimumPhase: false, asioDriver: null, pauseFadeMilliseconds: 400, dsp: args.dsp } })
        return this.demoListeningProfiles()
      }
      case 'deleteListeningProfile': {
        if (args.confirmed !== true) throw new Error('Confirm deletion of the saved listening profile.')
        const key = args.name.trim().toUpperCase()
        if (!this.demoProfiles.some(item => item.name.toUpperCase() === key))
          throw new Error('That listening profile is unavailable.')
        this.demoProfiles = this.demoProfiles.filter(item => item.name.toUpperCase() !== key)
        if (this.demoActive?.toUpperCase() === key) this.demoActive = null
        return this.demoListeningProfiles()
      }
      case 'applyListeningProfile': {
        const profile = this.demoProfiles.find(item => item.name === args.name)
        if (!profile) throw new Error('Profile unavailable.')
        this.demoPrevious = this.demoDsp; this.demoDsp = profile.output.dsp; this.demoActive = profile.name
        return this.demoListeningProfiles()
      }
      case 'undoListeningProfile':
        if (this.demoPrevious) this.demoDsp = this.demoPrevious
        this.demoPrevious = null; this.demoActive = null
        return this.demoListeningProfiles()
      case 'signalReport': return { report: { verdict: 'Processed PCM', exactAtOutput: false,
        explanation: 'Synthetic catalog signal path.', outputSummary: 'Shared binaural · 48 kHz',
        stages: [{ name: 'Source', summary: 'FLAC · 96 kHz', detail: 'Synthetic fixture' },
          { name: 'DSP', summary: 'Enabled', detail: 'Demo settings' },
          { name: 'Output', summary: 'Shared binaural · 48 kHz', detail: 'Synthetic endpoint' }] },
        notice: 'Catalog preview only', asio: false, rate: 48000, hardware: null }
      case 'trackDetails': {
        const track = byId.get(args.id)
        if (!track) throw new Error('This track is unavailable.')
        return { ...track, path: 'Demo fixture', format: 'FLAC', fileSize: 0, codec: 'flac',
          sourceRate: 96000, bits: 24, bitRate: 0, channels: 2, layout: 'stereo',
          rating: 0, playCount: 0, tags: {}, analysis: null }
      }
      case 'sourceQuality':
        return { summary: 'Demo example: The file is labeled 24-bit, but the sampled audio could fit in 16 bits.', bandwidth: 'Demo result: Possible upsampling. Repeated roll-off near 24 kHz.',
          precision: 'Demo result: Sampled PCM fits 16-bit precision.' }
      case 'cancelSourceQuality': return null
      case 'importResults': return { scanningSourceId: null, importing: false, sources: [] }
      case 'playbackHealth':
      case 'metadataPeers': return []

      case 'state': return this.state()
      case 'library': return library(args)
      case 'featuredAlbums': return this.featured
      case 'lyrics': return args.id === 'violet-1' ? catalog.lyrics : []
      case 'listenSignal':
        this.listening = args.enabled
        return args.enabled && this.playing
          ? catalogPreview ? catalogSignal(this.queue[this.index].id, this.time()) : this.audio.signal(this.queue[this.index].id)
          : null
      case 'play': {
        if (!args.id) {
          if (!this.playing) await this.change(this.index, this.time() >= this.queue[this.index].duration ? 0 : this.time())
          break
        }
        const scope = args.playlistId
          ? (catalog.playlists.find(list => list.id === args.playlistId)?.trackIds ?? []).map(id => byId.get(id)!)
          : tracks.filter(track => track.albumId === (args.albumId ?? byId.get(args.id!)?.albumId))
        const index = scope.findIndex(track => track.id === args.id)
        if (index < 0) throw new Error('This track is unavailable.')
        await this.change(index, 0, scope)
        break
      }
      case 'pause': this.pause(); break
      case 'seek':
        if (this.queue[this.index].id !== args.id) throw new Error('The active track has changed.')
        this.position = Math.max(0, Math.min(this.queue[this.index].duration, args.position))
        this.started = performance.now()
        this.publish()
        break
      case 'volume':
        this.volume = Math.max(0, Math.min(1, args.value))
        this.audio.setVolume(this.volume)
        this.publish()
        break
      case 'next':
        if (this.index + 1 < this.queue.length) await this.change(this.index + 1)
        break
      case 'previous':
        if (this.time() > 3 || this.index === 0) {
          this.position = 0
          this.started = performance.now()
          this.publish()
        } else await this.change(this.index - 1)
        break
      case 'enqueue': {
        const track = byId.get(args.id)
        if (!track) throw new Error('This track is unavailable.')
        this.queue.push(track)
        this.publish()
        break
      }
      case 'remove':
      case 'jump':
        if (this.queue[args.index]?.id !== args.id) throw new Error('The queue has changed.')
        if (method === 'jump') await this.change(args.index)
        else if (args.index > this.index) {
          this.queue.splice(args.index, 1)
          this.publish()
        }
        break
      case 'theme': break
    }
    return null
  }
}
