import { Plus, Trash2 } from 'lucide-react'
import { useCallback, useEffect, useState } from 'react'
import { Plot } from './Plot'
import { ListeningProfiles } from './ListeningProfiles'
import type { Dsp, DspAction, DspView, EqBand } from './desktop'
import { Player, useResource } from './player'

const shapes = ['Peak', 'Low shelf', 'High shelf', 'Low pass', 'High pass', 'Notch', 'Band pass', 'All pass']
const centers = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000]
const levels = [
  ['Preamp (dB)', 'preamp', -24, 6, .5], ['Bass shelf (dB)', 'bass', -12, 12, .5],
  ['Stereo width (%)', 'width', 0, 200, 1], ['Crossfeed (%)', 'crossfeed', 0, 100, 1],
  ['Balance', 'balance', -1, 1, .01], ['Headroom (dB)', 'headroom', 0, 12, .5],
] as const
const modes = [
  ['Normalization', 'normalization', ['Off', 'ReplayGain track', 'ReplayGain album', 'R128 track', 'R128 album']],
  ['Dither · exclusive DSP', 'dither', ['Off', 'TPDF', 'Noise-shaped']],
] as const

export function DspTools({ player }: { player: Player }) {
  const [section, setSection] = useState<'profiles' | 'equalizer'>('profiles')
  return <div className="dsp-workspace">
    <div className="dsp-tabs" role="tablist" aria-label="DSP workspace">
      <button type="button" role="tab" id="dsp-profiles-tab" aria-controls="dsp-profiles-panel"
        aria-selected={section === 'profiles'} tabIndex={section === 'profiles' ? 0 : -1}
        onKeyDown={event => { if (event.key === 'ArrowRight') {
          setSection('equalizer'); (event.currentTarget.nextElementSibling as HTMLButtonElement)?.focus(); event.preventDefault()
        } }}
        onClick={() => setSection('profiles')}>Listening profiles</button>
      <button type="button" role="tab" id="dsp-equalizer-tab" aria-controls="dsp-equalizer-panel"
        aria-selected={section === 'equalizer'} tabIndex={section === 'equalizer' ? 0 : -1}
        onKeyDown={event => { if (event.key === 'ArrowLeft') {
          setSection('profiles'); (event.currentTarget.previousElementSibling as HTMLButtonElement)?.focus(); event.preventDefault()
        } }}
        onClick={() => setSection('equalizer')}>Manual DSP</button>
    </div>
    <div role="tabpanel" id="dsp-profiles-panel" aria-labelledby="dsp-profiles-tab" hidden={section !== 'profiles'}>
      {section === 'profiles' && <ListeningProfiles player={player} />}
    </div>
    <div role="tabpanel" id="dsp-equalizer-panel" aria-labelledby="dsp-equalizer-tab" hidden={section !== 'equalizer'}>
      {section === 'equalizer' && <ManualDsp player={player} />}
    </div>
  </div>
}

function ManualDsp({ player }: { player: Player }) {
  const load = useCallback(() => player.bridge.request('dsp', {}), [player])
  const { data, error } = useResource(load)
  return data ? <DspForm initial={data} player={player} /> : <p role="status">{error ?? 'Reading DSP settings…'}</p>
}

