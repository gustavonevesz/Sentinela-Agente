import { useEffect, useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { formatDate, identityRequest } from '../identity/client'
import type { AssetDetail } from './models'

type Kind = 'inventory' | 'hostname' | 'network'
interface Operation {
  id: string; kind: Kind; state: string; reason: string; simulate: boolean; createdAt: string; expiresAt: string
  finishedAt: string | null; verifyBy: string | null;
}
interface Details {
  operation: Operation
  receipts: { id: string; state: string; at: string; evidence: {
    note: string | null; hostname: string | null; observationId: string | null; before: Settings | null; observed: Settings | null
  } }[]
}
interface Settings { dhcp: boolean; address: string | null; prefix: number | null; gateway: string | null; dnsAutomatic: boolean; dns: string[] }

const kindLabels = { inventory: 'Atualizar inventário', hostname: 'Padronizar hostname', network: 'Alterar IPv4 ou DNS' }
const stateLabels: Record<string, string> = {
  requested: 'Aguardando agente', executing: 'Em execução', verifying: 'Aguardando verificação',
  'awaiting-restart': 'Aguardando reinicialização', completed: 'Concluída', simulated: 'Simulada',
  'rolled-back': 'Configuração anterior recuperada', rejected: 'Rejeitada', failed: 'Falhou',
  unknown: 'Resultado desconhecido', cancelled: 'Cancelada', expired: 'Expirada',
}

export function AssetOperations({ item, canWrite }: { item: AssetDetail; canWrite: boolean }) {
  const [operations, setOperations] = useState<Operation[]>()
  const [selected, setSelected] = useState<string>()
  const [detail, setDetail] = useState<Details>()
  const [error, setError] = useState('')
  const [revision, setRevision] = useState(0)
  const refresh = () => setRevision(value => value + 1)

  useEffect(() => {
    let current = true
    async function load() {
      try {
        const items = await identityRequest<Operation[]>(`/assets/${item.asset.id}/operations`)
        const chosen = selected ? await identityRequest<Details>(`/operations/${selected}`) : undefined
        if (current) { setOperations(items); setDetail(chosen); setError('') }
      } catch (failure) {
        if (current) setError(failure instanceof Error ? failure.message : 'Falha na consulta de operações.')
      }
    }
    void load()
    const timer = window.setInterval(() => void load(), 10_000)
    return () => { current = false; window.clearInterval(timer) }
  }, [item.asset.id, revision, selected])

  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Operações controladas</summary>
    <div className="mt-4 grid gap-4">
      {canWrite && item.agent && item.nextStates.length > 0 && <OperationForm item={item} onSaved={id => { setSelected(id); refresh() }} />}
      {error && <p className="message-error" role="alert">{error}</p>}
      <div className="flex items-center justify-between gap-3">
        <h3 className="font-semibold">Solicitações recentes</h3>
        <button className="secondary-button" onClick={refresh}>Atualizar operações</button>
      </div>
      {!operations ? <p role="status">Consultando operações…</p> : !operations.length ?
        <p className="text-sm text-muted">Nenhuma operação registrada.</p> :
        <ul className="grid gap-2">{operations.map(operation => <li key={operation.id} className="flex flex-wrap gap-2 rounded border border-line p-2 text-sm">
          <button className="link-button" onClick={() => { setDetail(undefined); setSelected(operation.id) }}>{kindLabels[operation.kind]}</button>
          <span>{stateLabels[operation.state]}</span>
          {operation.simulate && <span className="text-muted">Simulação</span>}
        </li>)}</ul>}
      {detail && <section className="rounded-lg border border-line p-3" aria-label="Evidências da operação">
        <div className="mb-3 flex justify-between gap-2">
          <h3 className="font-semibold">{kindLabels[detail.operation.kind]} · {stateLabels[detail.operation.state]}</h3>
          <button className="link-button" onClick={() => { setSelected(undefined); setDetail(undefined) }}>Fechar evidências</button>
        </div>
        <p className="mb-2 text-sm">{detail.operation.reason}</p>
        <p className="mb-3 text-xs text-muted">Solicitada em {formatDate(detail.operation.createdAt)} · Aceite até {formatDate(detail.operation.expiresAt)}</p>
        {!!detail.receipts.length && <ol className="grid gap-2">{detail.receipts.map(receipt =>
          <li key={receipt.id} className="rounded border border-line p-2 text-sm">
            <p>{stateLabels[receipt.state]} · {formatDate(receipt.at)}</p>
            {receipt.evidence.note && <p className="text-muted">{receipt.evidence.note}</p>}
            {receipt.evidence.hostname && <p className="font-mono">{receipt.evidence.hostname}</p>}
            {receipt.evidence.before && <SettingsLine title="Configuração anterior" value={receipt.evidence.before} />}
            {receipt.evidence.observed && <SettingsLine title={detail.operation.simulate ? 'Configuração simulada' : 'Configuração observada'} value={receipt.evidence.observed} />}
            {receipt.evidence.observationId && <p className="break-all font-mono text-xs">Inventário {receipt.evidence.observationId}</p>}
          </li>)}</ol>}
        {canWrite && !detail.operation.finishedAt && ['requested', 'expired', 'unknown'].includes(detail.operation.state) &&
          <div className="mt-3"><SubmitForm key={detail.operation.id} submit={detail.operation.state === 'requested' ? 'Cancelar solicitação' : 'Registrar revisão'}
            action={async data => {
              await identityRequest(`/operations/${detail.operation.id}/review`, 'POST', { note: value(data, 'note') })
              refresh()
            }}>
            <Field label="Justificativa da revisão" name="note" maxLength={350} required />
          </SubmitForm></div>}
      </section>}
    </div>
  </details>
}

function SettingsLine({ title, value: network }: { title: string; value: Settings }) {
  return <p className="text-xs text-muted">
    {title} · {network.dhcp ? 'DHCP' : 'IP fixo'} · {network.address ?? 'Sem endereço'}{network.prefix == null ? '' : `/${network.prefix}`}
    {network.gateway ? ` · Gateway ${network.gateway}` : ''} · DNS {network.dnsAutomatic ? 'automático' : network.dns.join(', ')}
  </p>
}

function OperationForm({ item, onSaved }: { item: AssetDetail; onSaved: (id: string) => void }) {
  const [kind, setKind] = useState<Kind>('inventory')
  const [mode, setMode] = useState('dhcp')
  const [dns, setDns] = useState('keep')
  const adapters = item.inventory?.data.interfaces.filter(item => item.mac) ?? []
  return <SubmitForm submit="Solicitar operação" action={async data => {
    const adapter = adapters[Number(value(data, 'adapter'))]
    const network = kind === 'network' ? {
      interfaceName: adapter?.name, mac: adapter?.mac, mode,
      address: mode === 'static' ? value(data, 'address').trim() : null,
      prefix: mode === 'static' ? Number(value(data, 'prefix')) : null,
      gateway: mode === 'static' ? value(data, 'gateway').trim() : null,
      dnsMode: dns, dns: dns === 'manual' ? value(data, 'dns').split(',').map(item => item.trim()).filter(Boolean) : [],
    } : null
    const operation = await identityRequest<Operation>(`/assets/${item.asset.id}/operations`, 'POST', {
      kind, reason: value(data, 'reason'), simulate: kind !== 'inventory' && !data.has('live'), network,
    })
    onSaved(operation.id)
    return 'Solicitação registrada.'
  }}>
    <label className="field">Ação<select value={kind} onChange={event => setKind(event.target.value as Kind)}>
      {Object.entries(kindLabels).map(([key, label]) => <option value={key} key={key}
        disabled={key === 'network' && adapters.length === 0}>{label}</option>)}
    </select></label>
    {kind === 'hostname' && <p className="text-sm text-muted">Hostname esperado <code>{item.expectedHostname}</code></p>}
    {kind === 'network' && <>
      <label className="field">Interface<select name="adapter" defaultValue="" required>
        <option value="">Selecione</option>{adapters.map((adapter, index) => <option key={index} value={index}>{adapter.name} · {adapter.mac}</option>)}
      </select></label>
      <label className="field">Configuração IPv4<select value={mode} onChange={event => {
        setMode(event.target.value)
        if (event.target.value === 'dns' && dns === 'keep') setDns('automatic')
      }}>
        <option value="dhcp">Ativar DHCP</option><option value="static">IP fixo reservado</option><option value="dns">Alterar somente DNS</option>
      </select></label>
      {mode === 'static' && <div className="grid gap-3 sm:grid-cols-2">
        <Field label="IPv4 reservado" name="address" maxLength={15} required />
        <Field label="Prefixo" name="prefix" type="number" min={1} max={30} required />
        <Field label="Gateway" name="gateway" maxLength={15} required />
      </div>}
      <label className="field">DNS<select value={dns} onChange={event => setDns(event.target.value)}>
        <option value="keep" disabled={mode === 'dns'}>Manter</option><option value="automatic">Automático</option><option value="manual">Manual</option>
      </select></label>
      {dns === 'manual' && <Field label="Servidores DNS IPv4 separados por vírgulas" name="dns" maxLength={70} required />}
    </>}
    {kind !== 'inventory' && <label className="flex gap-2 text-sm">
      <input name="live" type="checkbox" key={kind} /> Solicitar alteração real em estação autorizada
    </label>}
    <Field label="Justificativa da operação" name="reason" maxLength={350} required />
  </SubmitForm>
}
