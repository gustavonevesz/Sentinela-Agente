import { useEffect, useRef, useState } from 'react'
import { X } from 'lucide-react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { formatDate, identityRequest } from '../identity/client'
import { communicationLabels, sectorLabel, states, type AssetDetail, type AssetEvent, type AssetList, type Observation, type Page, type Sector } from './models'
import { AssetOperations } from './AssetOperations'

export function AssetDrawer({ id, sectors, canWrite, onClose, onChanged }: {
  id: string
  sectors: Sector[]
  canWrite: boolean
  onClose: () => void
  onChanged: () => void
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [item, setItem] = useState<AssetDetail>()
  const [history, setHistory] = useState<Page<AssetEvent>>()
  const [page, setPage] = useState(1)
  const [historical, setHistorical] = useState<Observation>()
  const [error, setError] = useState('')
  const [historyError, setHistoryError] = useState('')
  const [revision, setRevision] = useState(0)

  useEffect(() => {
    const panel = dialog.current
    panel?.showModal()
    return () => panel?.close()
  }, [])

  useEffect(() => {
    let current = true
    identityRequest<AssetDetail>(`/assets/${id}`).then(next => {
      if (current) { setItem(next); setError('') }
    }).catch(failure => { if (current) setError(failure.message) })
    return () => { current = false }
  }, [id, revision])

  useEffect(() => {
    let current = true
    setHistory(undefined)
    setHistoryError('')
    identityRequest<Page<AssetEvent>>(`/assets/${id}/history?page=${page}`).then(data => {
      if (current) setHistory(data)
    }).catch(failure => { if (current) setHistoryError(failure.message) })
    return () => { current = false }
  }, [id, page, revision])

  const refresh = () => { setRevision(number => number + 1); setPage(1); onChanged() }

  return <dialog ref={dialog} className="asset-drawer" aria-labelledby="asset-title" onCancel={event => {
    event.preventDefault()
    onClose()
  }}>
    <header className="sticky top-0 z-10 flex items-center justify-between gap-4 border-b border-line bg-panel p-5">
      <h2 className="font-mono text-xl font-semibold" id="asset-title">{item?.asset.code ?? 'Patrimônio'}</h2>
      <button className="secondary-button" aria-label="Fechar detalhes" onClick={onClose}><X size={18} aria-hidden="true" /></button>
    </header>
    <div className="grid gap-5 p-5">
      {error ? <p role="alert" className="message-error">{error} <button className="link-button" onClick={refresh}>Tentar de novo</button></p>
        : !item ? <p role="status">Carregando detalhes…</p> : <>
          <section aria-label="Dados patrimoniais">
            <dl className="grid grid-cols-2 gap-3 text-sm">
              <Detail label="Setor" text={sectorLabel(item.sector)} />
              <Detail label="Ciclo de vida" text={states[item.asset.state]} />
              <Detail label="Hostname esperado" text={item.expectedHostname} />
              <Detail label="Comunicação" text={communicationLabels[item.communication]} />
              {item.agent && <Detail label="Versão do agente" text={item.agent.version} />}
              {item.agent?.lastSeenAt && <Detail label="Último contato" text={formatDate(item.agent.lastSeenAt)} />}
              {item.successor && <Detail label="Sucessor" text={item.successor} />}
            </dl>
          </section>
          {item.hostnameMismatch && <p className="rounded-lg border border-warning/40 p-3 text-sm text-warning">O hostname observado diverge do patrimônio.</p>}
          <ObservationDetails observation={item.inventory} />
          {canWrite && item.nextStates.length > 0 &&
            <AssetActions item={item} sectors={sectors} onSaved={refresh} />}
          {canWrite && item.nextStates.length > 0 && <AgentActions detail={item} onSaved={refresh} />}
          <AssetOperations item={item} canWrite={canWrite} />
          <section className="identity-panel">
            <h3 className="mb-3 font-semibold">Histórico</h3>
            {historyError ? <p className="message-error" role="alert">{historyError}</p> : !history ? <p role="status">Carregando histórico…</p> :
              history.items.length === 0 ? <p className="text-sm text-muted">Nenhum evento encontrado.</p> :
                <ol className="grid gap-3">
                  {history.items.map(event => <li key={event.id} className="rounded-lg border border-line p-3 text-sm">
                    <p>{eventLabel(event)}</p><p className="text-xs text-muted">{formatDate(event.occurredAt)}</p>
                    {event.action === 'inventory.observed' && <button className="link-button mt-2" onClick={() => {
                      identityRequest<Observation>(`/assets/${id}/observations/${event.after}`)
                        .then(value => { setHistorical(value); setHistoryError('') }).catch(failure => setHistoryError(failure.message))
                    }}>Ver observação</button>}
                  </li>)}
                </ol>}
            {history && (page > 1 || history.hasNext) && <div className="mt-4 flex flex-wrap gap-2">
              <button className="secondary-button" disabled={page <= 1} onClick={() => setPage(number => number - 1)}>Anterior</button>
              <button className="secondary-button" disabled={!history.hasNext} onClick={() => setPage(number => number + 1)}>Próxima</button>
            </div>}
          </section>
          {historical && <ObservationDetails observation={historical} historical onClose={() => setHistorical(undefined)} />}
        </>}
    </div>
  </dialog>
}

function Detail({ label, text }: { label: string; text: string | null }) {
  return <div className="min-w-0"><dt className="text-xs text-muted">{label}</dt><dd className="break-all">{text || '—'}</dd></div>
}

function ObservationDetails({ observation, historical, onClose }: {
  observation: Observation | null; historical?: boolean; onClose?: () => void
}) {
  return <section className="identity-panel">
    <div className="mb-3 flex flex-wrap justify-between gap-2">
      <h3 className="font-semibold">{historical ? 'Observação histórica' : 'Inventário atual'}</h3>
      {onClose && <button className="link-button" onClick={onClose}>Fechar observação</button>}
    </div>
    {!observation ? <p className="text-sm text-muted">Nenhuma observação de inventário foi registrada.</p> : <>
      <p className="mb-3 text-sm text-muted">{observation.source === 'agent' ? 'Coletada pelo agente' : 'Observação manual'} · {formatDate(observation.observedAt)}</p>
      <dl className="grid grid-cols-2 gap-3 text-sm">
        <Detail label="Hostname observado" text={observation.hostname} /><Detail label="IP principal" text={observation.primaryAddress} />
        <Detail label="Fabricante" text={observation.data.manufacturer} /><Detail label="Modelo" text={observation.data.model} />
        <Detail label="Número de série" text={observation.data.serial} /><Detail label="UUID de hardware" text={observation.data.hardwareUuid} />
        <Detail label="Sistema operacional" text={observation.data.operatingSystem} /><Detail label="Usuário Windows" text={observation.data.user} />
      </dl>
      <ul className="mt-4 grid gap-2">
        {observation.data.interfaces.map((item, index) => <li key={index} className="rounded-lg border border-line p-3 text-sm">
          <p className="font-semibold">{item.name} <span className="font-normal text-muted">· {item.dhcp === null ? 'Configuração desconhecida' : item.dhcp ? 'DHCP' : 'Manual'}{item.up === null ? '' : item.up ? ' · Ativa' : ' · Inativa'}</span></p>
          <dl className="mt-2 grid grid-cols-2 gap-2 font-mono">
            <Detail label="MAC" text={item.mac} /><Detail label="Endereços" text={item.addresses.map((address, index) =>
              item.prefixLengths?.[index] == null ? address : `${address}/${item.prefixLengths[index]}`).join(', ')} />
            <Detail label="Gateway" text={item.gateway} /><Detail label="DNS" text={item.dns.join(', ')} />
          </dl>
        </li>)}
      </ul>
    </>}
  </section>
}

function AssetActions({ item, sectors, onSaved }: { item: AssetDetail; sectors: Sector[]; onSaved: () => void }) {
  const [state, setState] = useState('')
  const inputId = useRef(crypto.randomUUID())
  const asset = item.asset
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Alterar patrimônio</summary>
    <div className="mt-4 grid gap-6">
      <SubmitForm submit="Transferir patrimônio" action={async data => {
        await identityRequest(`/assets/${asset.id}/transfers`, 'POST', {
          sectorId: value(data, 'sector'), expectedVersion: asset.version,
        })
        onSaved()
        return 'Transferência registrada.'
      }}>
        <label className="field">Setor de destino
          <select name="sector" defaultValue="" required>
            <option value="">Selecione um setor ativo</option>
            {sectors.filter(entry => entry.active && entry.id !== item.sector.id).map(entry =>
              <option key={entry.id} value={entry.id}>{sectorLabel(entry)}</option>)}
          </select>
        </label>
      </SubmitForm>
      <SubmitForm submit="Registrar mudança de estado" action={async data => {
        let successorId: string | undefined
        if (state === 'replaced') {
          const code = value(data, 'successor')
          const result = await identityRequest<AssetList>(`/assets?query=${encodeURIComponent(code)}`)
          successorId = result.items.find(entry => entry.code === code)?.id
          if (!successorId) throw new Error('Patrimônio sucessor não encontrado.')
        }
        await identityRequest(`/assets/${asset.id}/state`, 'POST', { state, successorId, expectedVersion: asset.version })
        setState('')
        onSaved()
        return 'Estado atualizado.'
      }}>
        <label className="field">Novo estado<select value={state} onChange={event => setState(event.target.value)} required>
          <option value="">Selecione</option>
          {item.nextStates.map(next => <option key={next} value={next}>{states[next]}</option>)}
        </select></label>
        {state === 'replaced' && <Field label="Patrimônio sucessor" name="successor" pattern="PC[0-9]{6}" maxLength={8} required />}
        {(state === 'replaced' || state === 'discarded') && <label className="flex gap-2 text-sm">
          <input type="checkbox" required /> Confirmo que o patrimônio será encerrado
        </label>}
      </SubmitForm>
      <details className="rounded-lg border border-line p-4">
        <summary className="cursor-pointer text-sm font-semibold">Registrar inventário observado</summary>
        <div className="mt-4"><ObservationForm assetId={asset.id} inputId={inputId} onSaved={onSaved} /></div>
      </details>
    </div>
  </details>
}

function ObservationForm({ assetId, inputId, onSaved }: {
  assetId: string; inputId: { current: string }; onSaved: () => void
}) {
  const [count, setCount] = useState(1)
  const csv = (data: FormData, field: string) => value(data, field).split(',').map(item => item.trim()).filter(Boolean)
  const optional = (data: FormData, field: string) => value(data, field).trim() || null
  const triState = (data: FormData, field: string) => {
    const selected = value(data, field)
    return selected === '' ? null : selected === 'yes'
  }

  return <SubmitForm submit="Registrar observação" action={async data => {
    const interfaces = Array.from({ length: count }, (_, index) => ({
      name: optional(data, `name-${index}`), mac: optional(data, `mac-${index}`),
      addresses: csv(data, `addresses-${index}`), gateway: optional(data, `gateway-${index}`), dns: csv(data, `dns-${index}`),
      up: triState(data, `up-${index}`), dhcp: triState(data, `dhcp-${index}`),
    }))
    await identityRequest(`/assets/${assetId}/observations`, 'POST', {
      id: inputId.current, hostname: value(data, 'hostname'), observedAt: new Date(value(data, 'observedAt')).toISOString(),
      manufacturer: optional(data, 'manufacturer'), model: optional(data, 'model'), serial: optional(data, 'serial'),
      hardwareUuid: optional(data, 'uuid'), operatingSystem: optional(data, 'os'), user: optional(data, 'user'), interfaces,
    })
    inputId.current = crypto.randomUUID()
    onSaved()
    return 'Observação registrada.'
  }}>
    <div className="grid gap-3 sm:grid-cols-2">
      <Field label="Hostname observado" name="hostname" maxLength={253} required />
      <Field label="Data e hora da observação" name="observedAt" type="datetime-local" required />
      <Field label="Fabricante" name="manufacturer" maxLength={200} /><Field label="Modelo" name="model" maxLength={200} />
      <Field label="Número de série" name="serial" maxLength={150} /><Field label="UUID de hardware" name="uuid" maxLength={36} />
      <Field label="Sistema operacional" name="os" maxLength={150} /><Field label="Usuário Windows" name="user" maxLength={150} />
    </div>
    {Array.from({ length: count }, (_, index) => <fieldset key={index} className="grid gap-3 rounded-lg border border-line p-3">
      <legend className="px-1 text-sm">Interface {index + 1}</legend>
      <Field label="Nome da interface" name={`name-${index}`} maxLength={100} required />
      <Field label="MAC" name={`mac-${index}`} maxLength={17} placeholder="00:11:22:33:44:55" />
      <Field label="IPs separados por vírgula" name={`addresses-${index}`} />
      <Field label="Gateway" name={`gateway-${index}`} maxLength={45} /><Field label="Servidores DNS separados por vírgula" name={`dns-${index}`} />
      <label className="field">Configuração IP<select name={`dhcp-${index}`}>
        <option value="">Desconhecida</option><option value="yes">DHCP</option><option value="no">Manual</option>
      </select></label>
      <label className="field">Estado da interface<select name={`up-${index}`}>
        <option value="">Desconhecido</option><option value="yes">Ativa</option><option value="no">Inativa</option>
      </select></label>
    </fieldset>)}
    <div className="flex flex-wrap gap-2">
      <button type="button" className="secondary-button" disabled={count >= 32} onClick={() => setCount(number => number + 1)}>Adicionar interface</button>
      <button type="button" className="secondary-button" disabled={count === 0} onClick={() => setCount(number => number - 1)}>Remover última interface</button>
    </div>
  </SubmitForm>
}

function eventLabel(event: AssetEvent) {
  if (event.action === 'inventory.observed') return 'Observação de inventário registrada'
  if (event.action === 'ipam.interface-bound') return 'Interface vinculada ao contexto de rede'
  if (event.action === 'energy.profile') return 'Classificação energética atualizada'
  if (event.action === 'energy.exception') return 'Exceção energética registrada'
  if (event.action.startsWith('operation.')) {
    if (event.action === 'operation.requested') return 'Operação solicitada'
    if (event.action === 'operation.reviewed') return 'Operação revisada'
    return 'Estado de operação atualizado'
  }
  if (event.action.startsWith('agent.')) {
    const descriptions: Record<string, string> = {
      'agent.enrollment-issued': 'Autorização de cadastro emitida',
      'agent.enrolled': 'Instalação do agente cadastrada',
      'agent.reactivated': 'Instalação do agente reativada',
      'agent.revoked': 'Instalação do agente revogada',
      'agent.pulse-resumed': 'Contato com o agente observado',
    }
    return descriptions[event.action] ?? 'Evento do agente'
  }
  if (event.action === 'asset.state') {
    const [next, successor] = event.after.split(' · ')
    return `${states[event.before ?? '']} → ${states[next]}${successor ? ` · ${successor}` : ''}`
  }
  const next = JSON.parse(event.after) as { Name: string; Floor: string }
  if (!event.before) return `Patrimônio cadastrado em ${next.Name}${next.Floor ? ` · ${next.Floor}` : ''}`
  const previous = JSON.parse(event.before) as { Name: string; Floor: string }
  const label = (item: typeof previous) => item.Floor ? `${item.Name} · ${item.Floor}` : item.Name
  return `Transferência: ${label(previous)} → ${label(next)}`
}

function AgentActions({ detail, onSaved }: { detail: AssetDetail; onSaved: () => void }) {
  const [grant, setGrant] = useState<{ ticket: string; expiresAt: string }>()
  const path = `/assets/${detail.asset.id}/agent`
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Cadastro do agente</summary>
    <div className="mt-4 grid gap-4">
      <SubmitForm submit="Emitir autorização de cadastro" action={async data => {
        setGrant(await identityRequest(`${path}/enrollments`, 'POST', {
          confirmCode: value(data, 'confirmCode'), replaceExisting: data.has('replaceExisting'),
          allowHardwareMismatch: data.has('allowHardwareMismatch'),
        }))
        onSaved()
      }}>
        <Field label="Patrimônio conferido na etiqueta" name="confirmCode" pattern="PC[0-9]{6}" maxLength={8} required />
        <label className="flex gap-2 text-sm"><input name="replaceExisting" type="checkbox" /> Reativar um patrimônio já cadastrado</label>
        <label className="flex gap-2 text-sm"><input name="allowHardwareMismatch" type="checkbox" /> Autorizar divergência de hardware após revisão de TI</label>
      </SubmitForm>
      {grant && <div className="rounded-lg border border-line p-3" role="status">
        <p className="mb-2 text-sm">Código de uso único · Válido até {formatDate(grant.expiresAt)}</p>
        <code className="break-all select-all text-sm">{grant.ticket}</code>
        <button type="button" className="link-button mt-2 block" onClick={() => setGrant(undefined)}>Ocultar código</button>
      </div>}
      {detail.agent && <SubmitForm submit="Revogar instalação" action={async () => {
        await identityRequest(`${path}/revocation`, 'POST')
        setGrant(undefined)
        onSaved()
        return 'Instalação revogada.'
      }}>
        <label className="flex gap-2 text-sm"><input type="checkbox" required /> Confirmo a revogação desta instalação</label>
      </SubmitForm>}
    </div>
  </details>
}
