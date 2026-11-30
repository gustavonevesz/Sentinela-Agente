import { useRef, useState } from 'react'
import { CalendarClock, Gauge, Zap } from 'lucide-react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { energyApi, classifications, exceptionKinds, modeLabels, useEnergy, type Configuration, type Decision, type Mode, type Page, type Run, type RunDetail } from './model'
import { EnergySettings } from './EnergySettings'

const status: Record<Decision['status'], string> = {
  planned: 'Programação simulada', blocked: 'Impedido', deferred: 'Adiado', excluded: 'Excluído', unknown: 'Sem confirmação',
}
const number = (value: number, digits = 2) => new Intl.NumberFormat('pt-BR', { maximumFractionDigits: digits }).format(value)
const day = (date: string) => date.split('-').reverse().join('/')
const local = (stamp: string) => new Intl.DateTimeFormat('pt-BR', { timeZone: 'America/Sao_Paulo',
  day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }).format(new Date(stamp))

export function EnergyPage({ canWrite }: { canWrite: boolean }) {
  const [date, setDate] = useState('')
  const [mode, setMode] = useState<Mode>('simulation')
  const [run, setRun] = useState<string>()
  const [runPage, setRunPage] = useState(1)
  const [assetPage, setAssetPage] = useState(1)
  const [revision, setRevision] = useState(0)
  const request = useRef<{ key: string; id: string } | null>(null)
  const refresh = () => setRevision(value => value + 1)
  const configRead = useEnergy<Configuration>(`/configuration${date ? `?date=${date}` : ''}`, revision)
  const config = configRead?.data
  const selectedDate = date || config?.date || ''
  const history = useEnergy<Page<Run>>(`/runs?page=${runPage}`, revision)
  const activeRun = run ?? history?.data?.items[0]?.id
  const detail = useEnergy<RunDetail>(activeRun ? `/runs/${activeRun}?page=${assetPage}` : null)
  const summary = detail?.data?.summary

  return <>
    <header className="mb-6 flex flex-wrap items-center justify-between gap-4">
      <div><h1 className="text-3xl font-semibold">Sentinela Energy</h1>
        <p className="mt-2 text-sm text-muted">Planejamento, avaliação e estimativas de consumo.</p></div>
      <button className="secondary-button" onClick={refresh}>Atualizar</button>
    </header>
    {configRead?.error && <p className="message-error mb-4" role="alert">{configRead.error}</p>}
    <div className="mb-5 grid gap-4 sm:grid-cols-3">
      {[
        { name: 'Programados em simulação', value: summary?.scheduled, icon: CalendarClock },
        { name: 'Energia estimada', value: summary ? `${number(summary.estimatedKwh, 4)} kWh` : undefined, icon: Zap },
        { name: 'Economia estimada', value: summary ? new Intl.NumberFormat('pt-BR', { style: 'currency', currency: summary.currency }).format(summary.estimatedSavings) : undefined, icon: Gauge },
      ].map(({ name, value, icon: Icon }) => <section className="identity-panel" key={name}>
        <Icon className="mb-3 text-accent" size={21} aria-hidden="true" /><h2 className="text-sm text-muted">{name}</h2>
        <p className="mt-2 text-2xl font-semibold tabular-nums">{value ?? '—'}</p>
      </section>)}
    </div>
    <section className="identity-panel mb-5">
      <h2 className="mb-3 text-xl font-semibold">Data de referência</h2>
      <div className="max-w-xs"><Field label="Data para calendário e avaliação" type="date" value={selectedDate}
        min="2000-01-01" max="2100-12-31" onChange={event => setDate(event.target.value)} /></div>
      <p className="mb-4 mt-2 text-sm text-muted">Horário de referência {config?.defaultCutoff ?? '22:00'} · {config?.timezone ?? 'America/Sao_Paulo'}</p>
      {canWrite && selectedDate && <SubmitForm submit="Executar análise" action={async data => {
        const assumeRunningAndClear = mode === 'simulation' && data.has('assume')
        const key = JSON.stringify({ selectedDate, mode, assumeRunningAndClear })
        if (request.current?.key !== key) request.current = { key, id: crypto.randomUUID() }
        const saved = await energyApi<Run>('/runs', 'POST', { id: request.current.id, date: selectedDate, mode, assumeRunningAndClear })
        request.current = null
        setRun(saved.id); setAssetPage(1); setRunPage(1); refresh()
        return 'Análise registrada.'
      }}>
        <label className="field max-w-xs">Modalidade<select value={mode} onChange={event => setMode(event.target.value as Mode)}>
          <option value="simulation">Simulação</option><option value="evaluation">Avaliação com sinais de contato</option>
        </select></label>
        {mode === 'simulation' && <label className="flex items-start gap-2 text-sm">
          <input name="assume" type="checkbox" /> Assumir equipamentos elegíveis ligados e sem impedimentos de trabalho
        </label>}
      </SubmitForm>}
    </section>
    {canWrite && config && <EnergySettings config={config} revision={revision} onSaved={refresh} />}
    <section className="identity-panel mb-5">
      <h2 className="mb-3 text-xl font-semibold">Histórico de análises</h2>
      {history?.error ? <p className="message-error" role="alert">{history.error}</p> : !history ? <p role="status">Carregando histórico…</p> :
        !history.data?.items.length ? <p className="text-sm text-muted">Nenhuma análise registrada.</p> :
          <ul className="grid gap-2">{history.data.items.map(item => <li className="flex flex-wrap items-center gap-3 rounded border border-line p-3 text-sm" key={item.id}>
            <button className="link-button" aria-pressed={activeRun === item.id} onClick={() => { setRun(item.id); setAssetPage(1) }}>
              {modeLabels[item.mode]} · {day(item.date)}
            </button><span className="text-muted">Registrada em {local(item.createdAt)}</span></li>)}</ul>}
      {!!history?.data && (runPage > 1 || history.data.hasNext) && <Pagination page={runPage} next={history.data.hasNext} onPage={setRunPage} label="Páginas de análises" />}
    </section>
    {activeRun && <section className="identity-panel" aria-label="Resultados da análise">
      <h2 className="mb-3 text-xl font-semibold">Resultados</h2>
      {detail?.error ? <p className="message-error" role="alert">{detail.error}</p> : !detail?.data ?
        <p role="status">Carregando resultados…</p> : <>
          <p className="mb-2 text-sm">{modeLabels[detail.data.run.mode]} · {day(detail.data.run.date)}</p>
          {summary && <p className="mb-4 flex flex-wrap gap-x-4 gap-y-2 text-sm text-muted">
            <span>{summary.executed} desligamentos executados</span><span>{summary.eligible} elegíveis pela classificação</span>
            <span>{summary.excluded} excluídos</span><span>{summary.blocked} impedidos</span><span>{summary.deferred} adiados</span>
            <span>{summary.unknown} sem confirmação</span><span>{number(summary.estimatedHours)} h estimadas</span>
          </p>}
          {!detail.data.items.length ? <p className="text-sm text-muted">Nenhum patrimônio encontrado.</p> :
            <div className="overflow-x-auto"><table className="w-full text-left text-sm">
              <thead className="text-muted"><tr><th scope="col">Patrimônio</th><th scope="col">Decisão</th><th scope="col">Motivo</th>
                <th scope="col">Horário e aviso</th><th scope="col">Energia estimada</th></tr></thead>
              <tbody>{detail.data.items.map(row => <tr className="border-t border-line" key={row.assetId}>
                <td><code>{row.code}</code><p className="text-xs text-muted">{row.sector}</p></td>
                <td>{status[row.status]}</td><td><p className="max-w-xs whitespace-normal">{reasonLabel(row.reason)}</p></td>
                <td>{row.scheduledAt ? local(row.scheduledAt) : '—'}
                  {row.noticeAt && <p className="text-xs text-muted">Aviso previsto {local(row.noticeAt)}</p>}
                  {row.deferredUntil && <p className="text-xs text-muted">Adiamento até {local(row.deferredUntil)}</p>}</td>
                <td>{number(row.energyKwh, 4)} kWh</td>
              </tr>)}</tbody>
            </table></div>}
          {(assetPage > 1 || detail.data.hasNext) && <Pagination page={assetPage} next={detail.data.hasNext} onPage={setAssetPage} label="Páginas de resultados" />}
        </>}
    </section>}
  </>
}

