import { useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { GenerateForm, ScheduleForm } from './ReportForms'
import { ReportPresentation } from './ReportPresentation'
import { deliveryLabels, isoDate, ptTimestamp, reportsApi, templateLabels, useReport, type Delivery, type DeliveryDetail, type Page, type Report, type ReportDocument, type Schedule } from './model'

const tabs = { overview: 'Visão executiva', generate: 'Gerar relatório', schedule: 'Envios automáticos', deliveries: 'Histórico de envios' }
type Tab = keyof typeof tabs

export function ReportsPage({ canWrite }: { canWrite: boolean }) {
  const [tab, setTab] = useState<Tab>('overview')
  const [selected, setSelected] = useState<string>()
  const [revision, setRevision] = useState(0)
  const [archivePage, setArchivePage] = useState(1)
  const refresh = () => setRevision(value => value + 1)
  const history = useReport<Page<Report>>(tab === 'overview' ? `/runs?page=${archivePage}` : null, revision)
  const id = selected ?? history?.data?.items[0]?.id
  const content = useReport<{ report: Report; document: ReportDocument }>(tab === 'overview' && id ? `/runs/${id}` : null, revision)
  const schedule = useReport<Schedule>(tab === 'schedule' && canWrite ? '/schedule' : null, revision)

  return <>
    <h1 className="mb-6 text-3xl font-semibold">Relatórios e BI</h1>
    <nav className="mb-5 flex flex-wrap gap-2" aria-label="Áreas de relatórios">
      {(Object.entries(tabs) as [Tab, string][]).filter(([key]) => canWrite || key === 'overview' || key === 'generate')
        .map(([key, label]) => <button className="secondary-button" key={key} aria-current={tab === key ? 'page' : undefined}
          onClick={() => setTab(key)}>{label}</button>)}
    </nav>
    {tab === 'generate' && <GenerateForm canWrite={canWrite} onGenerated={report => {
      setSelected(report.id); setArchivePage(1); setTab('overview'); refresh()
    }} />}
    {tab === 'schedule' && (schedule?.error ? <p className="message-error" role="alert">{schedule.error}</p> :
      schedule?.data ? <ScheduleForm plan={schedule.data} refresh={refresh} /> : <p role="status">Carregando agenda…</p>)}
    {tab === 'deliveries' && <DeliveryHistory />}
    {tab === 'overview' && <>
      <section className="identity-panel mb-5">
        <h2 className="mb-3 text-xl font-semibold">Relatórios gerados</h2>
        {history?.error ? <p className="message-error" role="alert">{history.error}</p> : !history ? <p role="status">Carregando relatórios…</p> :
          !history.data?.items.length ? <p className="text-sm text-muted">Nenhum relatório gerado.</p> :
            <ul className="grid gap-2">{history.data.items.map(report => <li className="rounded border border-line p-3 text-sm" key={report.id}>
              <button className="link-button" aria-pressed={id === report.id} onClick={() => setSelected(report.id)}>
                {templateLabels[report.template]} · {isoDate(report.start)} a {isoDate(report.through)}
              </button>
              <span className="ml-2 text-muted">· {report.scheduledMonth ? 'Mensal automático' : 'Geração manual'}</span>
            </li>)}</ul>}
        {history?.data && (archivePage > 1 || history.data.hasNext) &&
          <Pager label="Páginas de relatórios" page={archivePage} next={history.data.hasNext} setPage={page => {
            setSelected(undefined); setArchivePage(page)
          }} />}
      </section>
      {content?.error && <p className="message-error" role="alert">{content.error}</p>}
      {id && !content && <p role="status">Carregando conteúdo…</p>}
      {content?.data && <>
        <ReportPresentation key={content.data.report.id} content={content.data.document} report={content.data.report} />
        {canWrite && <details className="identity-panel mt-5">
          <summary className="cursor-pointer font-semibold">Enviar relatório por e-mail</summary>
          <div className="mt-4"><SubmitForm key={content.data.report.id} submit="Autorizar envio" action={async data => {
            await reportsApi(`/runs/${content.data!.report.id}/deliveries`, 'POST', { note: value(data, 'note') })
            setTab('deliveries')
          }}>
            <p className="text-sm text-muted">O envio usa os destinatários cadastrados na agenda.</p>
            <Field label="Motivo do envio manual" name="note" maxLength={350} required />
          </SubmitForm></div>
        </details>}
      </>}
    </>}
  </>
}

function DeliveryHistory() {
  const [page, setPage] = useState(1)
  const [revision, setRevision] = useState(0)
  const [selected, setSelected] = useState<string>()
  const history = useReport<Page<Delivery>>(`/deliveries?page=${page}`, revision)
  const detail = useReport<DeliveryDetail>(selected ? `/deliveries/${selected}` : null, revision)
  const delivery = detail?.data?.delivery
  const refresh = () => setRevision(value => value + 1)
  return <>
    <section className="identity-panel mb-5">
      <div className="mb-4 flex justify-between gap-3">
        <h2 className="text-xl font-semibold">Histórico de envios</h2>
        <button className="secondary-button" onClick={refresh}>Atualizar histórico</button>
      </div>
      {history?.error ? <p className="message-error" role="alert">{history.error}</p> : !history?.data ?
        <p role="status">Consultando envios…</p> : !history.data.items.length ? <p className="text-sm text-muted">Nenhum envio registrado.</p> :
          <div className="overflow-x-auto"><table className="w-full text-left text-sm">
            <thead className="text-muted"><tr><th scope="col">Destinatário</th><th scope="col">Período</th><th scope="col">Resultado</th><th scope="col">Tentativas</th><th scope="col">Solicitado</th></tr></thead>
            <tbody>{history.data.items.map(item => <tr className="border-t border-line" key={item.id}>
              <td><button className="link-button" onClick={() => setSelected(item.id)}>{item.recipient}</button></td>
              <td>{isoDate(item.start)} a {isoDate(item.through)}</td><td>{deliveryLabels[item.state]}</td>
              <td>{item.attemptCount}</td><td>{ptTimestamp(item.requestedAt)}</td></tr>)}</tbody>
          </table></div>}
      {history?.data && (page > 1 || history.data.hasNext) &&
        <Pager label="Páginas de envios" page={page} next={history.data.hasNext} setPage={setPage} />}
    </section>
    {selected && <section className="identity-panel" aria-label="Tentativas de envio">
      <div className="mb-4 flex justify-between gap-3"><h3 className="text-lg font-semibold">{delivery?.recipient ?? 'Envio'}</h3>
        <button className="secondary-button" onClick={() => setSelected(undefined)}>Fechar detalhes</button></div>
      {detail?.error ? <p className="message-error" role="alert">{detail.error}</p> :
        !delivery ? <p role="status">Consultando tentativas…</p> : <div className="grid gap-4">
          <p className="text-sm">{deliveryLabels[delivery.state]}</p>
          <ol className="grid gap-2">{detail.data?.attempts.map(attempt => <li className="rounded-lg border border-line p-3 text-sm" key={attempt.id}>
            <p>{deliveryLabels[attempt.state]} · {ptTimestamp(attempt.startedAt)}</p>
            <p className="text-muted">{attempt.requestNote}</p>
            {attempt.detail && <p>{attempt.detail}</p>}
            {attempt.providerMessageId && <p className="break-all font-mono text-xs">{attempt.providerMessageId}</p>}
            {attempt.deliveryEvidence && <p>{attempt.deliveryEvidence}</p>}
          </li>)}</ol>
          {delivery.state === 'accepted' && <SubmitForm submit="Confirmar entrega" action={async data => {
            await reportsApi(`/deliveries/${delivery.id}/confirmation`, 'POST', { evidence: value(data, 'evidence') })
            refresh()
          }}><Field label="Evidência do provedor" name="evidence" maxLength={350} required /></SubmitForm>}
          {!['pending', 'processing', 'cancelled'].includes(delivery.state) && <SubmitForm key={delivery.id} submit="Autorizar reenvio" action={async data => {
            await reportsApi(`/deliveries/${delivery.id}/resend`, 'POST', { note: value(data, 'note'), confirmAmbiguous: data.has('confirm') })
            refresh()
          }}>
            <Field label="Justificativa do reenvio" name="note" maxLength={350} required />
            {['unknown', 'accepted', 'delivered'].includes(delivery.state) &&
              <label className="flex items-center gap-2 text-sm"><input type="checkbox" name="confirm" required /> Verifiquei a tentativa anterior e autorizo o possível envio em duplicidade</label>}
          </SubmitForm>}
        </div>}
    </section>}
  </>
}

function Pager({ page, next, setPage, label }: { page: number; next: boolean; setPage: (value: number) => void; label: string }) {
  return <nav aria-label={label} className="mt-4 flex gap-2">
    <button className="secondary-button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Anterior</button>
    <button className="secondary-button" disabled={!next} onClick={() => setPage(page + 1)}>Próxima</button>
  </nav>
}
