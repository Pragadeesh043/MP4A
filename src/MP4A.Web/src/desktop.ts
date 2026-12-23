export type MetadataEdits = { title?: string | null; artist?: string | null; album?: string | null; albumArtist?: string | null }
export type ImportResult = {
  completedAt: string; imported: number; skipped: number; failures: { file: string; reason: string }[]
}
export type ImportResults = {
  scanningSourceId: string | null; importing: boolean
  sources: { id: string; name: string; online: boolean; result: ImportResult | null }[]
}
export type PlaybackHealthEvent = { time: string; event: string; detail: string; position: number }

export type OutputProfile = {
  route: number; volumeMode: number; memory: boolean; memoryLimitMiB: number; targetRate: number
  outputBits: number; sharper: boolean; dopConfirmed: boolean; minimumPhase: boolean; asioDriver: string | null
  pauseFadeMilliseconds: number; cavernAtmos?: boolean; strictPcm?: boolean; matrixHeadroom?: boolean
}
export type OutputConfiguration = {
  devices: { id: string; name: string; rate: number; channels: number; hardwareVolume: boolean }[]
  selected: string | null; followDefault: boolean; drivers: string[]; rates: number[]
  minimumMemory: number; maximumMemory: number; profile: OutputProfile; cavernAvailable?: boolean
}
export type SmartFilter = {
  codec: string; minimumRate: number; minimumBits: number; minimumDr: number
  genre: string; year: string; rating: number; plays: number
}
export type LibrarySettings = {
  filter: SmartFilter; sort: number; descending: boolean; saved: Record<string, SmartFilter>
  folders: string[]; sources: { id: string; name: string; online: boolean }[]
}
export type TrackDetails = {
  metadataEdits?: MetadataEdits | null; albumArtist?: string; hasLibraryArtwork?: boolean
  title: string; artist: string; album: string; path: string; format: string; fileSize: number
  codec: string; sourceRate: number; bits: number; bitRate: number; channels: number; layout: string
  duration: number; rating: number; playCount: number; artwork: string | null; artworkPreview?: string | null; tags: Record<string, string>
  analysis: {
    lufs: number | null; truePeak: number | null; dynamicRange: number | null; replayGain: number | null
    spectrum: string; integrity: string; albumLufs: number | null; albumReplayGain: number | null
  } | null
}
export type BookletAsset = { name: string; pdf: boolean }
export type BookletPage = { url: string; page: number; pages: number }
export type EqBand = { frequency: number; gain: number; q: number; shape: number; channel: number; active: boolean }
export type Dsp = {
  impulseBypassed?: boolean
  enabled: boolean; preamp: number; bass: number; width: number; crossfeed: number; balance: number
  invert: boolean; dither: number; normalization: number; headroom: number; limiter: boolean
  parametric: EqBand[]; graphic: number[]
  graphicPreset?: string | null
  subsonicFilter?: boolean
}
export type GraphicEqPreset = {
  id: string; label: string; gains: number[]; trimDb: number; isFlat: boolean; telephone: boolean
}
export type DspView = {
  settings: Dsp; impulse: string | null; impulseDetails?: string | null; presets: string[]; curvePresets: GraphicEqPreset[]
  autoEqPreview?: { settings: Dsp; details: string; left: number[]; right: number[] } | null
  pendingImpulse?: string | null; pendingImpulseDetails?: string | null
  left: number[]; right: number[]; bypassed: boolean
}
export type DspAction = 'preview' | 'apply' | 'reset' | 'load' | 'save' | 'delete' | 'autoeq' | 'applyAutoEq' | 'cancelAutoEq' | 'impulse' | 'applyImpulse' | 'discardImpulse' | 'clearImpulse' | 'toggleImpulse'
export type ListeningProfile = {
  name: string; deviceId: string; headphone: string | null; eqSource: string | null; target: string
  output: OutputProfile & { volume: number; dsp: Dsp }
}
export type ListeningProfilesView = {
  profiles: ListeningProfile[]; active: string | null; canUndo: boolean; deviceId: string | null
  current: OutputProfile & { volume: number; dsp: Dsp }; processed: boolean
  devices: { id: string; name: string }[]
}
export type Meter = { peak: number; rms: number; clips: number }
export type LiveSignal = {
  trackId?: string
  source: Meter[]; output: Meter[]; waveform: number[]; waveChannel: number; truePeak: number | null
  lufs: number | null; correlation: number | null; phase: { side: number; mid: number }[] | null
  limiterReductionDb: number | null; spectrum: number[]; sourceChannels: string[]; outputChannels: string[]
  processingLoad?: number
}
export type SignalReport = {
  report: { verdict: string; exactAtOutput: boolean; explanation: string; outputSummary: string
    stages: { name: string; summary: string; detail: string }[] }
  notice: string; asio: boolean; rate: number | null
  hardware: { decibels: number | null; scalar: number | null; muted: boolean | null
    minimumDb: number | null; maximumDb: number | null; stepDb: number | null } | null
}
