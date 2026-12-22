import { ArrowRight } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import type { Track } from './bridge'
import type { LiveSignal } from './desktop'
import { HelpTip } from './HelpTip'
import { Plot } from './Plot'
import { Player, usePlayer, useSignal } from './player'

export type AudioTool = 'DSP' | 'Output settings' | 'Signal inspector'
export type OpenAudioTool = (tool: AudioTool) => void

export const toDb = (value: number) => 20 * Math.log10(Math.max(1e-9, value))
const peakLabel = (value: number) => value > 0 ? toDb(value).toFixed(1) : '−∞'

export function trackFormat(track?: Track | null) {
  const codec = track?.codec
  if (!codec) return ''
  return codec.startsWith('pcm_') ? 'PCM' : codec.startsWith('dsd_') ? 'DSD' : codec.toUpperCase()
}

export function trackRate(track?: Track | null) {
  const rate = track?.sourceRate ?? track?.rate
  if (!rate) return ''
  return trackFormat(track) === 'DSD' && rate >= 1000000 ? `${rate / 1000000} MHz` : `${rate / 1000} kHz`
}

export function SignalChain({ player, openTool }: { player: Player; openTool: OpenAudioTool }) {
  const { track, desktop } = usePlayer(player)
  if (!desktop) return null
  const path = desktop.signalPath
  const outputRate = path?.pcmRate && path.pcmRate !== (track?.sourceRate ?? track?.rate)
    ? ` · ${path.pcmRate / 1000} kHz` : ''
  return <div className="signal-chain" role="group" aria-label="Signal chain">
    <span title="Source format">{[trackFormat(track), trackRate(track)].filter(Boolean).join(' ') || 'Source'}</span>
    <ArrowRight size={12} aria-hidden="true" />
    <button onClick={() => openTool('DSP')} aria-label="Open DSP settings">{path ? `DSP ${path.dsp ? 'ON' : 'OFF'}` : 'DSP'}</button>
    <ArrowRight size={12} aria-hidden="true" />
    <button onClick={() => openTool('Output settings')} title={desktop.output} aria-label="Open output settings">{path?.mode ?? 'Output'}{outputRate}</button>
  </div>
}

export function SignalPlots({ sample, spectrumOnly = false, phase = false, help = false }: {
  sample?: LiveSignal; spectrumOnly?: boolean; phase?: boolean; help?: boolean
}) {
  return <div className="signal-plots">
    {!spectrumOnly && <Plot label="Waveform" help={help ? 'The audio signal over a short moment. Taller peaks mean a stronger signal.' : undefined}
      points={[{ values: sample?.waveform.map(value => .5 - value * .46) ?? [] }]} />}
    <Plot label="Spectrum" bars help={help ? 'Shows where the sound energy sits, from bass on the left to treble on the right.' : undefined}
      points={[{ values: sample?.spectrum.map(value => -value / 90) ?? [] }]} />
    {phase && <Plot label="Phase scope" points={[{ values: sample?.phase?.map(point => .5 - point.mid * .46) ?? [],
      horizontal: sample?.phase?.map(point => .5 + point.side * .46) }]} help={help ? 'Compares the left and right channels. A narrow upright trace is more mono; a wide trace means more stereo difference.' : undefined} />}
  </div>
}

export function LiveSpectrogram({ sample, large = false }: { sample?: LiveSignal; large?: boolean }) {
  const canvas = useRef<HTMLCanvasElement>(null)
  useEffect(() => {
    const element = canvas.current
    const context = element?.getContext('2d')
    if (!element || !context) return
    if (!sample?.spectrum.length) {
      context.clearRect(0, 0, element.width, element.height)
      return
    }
    const width = 512, height = large ? 240 : 112
    if (element.width !== width || element.height !== height) {
      element.width = width
      element.height = height
    }
    context.drawImage(element, 1, 0, width - 1, height, 0, 0, width - 1, height)
    context.clearRect(width - 1, 0, 1, height)
    sample.spectrum.forEach((level, index) => {
      context.fillStyle = spectrogramColor(level)
      const y = height - Math.ceil((index + 1) * height / sample.spectrum.length)
      context.fillRect(width - 1, y, 1, Math.ceil(height / sample.spectrum.length) + 1)
    })
  }, [sample, large])

  return <figure className={large ? 'live-spectrogram live-spectrogram-large' : 'live-spectrogram'}><figcaption>Spectrogram
    {!large && <HelpTip label="Spectrogram">Sound energy over time: bass is at the bottom, treble at the top, and the newest sound is on the right. Warmer colors mean stronger energy.</HelpTip>}
  </figcaption>
    <canvas ref={canvas} role="img" aria-label="Live spectrogram, low frequencies at the bottom and recent time at the right" />
  </figure>
}