function Pagination({ page, next, onPage, label }: { page: number; next: boolean; onPage: (page: number) => void; label: string }) {
  return <nav className="mt-4 flex gap-2" aria-label={label}>
    <button className="secondary-button" disabled={page <= 1} onClick={() => onPage(page - 1)}>Anterior</button>
    <button className="secondary-button" disabled={!next} onClick={() => onPage(page + 1)}>Próxima</button>
  </nav>
}

function reasonLabel(reason: string) {
  const separator = reason.indexOf(':')
  const reasonCode = separator < 0 ? reason : reason.slice(0, separator)
  const detail = separator < 0 ? '' : reason.slice(separator + 1)
  if (reasonCode === 'classification') return classifications[detail] ?? detail
  const labels: Record<string, string> = {
    'inactive-or-maintenance': 'Patrimônio ou setor inativo ou em manutenção',
    'policy-absent': 'Sem política aplicável', 'policy-disabled': 'Política desabilitada', 'evaluation-disabled': 'Avaliação desabilitada nesta política',
    calendar: 'Calendário', 'day-not-scheduled': 'Dia da semana fora da política', 'local-time-unavailable': 'Horário local indisponível',
    'normally-off': 'Já estaria desligado no cenário de referência', 'scenario-unavailable': 'Sem premissa de funcionamento',
    'simulated-eligible': 'Elegível no cenário simulado', 'baseline-unavailable': 'Referência de consumo insuficiente',
    'outside-evaluation-window': 'Fora da janela de avaliação', 'no-recent-contact': 'Sem contato recente',
    'workload-unverified': 'Contato recente com contexto de trabalho não verificado', ...exceptionKinds,
  }
  return labels[reasonCode] && detail ? `${labels[reasonCode]} · ${detail}` : labels[reasonCode] || reason
}
