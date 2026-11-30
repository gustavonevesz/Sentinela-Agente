const { randomUUID } = require('node:crypto')
const { setTimeout: wait } = require('node:timers/promises')

async function main() {
  let stdin = ''
  for await (const chunk of process.stdin) stdin += chunk
  const { origin, agents, adminCookie, sectorId, month } = JSON.parse(stdin)
  if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(origin) || agents.length !== 650)
    throw new Error('O ensaio exige o ambiente descartavel em loopback e 650 agentes sinteticos.')

  const samples = {}
  const failures = {}
  const admin = { Cookie: adminCookie, Origin: origin, 'X-Sentinela-Request': '1' }
  const concurrency = 16
  const overall = performance.now()

  async function request(label, path, headers, body, expected, validate = () => true) {
    const started = performance.now()
    try {
      const response = await fetch(origin + path, {
        method: body ? 'POST' : 'GET', redirect: 'error', signal: AbortSignal.timeout(20000),
        headers: { ...headers, ...(body ? { 'Content-Type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined,
      })
      const data = await response.json().catch(() => null)
      const outcome = response.status !== expected ? String(response.status) : validate(data) ? null : 'resposta'
      if (outcome) failures[label + ':' + outcome] = (failures[label + ':' + outcome] ?? 0) + 1
      return outcome ? null : data
    } catch (error) {
      const outcome = label + ':' + error.name
      failures[outcome] = (failures[outcome] ?? 0) + 1
      return null
    } finally {
      (samples[label] ??= []).push(performance.now() - started)
    }
  }

  const rounds = {}
  async function burst(phase, sequence, resync) {
    const started = performance.now()
    let cursor = 0
    await Promise.all(Array.from({ length: concurrency }, async () => {
      for (let index = cursor++; index < agents.length; index = cursor++) {
        const { id, secret, code } = agents[index]
        const headers = { 'X-Sentinela-Installation': id, Authorization: 'Bearer ' + secret }
        const pulse = await request(phase + '.heartbeat', '/agent/v1/pulse', headers, {
          sequence, version: '1.0.0',
        }, 200, data => data?.acceptedSequence === sequence && data?.code === code && (!resync || data?.requestInventory))
        if (!pulse || !resync) continue
        await request(phase + '.inventory', '/agent/v1/inventory-observations', headers, {
          id: randomUUID(), observedAt: new Date().toISOString(), hostname: code, operatingSystem: 'Windows sintetico',
          interfaces: [{ name: 'Ethernet virtual', dhcp: true, up: true,
            addresses: [`10.254.${Math.floor(index / 254)}.${index % 254 + 1}`], prefixLengths: [24], dns: [] }],
        }, 201)
      }
    }))
    rounds[phase] = Math.round(performance.now() - started)
  }

  await burst('cold', 1, true)
  await burst('warm', 2, false)
  await wait(6000)
  await Promise.all([
    burst('reconnect', 3, true),
    (async () => {
      for (let page = 1; page <= 6; page++)
        await request('assets.read', '/api/v1/assets?sectorId=' + sectorId + '&page=' + page, admin, null, 200,
          data => data?.items?.length === 30)
      await request('report.generate', '/api/v1/reports/runs', admin, {
        id: randomUUID(), formats: ['pdf', 'xlsx'],
        filter: { period: 'monthly', start: month, template: 'technical', sections: ['summary', 'inventory', 'availability'] },
      }, 201, data => data?.formats?.length === 2)
    })(),
  ])

  const metrics = {}
  for (const [label, values] of Object.entries(samples)) {
    values.sort((left, right) => left - right)
    const percentile = fraction => Math.round(values[Math.ceil(values.length * fraction) - 1])
    metrics[label] = { requests: values.length, p50Ms: percentile(.5), p95Ms: percentile(.95), p99Ms: percentile(.99) }
  }
  console.log(JSON.stringify({ agents: agents.length, concurrency, elapsedMs: Math.round(performance.now() - overall), rounds, failures, metrics }))
  if (Object.keys(failures).length) process.exitCode = 1
}

main().catch(error => {
  console.error(error.message)
  process.exitCode = 1
})