// FFT levels arrive in dBFS. Keep the noise floor dark and reserve hot colors for strong bins.
const spectrogramStops = [
  [0, 3, 10], [15, 22, 75], [23, 91, 174], [22, 163, 176],
  [58, 186, 83], [229, 207, 55], [245, 95, 44],
]

export function spectrogramColor(db: number) {
  const normalized = Number.isFinite(db) ? Math.max(0, Math.min(1, (db + 80) / 75)) : 0
  const position = normalized * (spectrogramStops.length - 1)
  const lower = Math.min(spectrogramStops.length - 2, Math.floor(position))
  const fraction = position - lower
  const channels = spectrogramStops[lower].map((value, channel) =>
    Math.round(value + (spectrogramStops[lower + 1][channel] - value) * fraction))
  return `rgb(${channels.join(', ')})`
}

function PeakMeter({ label, peak }: { label: string; peak?: number }) {
  const level = peak == null ? -60 : Math.max(-60, Math.min(0, toDb(peak)))
  const [held, setHeld] = useState(-60)
  const latest = useRef(-60)
  const ceiling = useRef(-60)
  const timer = useRef<number>(undefined)

  useEffect(() => {
    latest.current = level
    if (level < ceiling.current && timer.current !== undefined) return
    window.clearTimeout(timer.current)
    ceiling.current = level
    setHeld(level)
    timer.current = window.setTimeout(() => {
      timer.current = undefined
      ceiling.current = latest.current
      setHeld(latest.current)
    }, 650)
  }, [level])

  useEffect(() => () => window.clearTimeout(timer.current), [])

  return <span className="peak-meter">
    <meter min={-60} max={0} value={level} aria-label={label + ' output peak in dBFS'} />
    <span className="peak-hold" style={{ left: (held + 60) / .6 + '%', opacity: held > -60 ? 1 : 0 }} aria-hidden="true" />
  </span>
}

export function Telemetry({ player, compact = false }: { player: Player; compact?: boolean }) {
  const { desktop, playing, track, liveSignal } = usePlayer(player)
  const enabled = Boolean(desktop || liveSignal)
  const { sample, error } = useSignal(player, enabled)
  const output = sample?.output
  const channels = sample?.outputChannels
  const meters = output?.length ? output.slice(0, compact ? 2 : undefined).map((value, index) => ({
    label: channels?.[index] ?? String(index + 1), peak: value.peak,
  })) : [{ label: 'L' }, { label: 'R' }]
  return <div className={compact ? 'telemetry telemetry-compact' : 'telemetry'}>
    <SignalPlots sample={sample} phase={!compact} help={!compact} />
    {!compact && <LiveSpectrogram key={track?.id} sample={sample} />}
    <div className="telemetry-meters" aria-label="Output peak levels">
      {meters.map(({ label, peak }: { label: string; peak?: number }) => <div className="telemetry-meter" key={label}>
        <span>{label}{!compact && label === meters[0].label && <HelpTip label="Output meters">Each bar shows the current output level of one channel. A value near 0 dBFS is close to the digital ceiling.</HelpTip>}</span>
        <PeakMeter key={sample ? track?.id : undefined} label={label} peak={peak} />
        <small>{peak == null ? '—' : peakLabel(peak)} <span>dBFS</span></small>
      </div>)}
    </div>
    <dl className="telemetry-readouts">
      <div><dt>LUFS-M{!compact && <HelpTip label="Momentary loudness">How loud the last short moment sounds. It follows perceived loudness more closely than a peak meter.</HelpTip>}</dt><dd>{sample?.lufs?.toFixed(1) ?? '—'}</dd></div>
      <div><dt>True Peak{!compact && <HelpTip label="True Peak">An estimate of the highest level between digital samples. Values above 0 dBTP may clip during playback or conversion.</HelpTip>}</dt><dd>{sample?.truePeak == null ? '—' : peakLabel(sample.truePeak) + ' dBTP'}</dd></div>
      {!compact && <div><dt>Correlation<HelpTip label="Stereo correlation">Near +1 means similar left and right sound; near 0 means different channels; below 0 can indicate phase cancellation when summed to mono.</HelpTip></dt><dd>{sample?.correlation?.toFixed(2) ?? '—'}</dd></div>}
    </dl>
    {!sample && <p className="signal-status" role="status">{error ?? (!enabled ? 'Live signal is unavailable' :
      playing ? 'Waiting for signal…' : track && desktop?.signalPath !== null ? 'Playback paused' : 'Play a track to see live signal')}</p>}
  </div>
}

export function LyricsSpectrum({ player }: { player: Player }) {
  const { desktop, liveSignal } = usePlayer(player)
  const { sample } = useSignal(player, Boolean(desktop || liveSignal))
  return <div className="lyrics-spectrum"><SignalPlots sample={sample} spectrumOnly /></div>
}