function DspForm({ initial, player }: { initial: DspView; player: Player }) {
  const [view, setView] = useState(initial)
  const [draft, setDraft] = useState(initial.settings)
  const [name, setName] = useState('')
  const [preset, setPreset] = useState('')
  const [pendingDelete, setPendingDelete] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [preview, setPreview] = useState<{ draft: Dsp; response: DspView }>()
  const modified = JSON.stringify(draft) !== JSON.stringify(view.settings)
  const selectedCurve = view.curvePresets?.find(curve => curve.id === draft.graphicPreset ||
    (curve.isFlat && draft.graphic.every(gain => gain === 0)))
  const response = view.autoEqPreview
    ? { ...view, left: view.autoEqPreview.left, right: view.autoEqPreview.right }
    : modified && preview?.draft === draft ? preview.response : view

  useEffect(() => {
    if (!modified || busy) return
    let current = true
    const timer = window.setTimeout(() => {
      void player.bridge.request('editDsp', { action: 'preview', settings: draft }).then(result => {
        if (current) setPreview({ draft, response: result })
      }, () => {})
    }, 90)
    return () => { current = false; clearTimeout(timer) }
  }, [draft, modified, busy, player])

  function update<K extends keyof Dsp>(key: K, value: Dsp[K]) {
    setDraft(current => ({ ...current, [key]: value }))
    setMessage('')
  }

  function editBand(index: number, change: Partial<EqBand>) {
    update('parametric', draft.parametric.map((band, i) => i === index ? { ...band, ...change } : band))
  }

  async function removePreset() {
    if (!pendingDelete || busy) return
    setBusy(true); setMessage('')
    try {
      const result = await player.send('editDsp', { action: 'delete', name: pendingDelete, confirmed: true })
      setView(result)
      // Deletion only updates the saved list; do not apply or discard an unsaved draft.
      setPreset('')
      setPendingDelete(null)
      setMessage('DSP preset deleted. Current DSP settings unchanged.')
    } catch (error) { setMessage(error instanceof Error ? error.message : 'Could not delete preset.') }
    finally { setBusy(false) }
  }

  function run(action: DspAction) {
    setPendingDelete(null)
    setBusy(true)
    setMessage('')
    void (async () => {
      if (modified && (action === 'save' || action === 'clearImpulse')) {
        const applied = await player.send('editDsp', { action: 'apply', settings: draft })
        setView(applied)
      }
      const result = await player.send('editDsp', { action, confirmed: action === 'applyAutoEq', settings: action === 'apply' ? draft : undefined,
        name: action === 'load' ? preset : name })
      setView(result)
      if (action === 'toggleImpulse') {
        setDraft(current => ({ ...current, impulseBypassed: result.settings.impulseBypassed }))
      } else {
        setDraft(result.settings)
      }
      if (action === 'apply') setMessage(result.bypassed
        ? 'DSP settings applied. The current output route bypasses DSP.'
        : 'DSP settings applied.')
      if (action === 'save') setMessage('DSP preset saved.')
    })().catch(error => setMessage(error.message)).finally(() => setBusy(false))
  }

  return <form className="tool-form" onSubmit={event => {
    event.preventDefault()
    if (modified && !busy) run('apply')
  }} onInvalid={event => {
    event.preventDefault()
    const input = event.target as HTMLInputElement
    setMessage(`${input.getAttribute('aria-label')}: ${input.validationMessage}`)
  }}>
    <Plot label="Left and right EQ response" points={[
      { values: response.right.map(value => (36 - Math.max(-36, Math.min(36, value))) / 72), secondary: true },
      { values: response.left.map(value => (36 - Math.max(-36, Math.min(36, value))) / 72) },
    ]} />
    <fieldset className="tool-form" disabled={busy}>
      <section className="tool-card">
        <h3>Processing controls</h3>
        <div className="tool-fields">
          {([['Enable DSP', 'enabled'], ['Invert polarity (180°)', 'invert'], ['Enable stereo peak limiter', 'limiter']] as const)
            .map(([label, key]) => <label key={key} className="tool-check"><input type="checkbox" checked={draft[key]}
              onChange={event => update(key, event.target.checked)} /> {label}</label>)}
          <label className="tool-check"><input type="checkbox" checked={draft.subsonicFilter ?? false}
            onChange={event => update('subsonicFilter', event.target.checked)} /> Remove DC and subsonic rumble (20 Hz high-pass)</label>
          {levels.map(([label, key, min, max, step]) => <label key={key}>{label} · {draft[key].toFixed(key === 'balance' ? 2 : 1)}
            <input type="range" min={min} max={max} step={step} value={draft[key]} onChange={event => update(key, Number(event.target.value))} />
          </label>)}
          {modes.map(([label, key, options]) => <label key={key}>{label}<select value={draft[key]} onChange={event => update(key, Number(event.target.value))}>
            {options.map((option, index) => <option key={option} value={index}>{option}</option>)}
          </select></label>)}
        </div>
      </section>
      <details><summary>Parametric EQ</summary>
        <div className="tool-form tool-section">
          {draft.parametric.map((band, i) => <div className="eq-band" key={i}>
            <label className="tool-check"><input type="checkbox" checked={band.active} onChange={event => editBand(i, { active: event.target.checked })} /> Band {i + 1}</label>
            <label>Shape<select value={band.shape} onChange={event => editBand(i, { shape: Number(event.target.value) })}>
              {shapes.map((shape, index) => <option value={index} key={shape}>{shape}</option>)}</select></label>
            <label>Channel<select value={band.channel} onChange={event => editBand(i, { channel: Number(event.target.value) })}>
              {['Both', 'Left', 'Right'].map((channel, index) => <option value={index} key={channel}>{channel}</option>)}</select></label>
            {([['Hz', 'frequency', 20, 22000], ['dB', 'gain', -30, 24], ['Q', 'q', .05, 30]] as const)
              .map(([label, key, min, max]) => <label key={key}>{label}<input aria-label={'Band ' + (i + 1) + ' ' + label}
                type="number" min={min} max={max} step="any" value={band[key]} onChange={event => editBand(i, { [key]: Number(event.target.value) })} /></label>)}
            <button type="button" className="icon-button" aria-label={'Remove band ' + (i + 1)}
              onClick={() => update('parametric', draft.parametric.filter((_, index) => index !== i))}><Trash2 size={16} /></button>
          </div>)}
          <div className="tool-actions">
            <button type="button" className="load-more" disabled={draft.parametric.length >= 64}
              onClick={() => update('parametric', [...draft.parametric, { frequency: 1000, gain: 0, q: 1, shape: 0, channel: 0, active: true }])}>
              <Plus size={15} /> Add band</button>
            <button type="button" className="load-more" disabled={draft.parametric.length === 0}
              onClick={() => update('parametric', [])}>Reset bands</button>
            <button type="button" className="load-more" onClick={() => run('autoeq')}>Import AutoEQ</button>
          </div>
        </div>
      </details>
      {view.autoEqPreview && <section className="tool-card" role="status">
        <h3>AutoEQ preview</h3>
        <p>{view.autoEqPreview.details}. The modeled response is shown in the graph above. This is a software estimate, not a measurement of your headphones.</p>
        <div className="tool-actions">
          <button type="button" className="primary-action" onClick={() => run('applyAutoEq')}>Confirm and apply AutoEQ</button>
          <button type="button" className="load-more" onClick={() => run('cancelAutoEq')}>Cancel preview</button>
        </div>
      </section>}
      <details><summary>10-band graphic EQ</summary><div className="tool-fields tool-section">
        <label>Curve preset<select value={selectedCurve?.id ?? ''} onChange={event => {
          const curve = view.curvePresets?.find(curve => curve.id === event.target.value)
          if (!curve) return
          setDraft(current => ({ ...current, enabled: curve.isFlat ? current.enabled : true,
            graphic: [...curve.gains], graphicPreset: curve.isFlat ? null : curve.id }))
          setMessage('')
        }}>
          <option value="" disabled>Custom</option>
          {view.curvePresets?.map(curve => <option key={curve.id} value={curve.id}>{curve.label}</option>)}
        </select></label>
        {selectedCurve && !selectedCurve.isFlat && <small>Preset trim {selectedCurve.trimDb.toFixed(1)} dB · Peak protection
          {selectedCurve.telephone && ' · 300 Hz–3.4 kHz bandpass'}</small>}
        {centers.map((frequency, i) => <label key={frequency}>{frequency} Hz · {draft.graphic[i].toFixed(1)} dB
          <input type="range" min={-12} max={12} step={.5} value={draft.graphic[i]} onChange={event => {
            setDraft({ ...draft, graphicPreset: null,
              graphic: draft.graphic.map((value, index) => i === index ? Number(event.target.value) : value) })
            setMessage('')
          }} /></label>)}
      </div></details>
      <section className="tool-card">
        <h3>Guided speaker correction · REW FIR</h3>
        <p>Export an impulse response as mono or stereo PCM WAV from Room EQ Wizard, then choose it here. MP4A checks channels, sample rate, length and finite samples before you apply it. Applying reserves conservative preamp headroom and enables the peak limiter. Filters resample to the current output rate; this can change the intended correction. MP4A does not measure your room or create a correction filter.</p>
        <div className="tool-actions">
          <button type="button" className="load-more" onClick={() => run('impulse')}>Choose and validate FIR WAV</button>
          {view.pendingImpulse && <button type="button" className="primary-action" onClick={() => run('applyImpulse')}>Apply validated FIR</button>}
          {view.pendingImpulse && <button type="button" className="load-more" onClick={() => run('discardImpulse')}>Discard preview</button>}
          {view.impulse && <button type="button" className="load-more" disabled={view.bypassed}
            onClick={() => run('toggleImpulse')}>{view.settings.impulseBypassed ? 'Enable FIR' : 'Bypass FIR to compare'}</button>}
          <button type="button" className="load-more" disabled={!view.impulse} onClick={() => run('clearImpulse')}>Clear FIR</button>
          {view.impulse && <span>{view.impulse}</span>}
        </div>
        {view.impulseDetails && <p>{view.impulseDetails}</p>}
        {view.pendingImpulse && <p role="status">Ready to apply: {view.pendingImpulse} · {view.pendingImpulseDetails}. Current audio is unchanged until you apply.</p>}
        {view.impulse && <p role="status">{view.bypassed ? 'This output route bypasses FIR.'
          : view.settings.impulseBypassed ? 'FIR is bypassed. Other DSP settings still apply.'
          : !view.settings.enabled ? 'FIR is loaded. Enable DSP to hear it.'
          : 'FIR is enabled. Check output peaks and clipping in Live Signal before raising the preamp.'}</p>}
      </section>
      <div className="tool-fields">
        <label>DSP preset<select value={preset} onChange={event => { setPreset(event.target.value); setPendingDelete(null) }}>
          <option value="">Choose a preset</option>{view.presets.map(title => <option key={title}>{title}</option>)}
        </select></label>
        <label>Save preset as<input value={name} maxLength={100} onChange={event => setName(event.target.value)} /></label>
      </div>
      <div className="tool-actions">
        <button type="submit" className="primary-action" disabled={!modified}>Apply DSP</button>
        <button type="button" className="load-more" disabled={!preset} onClick={() => run('load')}>Load preset</button>
        <button type="button" className="load-more dsp-delete" disabled={!preset} onClick={() => setPendingDelete(preset)}>Delete preset</button>
        <button type="button" className="load-more" disabled={!name.trim()} onClick={() => run('save')}>Save preset</button>
        <button type="button" className="load-more" onClick={() => run('reset')}>Reset</button>
        <span role="status">{busy ? 'Updating DSP…' : message}</span>
      </div>
      {pendingDelete && <div className="listening-confirm" role="group" aria-label="Confirm DSP preset deletion">
        <strong>Delete {pendingDelete}?</strong>
        <p>This removes the saved preset. Current DSP and any unsaved edits stay unchanged.</p>
        <div className="tool-actions">
          <button type="button" className="load-more dsp-delete" onClick={() => void removePreset()}>Confirm delete</button>
          <button type="button" className="load-more" onClick={() => setPendingDelete(null)}>Cancel</button>
        </div>
      </div>}
    </fieldset>
  </form>
}
