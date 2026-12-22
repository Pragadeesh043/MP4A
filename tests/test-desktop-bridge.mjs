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
