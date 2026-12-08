import { useEffect, useState } from 'react'
import { ArrowDownUp, Boxes, ChevronLeft, ChevronRight, ClipboardList, Laptop, Search } from 'lucide-react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { formatDate, identityRequest } from '../identity/client'
import { AssetDrawer } from './AssetDrawer'
import { SectorEditor } from './SectorEditor'
import { IpMap } from '../ipam/IpMap'
import { communicationLabels, sectorLabel, states, type AssetList, type Sector } from './models'

export function AssetDashboard({ canWrite }: { canWrite: boolean }) {
  const [sector, setSector] = useState(() => new URLSearchParams(window.location.search).get('sector') ?? '')
  const [search, setSearch] = useState(() => new URLSearchParams(window.location.search).get('assetQuery') ?? '')
  const [sort, setSort] = useState(() => {
    const initial = new URLSearchParams(window.location.search).get('assetSort')
    return initial === 'ip' || initial === 'hostname' ? initial : 'code'
  })
  const [page, setPage] = useState(1)
  const [revision, setRevision] = useState(0)
  const [selected, setSelected] = useState<string>()
  const [sectors, setSectors] = useState<Sector[]>([])
  const [sectorError, setSectorError] = useState('')
  const [result, setResult] = useState<AssetList>()
  const [error, setError] = useState('')
  const refresh = () => setRevision(value => value + 1)

  useEffect(() => {
    let current = true
    identityRequest<Sector[]>('/sectors').then(items => {
      if (current) { setSectors(items); setSectorError('') }
    }).catch(failure => { if (current) setSectorError(failure.message) })
    return () => { current = false }
  }, [revision])

  useEffect(() => {
    let current = true
    const url = new URL(window.location.href)
    for (const [key, value] of Object.entries({ sector, assetQuery: search, assetSort: sort === 'code' ? '' : sort })) {
      if (value) url.searchParams.set(key, value)
      else url.searchParams.delete(key)
    }
    window.history.replaceState(null, '', url)
    const params = new URLSearchParams({ page: String(page), sort })
    if (sector) params.set('sectorId', sector)
    if (search) params.set('query', search)
    setResult(undefined)
    setError('')
    identityRequest<AssetList>(`/assets?${params}`).then(data => {
      if (current) setResult(data)
    }).catch(failure => { if (current) setError(failure.message) })
    return () => { current = false }
  }, [sector, search, page, sort, revision])

  return <>
    <div className="mb-6 flex flex-wrap items-start justify-between gap-4">
      <div><h1 className="text-3xl font-semibold">Patrimônios e inventário</h1>
        <p className="mt-2 text-sm text-muted">Cadastro, lotação por setor e últimas observações dos equipamentos.</p></div>
      <button className="secondary-button" onClick={refresh}>Atualizar</button>
    </div>
    <div className="mb-6 grid gap-4 sm:grid-cols-3" aria-live="polite" aria-busy={!result && !error}>
      {[
        { label: 'Patrimônios cadastrados', data: result?.total, icon: Boxes },
        { label: 'Ativos no cadastro', data: result?.active, icon: Laptop },
        { label: 'Com inventário', data: result?.observed, icon: ClipboardList },
      ].map(({ label, data, icon: Icon }) => <section className="identity-panel" key={label}>
        <Icon className="mb-3 text-accent" size={21} aria-hidden="true" />
        <h2 className="text-sm text-muted">{label}</h2>
        <p className="mt-2 text-3xl font-semibold tabular-nums">{data ?? '—'}</p>
      </section>)}
    </div>
    {sectorError && <p className="message-error mb-4" role="alert">{sectorError}</p>}
    <section className="identity-panel mb-5">
      <h2 className="mb-4 text-xl font-semibold">Equipamentos</h2>
      <div className="mb-4 flex flex-wrap gap-2" aria-label="Filtrar por setor">
        <button className="secondary-button" aria-pressed={!sector} onClick={() => { setSector(''); setPage(1) }}>Todos</button>
        {sectors.map(item => <button className="secondary-button" key={item.id} aria-pressed={item.id === sector}
          onClick={() => { setSector(item.id); setPage(1) }}>
          <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ background: item.color }} aria-hidden="true" />
          {sectorLabel(item)}{item.active ? '' : ' (inativo)'}
        </button>)}
      </div>
      <form className="mb-4 flex flex-wrap items-end gap-3" onSubmit={event => {
        event.preventDefault()
        setSearch(value(new FormData(event.currentTarget), 'query').trim())
        setPage(1)
      }}>
        <Field label="Buscar patrimônio, hostname ou IP" name="query" type="search" defaultValue={search} maxLength={120} />
        <button className="secondary-button"><Search size={16} aria-hidden="true" /> Buscar</button>
        <label className="field flex-1 sm:flex-none"><span className="flex items-center gap-1"><ArrowDownUp size={14} aria-hidden="true" /> Ordenar</span>
          <select value={sort} onChange={event => { setSort(event.target.value); setPage(1) }}>
            <option value="code">Patrimônio</option><option value="hostname">Hostname</option><option value="ip">Endereço IP</option>
          </select>
        </label>
      </form>
      {error ? <p className="message-error" role="alert">{error}</p> : !result ?
        <p role="status" className="text-muted">Carregando equipamentos…</p> : result.items.length === 0 ?
          <p className="text-muted">Nenhum patrimônio corresponde à consulta.</p> : <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-muted"><tr><th scope="col">Patrimônio</th><th scope="col">Hostname</th>
                <th scope="col">Setor</th><th scope="col">IP principal</th><th scope="col">Estado</th><th scope="col">Comunicação</th><th scope="col">Observação</th></tr></thead>
              <tbody>{result.items.map(item => <tr key={item.id} className="border-t border-line">
                <td><button className="link-button font-mono" onClick={() => setSelected(item.id)}>{item.code}</button></td>
                <td className={item.hostnameMismatch ? 'font-mono text-warning' : 'font-mono'}>
                  {item.hostname ?? '—'}{item.hostnameMismatch && <span className="ml-2 font-sans text-xs">Divergente</span>}</td>
                <td>{item.sector}</td><td className="font-mono">{item.address ?? '—'}</td>
                <td>{states[item.state]}</td><td>{communicationLabels[item.communication]}
                  {item.lastSeenAt && <p className="text-xs text-muted">{formatDate(item.lastSeenAt)}</p>}</td>
                <td>{item.observedAt ? formatDate(item.observedAt) : 'Sem observação'}</td>
              </tr>)}</tbody>
            </table>
          </div>}
      {result && (page > 1 || result.hasNext) && <nav aria-label="Páginas de patrimônios" className="mt-4 flex items-center gap-3">
        <button className="secondary-button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>
          <ChevronLeft size={16} aria-hidden="true" /> Anterior</button>
        <span>Página {page}</span>
        <button className="secondary-button" disabled={!result.hasNext} onClick={() => setPage(value => value + 1)}>
          Próxima <ChevronRight size={16} aria-hidden="true" /></button>
      </nav>}
    </section>
    {sector && <IpMap key={sector} sectorId={sector} canWrite={canWrite} />}
    {canWrite && <div className="grid items-start gap-4 lg:grid-cols-2">
      <details className="identity-panel">
        <summary className="cursor-pointer font-semibold">Cadastrar patrimônio</summary>
        <div className="mt-4">
          <SubmitForm submit="Cadastrar patrimônio" action={async data => {
            const item = await identityRequest<{ id: string }>('/assets', 'POST', { code: value(data, 'code'), sectorId: value(data, 'sectorId') })
            setSelected(item.id)
            refresh()
            return 'Patrimônio cadastrado.'
          }}>
            <Field label="Patrimônio" name="code" pattern="PC[0-9]{6}" placeholder="PC000001" maxLength={8} required />
            <div className="field">
              <label htmlFor="asset-initial-sector">Setor inicial</label>
              <select id="asset-initial-sector" name="sectorId" defaultValue="" required>
                <option value="">Selecione um setor ativo</option>
                {sectors.filter(item => item.active).map(item => <option key={item.id} value={item.id}>{sectorLabel(item)}</option>)}
              </select>
            </div>
          </SubmitForm>
        </div>
      </details>
      <SectorEditor sectors={sectors} onSaved={refresh} onDeleted={id => {
        if (sector === id) { setSector(''); setPage(1) }
        refresh()
      }} />
    </div>}
    {selected && <AssetDrawer key={selected} id={selected} sectors={sectors} canWrite={canWrite}
      onClose={() => setSelected(undefined)} onChanged={refresh} />}
  </>
}
