import { useEffect, useState } from 'react'
import { Bell } from 'lucide-react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { formatDate } from '../identity/client'
import { incidentLabels, ipApi, useIpam, type AddressDetail, type IncidentDetail, type IncidentPage, type IpIncident, type NetworkContext } from './model'

export function IpNotifications({ onOpen, revision, onChanged }: {
  onOpen: (id: string) => void; revision: number; onChanged: () => void
}) {
  const [poll, setPoll] = useState(0)
  const notices = useIpam<IpIncident[]>('/notifications', revision + poll)
  useEffect(() => {
    const timer = window.setInterval(() => setPoll(value => value + 1), 30000)
    return () => window.clearInterval(timer)
  }, [])
  const [error, setError] = useState('')
  const [expanded, setExpanded] = useState(false)
  return <div className="relative">
    <button className="secondary-button" aria-expanded={expanded} onClick={() => setExpanded(value => !value)}>
      <Bell size={16} aria-hidden="true" /> Avisos {notices?.data?.length ? <span className="text-rose-200">{notices.data.length}</span> : null}
    </button>
    {expanded && <div className="absolute right-0 z-20 mt-2 grid w-72 max-w-[85vw] gap-3 rounded-lg border border-line bg-panel p-4 shadow-lg">
      {error || notices?.error ? <p className="message-error" role="alert">{error || notices?.error}</p> : null}
      {!notices ? <p role="status">Carregando avisos…</p> : notices.data?.length === 0 ? <p className="text-sm text-muted">Nenhum aviso pendente.</p> :
        notices.data?.map(item => <div key={item.id} className="border-b border-line pb-3 text-sm">
          <p className="mb-1 font-mono text-rose-200">{item.address}</p>
          <p className="mb-2 text-muted">{item.context} · {incidentLabels[item.status]}</p>
          <div className="flex flex-wrap gap-2">
            <button className="link-button" onClick={() => { setExpanded(false); onOpen(item.id) }}>Ver ocorrência</button>
            <button className="link-button" onClick={() => {
              ipApi(`/incidents/${item.id}/dismissal`, 'POST').then(() => { setError(''); onChanged() })
                .catch(failure => setError(failure.message))
            }}>Dispensar aviso</button>
          </div>
        </div>)}
    </div>}
  </div>
}

