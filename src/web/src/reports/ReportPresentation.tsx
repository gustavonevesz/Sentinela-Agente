import { useState } from 'react'
import { Download } from 'lucide-react'
import { formatLabels, isoDate, ptTimestamp, type Report, type ReportDocument } from './model'

export function ReportPresentation({ content, report }: { content: ReportDocument; report?: Report }) {
  const [selected, setSelected] = useState('')
  const summary = content.blocks.find(item => item.key === 'summary')
  const metrics = summary?.rows.filter((_, index) => [0, 1, 3, 8].includes(index)) ?? []
  const blocks = selected ? content.blocks.filter(item => item.key === selected) : content.blocks
  return <section className="identity-panel" aria-label="Conteúdo do relatório">
    <div className="mb-5 flex flex-wrap items-start justify-between gap-3">
      <div><h2 className="text-xl font-semibold">{content.title}</h2>
        <p className="mt-1 text-sm text-muted">{isoDate(content.from)} a {isoDate(content.through)} · {content.timezone}</p>
        <p className="text-xs text-muted">Gerado em {ptTimestamp(content.generatedAt)}</p></div>
      {report && <div className="flex gap-2">
        {report.formats.map(format => <a className="secondary-button" key={format} href={`/api/v1/reports/runs/${report.id}/files/${format}`}>
          <Download size={16} aria-hidden="true" /> {formatLabels[format]}
        </a>)}
      </div>}
    </div>
    {!!metrics.length && <dl className="mb-5 grid gap-3 sm:grid-cols-2 lg:grid-cols-4" aria-label="Indicadores executivos">
      {metrics.map(row => <div key={row[0]} className="rounded-lg border border-line p-3">
        <dt className="text-sm text-muted">{row[0]}</dt>
        <dd className="mt-1 text-2xl font-semibold tabular-nums">{row[1]}{row[0].endsWith('(%)') && row[1] !== '—' ? '%' : ''}</dd>
      </div>)}
    </dl>}
    <details className="mb-4 rounded-lg border border-line p-3">
      <summary className="cursor-pointer text-sm font-semibold">Cobertura dos dados</summary>
      <ul className="mt-2 grid gap-1 text-sm text-muted">{content.notes.map(note => <li key={note}>{note}</li>)}</ul>
    </details>
    <div className="field mb-5 w-fit">
      <label htmlFor="report-section">Seção</label><select id="report-section" value={selected} onChange={event => setSelected(event.target.value)}>
        <option value="">Todas</option>{content.blocks.map(item => <option value={item.key} key={item.key}>{item.title}</option>)}
      </select>
    </div>
    <div className="grid gap-6">
      {blocks.map(item => <section key={item.key}>
        <h3 className="mb-2 font-semibold">{item.title}</h3>
        {item.key === 'conflict-timeline' && <Bars rows={item.rows} column={1} label="Conflitos abertos por período" />}
        {item.key === 'availability' && item.rows.length > 0 &&
          <Bars rows={item.rows.slice(0, 10)} column={3} label="Sem comunicação por setor (até 10 setores)" />}
        {item.rows.length === 0 ? <p className="text-sm text-muted">Sem registros para o recorte.</p> :
          <div className="overflow-x-auto"><table className="w-full text-left text-sm">
            <thead className="text-muted"><tr>{item.columns.map(column => <th scope="col" key={column}>{column}</th>)}</tr></thead>
            <tbody>{item.rows.map((row, index) => <tr className="border-t border-line" key={index}>
              {row.map((value, column) => <td key={column}><p className="max-w-md whitespace-normal">{value}</p></td>)}</tr>)}</tbody>
          </table></div>}
        {item.truncated && <p className="mt-2 text-sm text-warning">Exibição limitada aos primeiros registros do modelo.</p>}
      </section>)}
    </div>
  </section>
}

function Bars({ rows, column, label }: { rows: string[][]; column: number; label: string }) {
  const scale = Math.max(1, ...rows.map(row => Number(row[column]) || 0))
  return <figure className="mb-4" aria-label={label}>
    <figcaption className="mb-2 text-sm text-muted">{label}</figcaption>
    <div className="flex h-28 items-end gap-1 overflow-x-auto" aria-hidden="true">
      {rows.map(row => <div key={row[0]} className="flex h-full min-w-3 flex-1 items-end" title={`${row[0]} · ${row[column]}`}>
        <div className="w-full rounded-t bg-accent" style={{ height: `${Number(row[column]) / scale * 100}%` }} />
      </div>)}
    </div>
  </figure>
}
