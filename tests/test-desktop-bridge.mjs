import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { createRequire } from 'node:module'

const require = createRequire(new URL('../src/MP4A.Web/package.json', import.meta.url))
const ts = require('typescript')
const source = await readFile(new URL('../src/MP4A.Web/src/bridge.ts', import.meta.url), 'utf8')
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ESNext },
})
const { createBridge } = await import('data:text/javascript;base64,' + Buffer.from(outputText).toString('base64'))

const messages = []
let receive
globalThis.window = {
  setTimeout,
  clearTimeout,
  chrome: { webview: {
    addEventListener: (_type, listener) => { receive = listener },
    postMessage: message => messages.push(message),
  } },
}

const bridge = await createBridge()
const pending = Array.from({ length: 64 }, () => bridge.request('state', {}))
await assert.rejects(bridge.request('enqueue', { id: 'fixture' }), /busy/)
pending.push(bridge.request('state', {}))
await assert.rejects(bridge.request('state', {}), /busy/)
assert.equal(messages.length, 65)
assert.deepEqual(messages.map(message => message.id), Array.from({ length: 65 }, (_, index) => index + 1))
for (const message of messages)
  receive({ data: { v: 1, id: message.id, ok: true, result: null } })
await Promise.all(pending)

const enqueue = bridge.request('enqueue', { id: 'fixture' })
const request = messages.at(-1)
assert.equal(request.method, 'enqueue')
receive({ data: { v: 1, id: request.id, ok: true, result: null } })
await enqueue
assert.equal(messages.filter(message => message.method === 'enqueue').length, 1)
console.log('Desktop bridge passed: admission limit, reserved state request, sequential IDs, and capacity release.')

// Demo bridge exercises the same saved-list actions without hardware or a real profile.
window.location = { search: '?catalog' }
window.setInterval = () => 0
const catalog = await readFile(new URL('../src/MP4A.Web/demo/catalog.json', import.meta.url), 'utf8')
const demoSource = await readFile(new URL('../src/MP4A.Web/src/demo.ts', import.meta.url), 'utf8')
const demoCode = ts.transpileModule(demoSource.replace("import catalog from '../demo/catalog.json'", 'const catalog = ' + catalog), {
  compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ESNext },
}).outputText
const { DemoBridge } = await import('data:text/javascript;base64,' + Buffer.from(demoCode).toString('base64'))
const demo = new DemoBridge()
const initialDsp = await demo.request('dsp', {})
assert.deepEqual(initialDsp.presets, [])
const wide = { ...initialDsp.settings, width: 101 }
await demo.request('editDsp', { action: 'apply', settings: wide })
await demo.request('editDsp', { action: 'save', name: 'WIDE' })
await demo.request('editDsp', { action: 'save', name: 'Other' })
await assert.rejects(demo.request('editDsp', { action: 'delete', name: 'WIDE' }), /Confirm/)
assert.deepEqual((await demo.request('dsp', {})).presets, ['Other', 'WIDE'])
const removedPreset = await demo.request('editDsp', { action: 'delete', name: 'wide', confirmed: true })
assert.deepEqual(removedPreset.presets, ['Other'])
assert.deepEqual(removedPreset.settings, wide)
await assert.rejects(demo.request('editDsp', { action: 'delete', name: 'WIDE', confirmed: true }), /unavailable/)
const profile = { headphone: 'Fixture', eqSource: 'Fixture', target: 'Flat', dsp: wide }
await demo.request('saveListeningProfile', { ...profile, name: 'Active' })
await demo.request('saveListeningProfile', { ...profile, name: 'Other' })
await demo.request('applyListeningProfile', { name: 'Active', confirmed: true })
await assert.rejects(demo.request('deleteListeningProfile', { name: 'Active', confirmed: false }), /Confirm/)
assert.equal((await demo.request('listeningProfiles', {})).active, 'Active')
const removedProfile = await demo.request('deleteListeningProfile', { name: 'active', confirmed: true })
assert.equal(removedProfile.active, null)
assert.equal(removedProfile.canUndo, true)
assert.deepEqual(removedProfile.current.dsp, wide)
assert.deepEqual(removedProfile.profiles.map(item => item.name), ['Other'])
await assert.rejects(demo.request('deleteListeningProfile', { name: 'Active', confirmed: true }), /unavailable/)
console.log('Demo DSP passed: empty custom presets, confirmation, case-insensitive deletion, and live settings preserved.')
