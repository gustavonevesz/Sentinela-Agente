import { useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { formatDate } from '../identity/client'
import { IpamRegistration, resolveAssetId } from './IpamRegistration'
import { ipApi, ipLabels, useIpam, type AddressDetail, type IpCell, type IpPage, type NetworkContext, type NetworkRange } from './model'

export function IpMap({ canWrite, sectorId }: { canWrite: boolean; sectorId?: string }) {
  const [selectedContext, setContext] = useState('')
  const [selectedRange, setRange] = useState('')
  const [selectedAddress, setAddress] = useState('')
  const [offsets, setOffsets] = useState(['0'])
  const [page, setPage] = useState(1)
  const [suggestions, setSuggestions] = useState(false)
  const [statusFilter, setStatusFilter] = useState('')
  const [revision, setRevision] = useState(0)
  const refresh = () => setRevision(number => number + 1)
  const contexts = useIpam<NetworkContext[]>('/contexts', revision)
  const context = selectedContext || contexts?.data?.[0]?.id || ''
  const ranges = useIpam<NetworkRange[]>(context && !sectorId ? `/contexts/${context}/ranges` : null, revision)
  const range = selectedRange || ranges?.data?.[0]?.id || ''
  const viewPath = sectorId && context ? `/contexts/${context}/sector-map?sectorId=${sectorId}&page=${page}` :
    range ? suggestions ? `/ranges/${range}/suggestions?page=${page}`
      : `/ranges/${range}/map?cursor=${offsets.at(-1)}` : null
  const map = useIpam<IpPage>(viewPath, revision)
  const visible = map?.data?.items.filter(item => !statusFilter || item.status === statusFilter)
  function reset() { setAddress(''); setOffsets(['0']); setPage(1) }

  return <section className={sectorId ? 'identity-panel mt-5' : ''}>
    {sectorId ? <h2 className="mb-4 text-xl font-semibold">Mapa de IPs do setor</h2> :
      <h1 className="mb-6 text-3xl font-semibold">Mapa de IPs</h1>}
    <div className={sectorId ? '' : 'identity-panel'}>
      <div className="mb-4 flex flex-wrap items-end gap-3">
        {!!contexts?.data?.length && <div className="field">
          <label htmlFor="ip-context">Contexto de rede</label>
          <select id="ip-context" value={context} onChange={event => { setContext(event.target.value); setRange(''); reset() }}>
            {contexts.data.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </select>
        </div>}
        {!sectorId && !!ranges?.data?.length && <div className="field">
          <label htmlFor="ip-range">Faixa e categoria</label>
          <select id="ip-range" value={range} onChange={event => { setRange(event.target.value); reset() }}>
            {ranges.data.map(item => <option key={item.id} value={item.id}>{item.category} · {item.cidr} · {item.first}–{item.last}</option>)}
          </select>
        </div>}
        {!sectorId && range && <button type="button" className="secondary-button" aria-pressed={suggestions}
          onClick={() => { setSuggestions(value => !value); setStatusFilter(''); reset() }}>Sugerir IPs disponíveis</button>}
        {viewPath && !suggestions && <label className="field">Estado nesta página
          <select value={statusFilter} onChange={event => setStatusFilter(event.target.value)}>
            <option value="">Todos</option>
            {Object.entries(ipLabels).map(([state, label]) => <option value={state} key={state}>{label}</option>)}
          </select>
        </label>}
        <button type="button" className="secondary-button" onClick={refresh}>Atualizar mapa</button>
      </div>
      {contexts?.error || ranges?.error || map?.error ? <p className="message-error" role="alert">{contexts?.error ?? ranges?.error ?? map?.error}</p> :
        !contexts || (context && !sectorId && !ranges) || (viewPath && !map) ? <p role="status">Carregando endereços…</p> :
        !context ? <p className="text-sm text-muted">Nenhum contexto de rede cadastrado.</p> :
        !viewPath ? <p className="text-sm text-muted">Nenhuma faixa cadastrada neste contexto.</p> :
        !visible?.length ? <p className="text-sm text-muted">
          {sectorId ? 'Nenhum IP associado ao setor neste contexto.' : 'Nenhum endereço nesta página.'}</p> :
          <IpGrid cells={visible} onSelect={setAddress} />}
      <div className="mt-4 flex flex-wrap gap-x-4 gap-y-2">
        {Object.entries(ipLabels).map(([state, label]) => <span className="flex items-center gap-2 text-xs text-muted" key={state}>
          <span className="ip-key" data-ip-state={state} aria-hidden="true" />{label}
        </span>)}
      </div>
      {map?.data && (page > 1 || offsets.length > 1 || map.data.next || map.data.hasNext) &&
        <nav className="mt-4 flex flex-wrap items-center gap-2" aria-label="Páginas de IP">
          <button className="secondary-button" disabled={page <= 1 && offsets.length <= 1} onClick={() => {
            setAddress(''); if (sectorId || suggestions) setPage(number => number - 1)
            else setOffsets(items => items.slice(0, -1))
          }}>Anterior</button>
          <button className="secondary-button" disabled={!map.data.next && !map.data.hasNext} onClick={() => {
            setAddress(''); if (sectorId || suggestions) setPage(number => number + 1)
            else if (map.data?.next) setOffsets(items => [...items, map.data!.next!])
          }}>Próxima página</button>
        </nav>}
    </div>
    {selectedAddress && <AddressPanel address={selectedAddress} context={context} canWrite={canWrite}
      revision={revision} onSaved={refresh} onClose={() => setAddress('')} />}
    {canWrite && !sectorId && <IpamRegistration context={context} onContext={id => { setContext(id); setRange(''); reset(); refresh() }}
      onRange={id => { setRange(id); reset(); refresh() }} onSaved={refresh} />}
  </section>
}

function IpGrid({ cells, onSelect }: { cells: IpCell[]; onSelect: (value: string) => void }) {
  const groups = new Map<string, IpCell[]>()
  for (const item of cells) {
    const label = `${item.cidr} · ${item.category}`
    const group = groups.get(label)
    if (group) group.push(item)
    else groups.set(label, [item])
  }
  return <div className="grid gap-4">
    {[...groups].map(([label, items]) => <div key={label}>
      <h3 className="mb-2 text-sm font-semibold">{label}</h3>
      <div className="ip-grid">
        {items.map(item => <button key={item.address} type="button" className="ip-cell" data-ip-state={item.status}
          onClick={() => onSelect(item.address)} aria-label={`${item.address} · ${ipLabels[item.status]}`}
          title={ipLabels[item.status]}>{item.address}</button>)}
      </div>
    </div>)}
  </div>
}

function AddressPanel({ address, context, canWrite, revision, onSaved, onClose }: {
  address: string; context: string; canWrite: boolean; revision: number; onSaved: () => void; onClose: () => void
}) {
  const result = useIpam<AddressDetail>(`/contexts/${context}/address?address=${encodeURIComponent(address)}`, revision)
  const detail = result?.data
  return <section className="identity-panel mt-4" aria-label="Detalhes do endereço">
    <div className="mb-4 flex items-center justify-between gap-3">
      <div><h3 className="break-all font-mono text-lg font-semibold">{address}</h3>
        {detail && <p className="text-sm text-muted">{ipLabels[detail.cell.status]}</p>}</div>
      <button className="secondary-button" onClick={onClose}>Fechar detalhes</button>
    </div>
    {result?.error ? <p className="message-error" role="alert">{result.error}</p> : !detail ? <p role="status">Consultando endereço…</p> :
      <div className="grid gap-4">
        {canWrite && detail.cell.status === 'available' && <SubmitForm submit="Reservar endereço" action={async data => {
          await ipApi(`/contexts/${context}/reservations`, 'POST', { address, reason: value(data, 'reason'), assetId: await resolveAssetId(data) })
          onSaved()
        }}>
          <Field label="Justificativa da reserva" name="reason" maxLength={350} required />
          <Field label="Patrimônio de destino, se conhecido" name="code" maxLength={8} pattern="PC[0-9]{6}" />
        </SubmitForm>}
        {canWrite && detail.cell.reservationId && <SubmitForm submit="Liberar reserva" action={async () => {
          await ipApi(`/reservations/${detail.cell.reservationId}/release`, 'POST')
          onSaved()
        }}><label className="flex items-center gap-2 text-sm"><input type="checkbox" required /> Confirmo a liberação da reserva</label></SubmitForm>}
        {detail.reservations.length > 0 && <div><h4 className="mb-2 font-semibold">Reservas</h4>
          <ul className="grid gap-1 text-sm">{detail.reservations.map(item => <li key={item.id}>{item.reason}
            <span className="text-muted"> · {item.releasedAt ? `Liberada em ${formatDate(item.releasedAt)}` : 'Vigente'}</span></li>)}</ul></div>}
        <div><h4 className="mb-2 font-semibold">Evidências</h4>
          {!detail.evidence.length ? <p className="text-sm text-muted">Nenhuma evidência registrada.</p> :
            <ul className="grid gap-2">{detail.evidence.map(item => <li className="rounded-lg border border-line p-3 text-sm" key={item.id}>
              <p>{item.detail}</p><p className="text-xs text-muted">
                {item.origin === 'dhcp' ? 'DHCP' : item.origin === 'inventory' ? 'Inventário' : 'Verificação de TI'} · {formatDate(item.seenAt)}
                {item.endedAt ? ' · Encerrada' : new Date(item.expiresAt).getTime() <= Date.now() ? ' · Expirada' : ''}
              </p>
              {canWrite && item.origin !== 'inventory' && !item.endedAt && <details className="mt-2">
                <summary className="link-button cursor-pointer">Retirar evidência</summary>
                <div className="mt-3"><SubmitForm submit="Confirmar retirada" action={async data => {
                  await ipApi(`/evidence/${item.id}/withdrawal`, 'POST', { note: value(data, 'note') })
                  onSaved()
                }}><Field label="Motivo da retirada" name="note" maxLength={350} required /></SubmitForm></div>
              </details>}
            </li>)}</ul>}
        </div>
      </div>}
  </section>
}
