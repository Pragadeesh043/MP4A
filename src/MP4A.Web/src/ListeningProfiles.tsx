import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Plot } from './Plot'
import type { Dsp, DspView, ListeningProfilesView } from './desktop'
import { Player, useResource } from './player'

type CatalogEntry = { id: string; model: string; kind: string; author: string; source: string
  preamp: number; bands: [number, number, number, number][] }
const routes = ['Binaural', 'Downmix', '7.1 cable', 'Direct PCM', 'Exclusive DSP', 'DoP', 'Native DSD', 'ASIO PCM']

export function ListeningProfiles({ player }: { player: Player }) {
  const load = useCallback(() => player.bridge.request('listeningProfiles', {}), [player])
  const { data, error } = useResource(load)
  const [view, setView] = useState<ListeningProfilesView>()
  const [catalog, setCatalog] = useState<CatalogEntry[]>([])
  const [catalogLoading, setCatalogLoading] = useState(true)
  const [query, setQuery] = useState('')
  const [selected, setSelected] = useState<CatalogEntry>()
  const [target, setTarget] = useState('published')
  const [preampOverride, setPreampOverride] = useState<number>()
  const [name, setName] = useState('')
  const [preview, setPreview] = useState<DspView>()
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [pendingApply, setPendingApply] = useState<string | null>(null)
  const [pendingDelete, setPendingDelete] = useState<string | null>(null)
  const [comparison, setComparison] = useState<'before' | 'after'>('after')
  const comparisonRestore = useRef<Dsp | null>(null)
  useEffect(() => () => {
    if (comparisonRestore.current) void player.bridge.request('editDsp', {
      action: 'apply', settings: comparisonRestore.current,
    }).catch(() => {})
  }, [player])
  useEffect(() => { if (data) setView(data) }, [data])
  useEffect(() => {
    let active = true
    void fetch('/opra/catalog.json').then(response => response.json()).then((items: CatalogEntry[]) => {
      if (active) { setCatalog(items); setCatalogLoading(false) }
    }).catch(() => { if (active) { setCatalogLoading(false); setMessage('The offline headphone catalog is unavailable.') } })
    return () => { active = false }
  }, [])
  const matches = useMemo(() => query.trim().length < 2 ? [] : catalog.filter(item =>
    item.model.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase())).slice(0, 40), [catalog, query])
  const settings: Dsp | undefined = useMemo(() => {
    if (!view || !selected) return undefined
    const base = view.current.dsp
    if (target === 'flat') return { ...base, enabled: true, preamp: 0, bass: 0, graphic: base.graphic.map(() => 0),
      graphicPreset: null, parametric: [], limiter: true }
    const bands = selected.bands.map(([frequency, gain, q, shape]) => ({ frequency, gain, q, shape, channel: 0, active: true }))
    // A sampled maximum is used for the recommendation. The limiter remains on for intersample peaks.
    return { ...base, enabled: true, preamp: preampOverride ?? Math.min(selected.preamp, 0), bass: 0,
      graphic: base.graphic.map(() => 0), graphicPreset: null, parametric: bands, limiter: true,
      headroom: Math.max(base.headroom, 1) }
  }, [view, selected, target, preampOverride])
  const modeledPeak = preview ? Math.max(...preview.left, ...preview.right) : 0
  const recommendedPreamp = settings ? Math.max(-24, settings.preamp - Math.max(0, modeledPeak + 1)) : 0
  useEffect(() => {
    if (!settings) return
    let active = true
    void player.bridge.request('editDsp', { action: 'preview', settings }).then(result => {
      if (active) setPreview(result)
    }).catch(reason => { if (active) setMessage(reason.message) })
    return () => { active = false }
  }, [player, settings])
  async function save() {
    if (!settings || !selected || comparison === 'before') return
    setBusy(true); setMessage('')
    try {
      const result = await player.bridge.request('saveListeningProfile', {
        name: name.trim(), headphone: selected.model, eqSource: `${selected.author} · ${selected.source} · OPRA ${selected.id}`,
        target: target === 'flat' ? 'Flat (no correction)' : 'Published OPRA correction', dsp: settings,
      })
      setView(result); setMessage('Profile saved. Choose Apply to hear it.')
    } catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not save profile.') }
    finally { setBusy(false) }
  }
  async function apply(profileName: string) {
    const profile = view?.profiles.find(item => item.name === profileName)
    if (!profile) return
    setBusy(true); setMessage('')
    try {
      setView(await player.bridge.request('applyListeningProfile', { name: profileName, confirmed: true }))
      setPendingApply(null)
      comparisonRestore.current = null; setComparison('after')
      setMessage('Profile applied. Check your listening level.')
    } catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not apply profile.') }
    finally { setBusy(false) }
  }
  async function remove(profileName: string) {
    if (busy || comparison === 'before') return
    setBusy(true); setMessage('')
    try {
      setView(await player.bridge.request('deleteListeningProfile', { name: profileName, confirmed: true }))
      setPendingDelete(null); setPendingApply(null)
      setMessage('Profile deleted. Current output and DSP unchanged.')
    } catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not delete profile.') }
    finally { setBusy(false) }
  }
  async function undo() {
    setBusy(true); setMessage('')
    try { setView(await player.bridge.request('undoListeningProfile', {})); comparisonRestore.current = null;
      setComparison('after'); setMessage('Previous output and DSP restored.') }
    catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not restore the previous profile.') }
    finally { setBusy(false) }
  }
  async function compare() {
    if (!view?.processed || !view.active) return
    const active = view.profiles.find(item => item.name === view.active)
    if (!active) return
    setBusy(true); setMessage('')
    try {
      const after = active.output.dsp
      if (comparison === 'after') {
        const modeled = await player.bridge.request('editDsp', { action: 'preview', settings: after })
        const averageDb = [...modeled.left, ...modeled.right].reduce((sum, value) => sum + value, 0) /
          (modeled.left.length + modeled.right.length)
        const before: Dsp = { ...after, preamp: Math.max(-24, Math.min(0, averageDb)), bass: 0,
          graphic: after.graphic.map(() => 0), graphicPreset: null, parametric: [], limiter: true }
        await player.bridge.request('editDsp', { action: 'apply', settings: before })
        comparisonRestore.current = after
        setComparison('before'); setMessage('BEFORE · EQ bypassed, modeled average level matched. FIR and other DSP stay active.')
      } else {
        await player.bridge.request('editDsp', { action: 'apply', settings: after })
        comparisonRestore.current = null
        setComparison('after'); setMessage('AFTER · saved EQ restored.')
      }
    } catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not change comparison state.') }
    finally { setBusy(false) }
  }
  if (!view) return <p role="status">{error ?? 'Reading listening profiles…'}</p>
  const activeOutput = view.devices.find(device => device.id === view.deviceId)?.name ?? 'No output selected'
  const pending = view.profiles.find(item => item.name === pendingApply)
  const deleting = view.profiles.find(item => item.name === pendingDelete)
  return <div className="listening-workspace">
    <header className="listening-intro">
      <div><span className="listening-kicker">YOUR SOUND</span><h3>Listening profiles</h3>
        <p>Match a headphone or IEM, preview its EQ, then save a sound you can return to.</p></div>
      <span className="listening-output" title={activeOutput}>Output · {activeOutput}</span>
    </header>

    <section className="listening-panel" aria-labelledby="profile-discover-title">
      <div className="listening-panel-heading"><span className="listening-step">01</span><div>
        <h4 id="profile-discover-title">Find your model</h4><p>Choose the exact model and measurement source.</p>
      </div></div>
      <label className="listening-search">Search headphones or IEMs
        <input type="search" value={query} onChange={event => {
          setQuery(event.target.value); setSelected(undefined); setPreview(undefined); setPreampOverride(undefined)
        }} placeholder="Try Sony WH-1000XM5" autoComplete="off" />
      </label>
      {query.trim().length >= 2 && <div className="listening-results" role="group" aria-label="Matching models">
        {matches.length ? matches.map(item => <button type="button" className="listening-result" key={item.id}
          aria-pressed={selected?.id === item.id} onClick={() => {
            setSelected(item); setPreview(undefined); setPreampOverride(undefined)
          }}><span><strong>{item.model}</strong><small>{item.kind === 'in_ear' ? 'IEM' : 'Headphone'} · {item.source || item.author}</small></span>
          <span aria-hidden="true">{selected?.id === item.id ? '✓' : '›'}</span></button>)
          : <p className="listening-empty">{catalogLoading ? 'Loading the offline catalog…' :
            'No catalog match. Check the exact model name; you can still import AutoEq in Manual DSP.'}</p>}
      </div>}
      {!query && <p className="listening-hint">Search the bundled offline catalog. Passive headphones cannot be detected automatically.</p>}
    </section>

    {selected && <section className="listening-panel" aria-labelledby="profile-preview-title">
      <div className="listening-panel-heading"><span className="listening-step">02</span><div>
        <h4 id="profile-preview-title">Shape the sound</h4><p>{selected.model} · {selected.author} · {selected.source}</p>
      </div></div>
      <div className="listening-fields"><label>Correction<select value={target} onChange={event => {
        setTarget(event.target.value); setPreview(undefined); setPreampOverride(undefined)
      }}><option value="published">Published OPRA correction</option><option value="flat">Flat · no correction</option></select></label>
        <div className="listening-stat"><span>Preview preamp</span><strong>{settings?.preamp.toFixed(1)} dB</strong></div>
        <div className="listening-stat"><span>Peak protection</span><strong>On</strong></div></div>
      {preview && <div className="listening-curve"><Plot label="Modeled left and right software EQ response" points={[
        { values: preview.right.map(value => (36 - Math.max(-36, Math.min(36, value))) / 72), secondary: true },
        { values: preview.left.map(value => (36 - Math.max(-36, Math.min(36, value))) / 72) },
      ]} /><div className="listening-curve-key"><span>Left channel</span><span>Right channel</span><span>Simulated · not a headphone measurement</span></div></div>}
      <div className="listening-headroom"><span>Published preamp {selected.preamp.toFixed(1)} dB · modeled peak {modeledPeak.toFixed(1)} dB</span>
        {preview && modeledPeak > -1 && <button type="button" className="load-more" onClick={() => setPreampOverride(recommendedPreamp)}>
          Use suggested headroom · {recommendedPreamp.toFixed(1)} dB</button>}</div>
      <div className="listening-save"><label>Name this profile<input value={name} maxLength={100}
        onChange={event => setName(event.target.value)} placeholder={`${selected.model} · everyday`} /></label>
        <button type="button" className="primary-action" disabled={busy || !name.trim() || comparison === 'before'}
          onClick={() => void save()}>Save profile</button></div>
      <p className="listening-hint">{comparison === 'before' ? 'Choose Hear after before saving a profile.' :
        'Saving keeps the current output route, volume, crossfeed, loudness and FIR settings. It does not change playback until you apply it.'}</p>
    </section>}

    <section className="listening-panel" aria-labelledby="saved-profiles-title">
      <div className="listening-panel-heading"><span className="listening-step">03</span><div>
        <h4 id="saved-profiles-title">Saved profiles</h4><p>Choose when to switch. Connected output matches appear first.</p>
      </div></div>
      {view.profiles.length === 0 ? <div className="listening-empty">Your saved profiles will appear here.</div> :
        <div className="listening-saved">{[...view.profiles].sort((a, b) =>
          Number(b.deviceId === view.deviceId) - Number(a.deviceId === view.deviceId)).map(item => {
          const device = view.devices.find(candidate => candidate.id === item.deviceId)
          return <div className="listening-saved-row" key={item.name}>
            <div><div className="listening-saved-title"><strong>{item.name}</strong>
              {item.name === view.active && <span className="listening-badge">Active</span>}
              {item.deviceId === view.deviceId && item.name !== view.active && <span className="listening-badge">This output</span>}</div>
              <small>{item.headphone || 'Manual profile'} · {device?.name ?? 'Output disconnected'} · {routes[item.output.route]}</small></div>
            <div className="listening-saved-actions">
              <button type="button" className="load-more" disabled={busy || !device || item.name === view.active}
                onClick={() => { setPendingDelete(null); setPendingApply(item.name) }}>Apply</button>
              <button type="button" className="load-more dsp-delete" aria-label={'Delete profile ' + item.name}
                disabled={busy || comparison === 'before'} onClick={() => { setPendingApply(null); setPendingDelete(item.name) }}>Delete</button>
            </div>
          </div>
        })}</div>}
      {pending && <div className="listening-confirm" role="group" aria-label="Confirm listening profile change">
        <strong>Apply {pending.name}?</strong>
        <p>This will use {view.devices.find(device => device.id === pending.deviceId)?.name}, {routes[pending.output.route]}, volume {pending.output.volume}%, and the saved DSP settings. You can undo the change.</p>
        <div className="tool-actions"><button type="button" className="primary-action" disabled={busy}
          onClick={() => void apply(pending.name)}>Confirm and apply</button>
          <button type="button" className="load-more" onClick={() => setPendingApply(null)}>Cancel</button></div>
      </div>}
      {deleting && <div className="listening-confirm" role="group" aria-label="Confirm listening profile deletion">
        <strong>Delete {deleting.name}?</strong>
        <p>This removes the saved profile only. Current output, volume and DSP will stay as they are.</p>
        <div className="tool-actions"><button type="button" className="load-more dsp-delete" disabled={busy || comparison === 'before'}
          onClick={() => void remove(deleting.name)}>Confirm delete</button>
          <button type="button" className="load-more" disabled={busy} onClick={() => setPendingDelete(null)}>Cancel</button></div>
      </div>}
      <div className="listening-footer"><button type="button" className="load-more" disabled={busy || !!deleting || !view.canUndo}
        onClick={() => void undo()}>Undo last change</button>
        <span role="status">{busy ? 'Updating…' : message}</span></div>
    </section>

    <section className="listening-panel listening-compare" aria-labelledby="compare-title">
      <div><h4 id="compare-title">Compare EQ</h4><p>Hear the same passage before and after, with an approximate level match.</p></div>
      <div className="listening-compare-actions"><span className="listening-badge" role="status">{comparison === 'before' ? 'BEFORE · EQ bypassed' : 'AFTER · saved EQ'}</span>
        <button type="button" className="load-more" disabled={busy || !!deleting || !view.processed || !view.active}
          onClick={() => void compare()}>{comparison === 'after' ? 'Hear before' : 'Hear after'}</button></div>
      {!view.processed && <p>Direct PCM and native DSD bypass DSP. Select a compatible DSP route to compare.</p>}
    </section>

    <details className="listening-notes"><summary>About measurements, safety and attribution</summary>
      <p>Published EQ curves are estimates. Fit, seal, pads and unit variation affect real sound. OPRA supplies filters, not raw measurement or target samples, so MP4A shows a simulated software response. The limiter is enabled, but the graph cannot predict every music or intersample peak. EQ comparison keeps FIR and other DSP active.</p>
      <div className="listening-credit"><img src="/opra/logo.png" alt="OPRA" width="64" /><span>Offline data from <button type="button" onClick={() => void player.send('openRepository', { page: 'opra' })}>OPRA</button> · <button type="button" onClick={() => void player.send('openRepository', { page: 'opraLicense' })}>CC BY-SA 4.0</button> · <button type="button" onClick={() => void player.send('openRepository', { page: 'opraNotices' })}>Notices</button></span></div>
    </details>
  </div>
}