export function IpIncidents({ selected, onSelected, canWrite, revision, onChanged }: {
  selected?: string; onSelected: (id?: string) => void; canWrite: boolean; revision: number; onChanged: () => void
}) {
  const [status, setStatus] = useState('open')
  const [context, setContext] = useState('')
  const [page, setPage] = useState(1)
  const contexts = useIpam<NetworkContext[]>('/contexts', revision)
  const incidents = useIpam<IncidentPage>(`/incidents?status=${status}&page=${page}${context ? `&contextId=${context}` : ''}`, revision)
  const selection = useIpam<IncidentDetail>(selected ? `/incidents/${selected}` : null, revision)
  const detail = selection?.data
  const evidence = useIpam<AddressDetail>(detail ? `/contexts/${detail.incident.contextId}/address?address=${encodeURIComponent(detail.incident.address)}` : null, revision)
  return <>
    <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
      <h1 className="text-3xl font-semibold">Central de conflitos</h1>
      <button className="secondary-button" onClick={onChanged}>Atualizar ocorrências</button>
    </div>
    <section className="identity-panel mb-5">
      <div className="mb-4 flex flex-wrap gap-3">
        <label className="field">Estado<select value={status} onChange={event => { setStatus(event.target.value); setPage(1) }}>
          <option value="open">Em aberto</option>
          {Object.entries(incidentLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
        </select></label>
        <label className="field">Contexto<select value={context} onChange={event => { setContext(event.target.value); setPage(1) }}>
          <option value="">Todos os contextos</option>
          {contexts?.data?.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
        </select></label>
      </div>
      {incidents?.error ? <p className="message-error" role="alert">{incidents.error}</p> :
        !incidents ? <p role="status">Carregando ocorrências…</p> :
        !incidents.data?.items.length ? <p className="text-sm text-muted">Nenhuma ocorrência para este filtro.</p> :
          <ul className="grid gap-2">
            {incidents.data.items.map(item => <li className="flex flex-wrap items-center gap-3 rounded border border-line p-3 text-sm" key={item.id}>
              <button className="link-button font-mono" onClick={() => onSelected(item.id)}>{item.address}</button>
              <span>{item.context}</span><span className={item.status !== 'resolved' ? 'text-rose-200' : 'text-success'}>{incidentLabels[item.status]}</span>
              <span>{item.participants.map(asset => asset.code ?? asset.id).join(' · ') || 'Sem identificação'}</span>
              <span className="text-muted">{formatDate(item.openedAt)}</span>
            </li>)}
          </ul>}
      {incidents?.data && (page > 1 || incidents.data.hasNext) && <nav className="mt-4 flex gap-2" aria-label="Páginas de ocorrências">
        <button className="secondary-button" disabled={page <= 1} onClick={() => setPage(number => number - 1)}>Anterior</button>
        <button className="secondary-button" disabled={!incidents.data.hasNext} onClick={() => setPage(number => number + 1)}>Próxima</button>
      </nav>}
    </section>
    {selected && <section className="identity-panel" aria-label="Detalhes da ocorrência">
      <div className="mb-4 flex items-center justify-between gap-3">
        <h2 className="font-mono text-xl font-semibold">{detail?.incident.address ?? 'Ocorrência'}</h2>
        <button className="secondary-button" onClick={() => onSelected(undefined)}>Fechar ocorrência</button>
      </div>
      {selection?.error ? <p className="message-error" role="alert">{selection.error}</p> :
        !detail ? <p role="status">Carregando detalhes…</p> :
          <div className="grid gap-5">
            <div className="flex flex-wrap gap-3 text-sm text-muted">
              <span>{detail.incident.context}</span><span>{incidentLabels[detail.incident.status]}</span>
              <span>Início {formatDate(detail.incident.openedAt)}</span>
              <span>Duração {duration(detail.incident.durationSeconds)}</span>
            </div>
            <div><h3 className="mb-2 font-semibold">Patrimônios envolvidos</h3>
              <ul className="flex flex-wrap gap-2">{detail.incident.participants.map(asset => <li key={asset.id}
                className="rounded border border-rose-400/40 px-2 py-1 font-mono text-rose-200">{asset.code ?? asset.id}</li>)}</ul>
            </div>
            <div><h3 className="mb-2 font-semibold">Evidências</h3>
              {evidence?.error ? <p role="alert" className="message-error">{evidence.error}</p> : !evidence ?
                <p role="status">Carregando evidências…</p> : <ul className="grid gap-1 text-sm">{evidence.data?.evidence.map(item =>
                  <li key={item.id}>{item.detail} · {formatDate(item.seenAt)}{item.endedAt ? ' · Encerrada' : ''}</li>)}</ul>}
            </div>
            <div><h3 className="mb-2 font-semibold">Histórico da ocorrência</h3>
              <ol className="grid gap-2">{detail.events.map(event => <li className="rounded border border-line p-3 text-sm" key={event.id}>
                <p>{incidentLabels[event.status]} · {event.note}</p><p className="text-xs text-muted">{formatDate(event.at)}</p>
              </li>)}</ol>
            </div>
            {canWrite && detail.incident.status !== 'resolved' && <SubmitForm key={selected} submit="Atualizar ocorrência" action={async data => {
              await ipApi(`/incidents/${selected}`, 'PATCH', { status: value(data, 'status'), note: value(data, 'note') })
              onChanged()
              return 'Ocorrência atualizada.'
            }}>
              <label className="field">Novo estado<select name="status">
                <option value="investigating">Em investigação</option><option value="confirmed">Confirmado</option><option value="resolved">Resolvido</option>
              </select></label>
              <Field label="Nota da investigação" name="note" maxLength={500} required />
            </SubmitForm>}
          </div>}
    </section>}
  </>
}

function duration(seconds: number) {
  const minutes = Math.floor(seconds / 60)
  if (minutes < 1) return 'menos de 1 min'
  return minutes >= 60 ? `${Math.floor(minutes / 60)}h ${minutes % 60}min` : `${minutes} min`
}
