import { useRef, useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { ReportPresentation } from './ReportPresentation'
import { defaultSections, formatLabels, reportsApi, sectionLabels, templateLabels, type Report, type ReportDocument, type Schedule } from './model'

function localToday() {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Sao_Paulo',
    year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date())
  return ['year', 'month', 'day'].map(type => parts.find(part => part.type === type)?.value).join('-')
}

export function GenerateForm({ canWrite, onGenerated }: { canWrite: boolean; onGenerated: (report: Report) => void }) {
  const [period, setPeriod] = useState('monthly')
  const [action, setAction] = useState('preview')
  const [preview, setPreview] = useState<ReportDocument>()
  const attempt = useRef<{ key: string; id: string } | null>(null)
  const today = localToday()
  return <>
    <section className="identity-panel mb-5">
      <h2 className="mb-4 text-xl font-semibold">Gerar relatório</h2>
      <SubmitForm submit={action === 'preview' ? 'Pré-visualizar' : 'Gerar arquivos'} action={async data => {
        const start = period === 'monthly' ? `${value(data, 'month')}-01` : period === 'yearly' ? `${value(data, 'year')}-01-01` : value(data, 'start')
        const filter = { period, start, end: period === 'custom' ? value(data, 'end') : null,
          template: value(data, 'template'), sections: data.getAll('sections').map(String) }
        if (action === 'preview') {
          setPreview(await reportsApi<ReportDocument>('/preview', 'POST', filter))
          return
        }
        const formats = data.getAll('formats').map(String)
        const key = JSON.stringify({ filter, formats })
        if (attempt.current?.key !== key) attempt.current = { key, id: crypto.randomUUID() }
        const report = await reportsApi<Report>('/runs', 'POST', { id: attempt.current.id, filter, formats })
        attempt.current = null
        onGenerated(report)
      }}>
        <label className="field">Período<select value={period} onChange={event => setPeriod(event.target.value)}>
          <option value="monthly">Mensal</option><option value="yearly">Anual</option><option value="custom">Personalizado</option>
        </select></label>
        {period === 'monthly' && <Field label="Mês de referência" type="month" name="month" defaultValue={today.slice(0, 7)} required />}
        {period === 'yearly' && <Field label="Ano de referência" type="number" name="year" defaultValue={Number(today.slice(0, 4))} min={2000} max={2100} required />}
        {period === 'custom' && <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Data inicial" type="date" name="start" defaultValue={today} required />
          <Field label="Data final inclusiva" type="date" name="end" defaultValue={today} required />
        </div>}
        <Selections />
        {canWrite && <label className="field">Ação<select value={action} onChange={event => setAction(event.target.value)}>
          <option value="preview">Pré-visualização</option><option value="generate">Gerar arquivos selecionados</option>
        </select></label>}
      </SubmitForm>
    </section>
    {preview && <ReportPresentation content={preview} />}
  </>
}

export function ScheduleForm({ plan, refresh }: { plan: Schedule; refresh: () => void }) {
  const [action, setAction] = useState('save')
  const [preview, setPreview] = useState<ReportDocument>()
  return <section className="identity-panel">
    <h2 className="mb-4 text-xl font-semibold">Envios automáticos</h2>
    <p className="mb-4 text-sm text-muted">O envio considera o mês civil anterior completo no fuso America/Sao_Paulo.</p>
    <SubmitForm key={plan.version} submit={action === 'save' ? 'Salvar agenda' : 'Pré-visualizar envio'} action={async data => {
      const template = value(data, 'template')
      const sections = data.getAll('sections').map(String)
      if (action === 'preview') {
        const date = new Date(localToday().slice(0, 7) + '-01T00:00:00Z')
        date.setUTCMonth(date.getUTCMonth() - 1)
        setPreview(await reportsApi<ReportDocument>('/preview', 'POST', {
          period: 'monthly', start: date.toISOString().slice(0, 10), template, sections,
        }))
        return
      }
      await reportsApi('/schedule', 'PUT', {
        enabled: data.has('enabled'), day: Number(value(data, 'day')), time: `${value(data, 'time')}:00`, primary: value(data, 'primary').trim() || null,
        additional: value(data, 'additional').split(/[,;\n]/).map(item => item.trim()).filter(Boolean),
        template, sections, formats: data.getAll('formats').map(String),
        expectedVersion: plan.version,
      })
      refresh()
      setPreview(undefined)
      return 'Agenda atualizada.'
    }}>
      <label className="flex items-center gap-2 text-sm"><input name="enabled" type="checkbox" defaultChecked={plan.enabled} /> Ativar envio mensal</label>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Dia do mês" type="number" name="day" min={1} max={31} defaultValue={plan.day} required />
        <Field label="Horário em São Paulo" type="time" name="time" defaultValue={plan.time.slice(0, 5)} required />
      </div>
      <Field label="E-mail do destinatário principal" type="email" name="primary" defaultValue={plan.primary ?? ''} maxLength={254} />
      <label className="field">Destinatários adicionais, separados por vírgula ou linha
        <textarea name="additional" className="min-h-20 rounded-lg border border-line bg-base px-3 py-2.5" maxLength={5100}
          defaultValue={plan.additional.join('\n')} /></label>
      <Selections plan={plan} />
      <label className="field">Ação<select value={action} onChange={event => setAction(event.target.value)}>
        <option value="save">Salvar configuração</option><option value="preview">Pré-visualizar mês anterior</option>
      </select></label>
    </SubmitForm>
    {plan.enabled && plan.nextMonth && <p className="mt-5 text-sm text-muted">Próximo mês de envio {plan.nextMonth.slice(0, 7)}.</p>}
    {preview && <div className="mt-5"><ReportPresentation content={preview} /></div>}
  </section>
}

function Selections({ plan }: { plan?: Schedule }) {
  return <>
    <label className="field">Modelo<select name="template" defaultValue={plan?.template ?? 'executive'}>
      {Object.entries(templateLabels).map(([id, title]) => <option value={id} key={id}>{title}</option>)}
    </select></label>
    <fieldset className="rounded-lg border border-line p-3">
      <legend className="px-1 text-sm">Conteúdo</legend>
      <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
        {Object.entries(sectionLabels).map(([id, title]) => <label className="flex items-center gap-2 text-sm" key={id}>
          <input name="sections" type="checkbox" value={id} defaultChecked={(plan?.sections ?? defaultSections).includes(id)} /> {title}
        </label>)}
      </div>
    </fieldset>
    <fieldset className="rounded-lg border border-line p-3">
      <legend className="px-1 text-sm">Formatos de arquivo</legend>
      <div className="flex gap-4">{Object.entries(formatLabels).map(([id, title]) =>
        <label className="flex items-center gap-2 text-sm" key={id}>
          <input name="formats" type="checkbox" value={id} defaultChecked={plan ? plan.formats.includes(id as 'pdf' | 'xlsx') : true} /> {title}
        </label>)}</div>
    </fieldset>
  </>
}
