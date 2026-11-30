import { useEffect, useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { identityRequest } from '../identity/client'
import { sectorLabel, type AssetList, type Sector } from '../assets/models'
import { baselines, classifications, energyApi, exceptionKinds, useEnergy, type Configuration, type Profile } from './model'

type Target = { id: string; code: string }

export function EnergySettings({ config, revision, onSaved }: { config: Configuration; revision: number; onSaved: () => void }) {
  const [sectors, setSectors] = useState<Sector[]>([])
  const [sectorError, setSectorError] = useState('')
  const [asset, setAsset] = useState<Target>()
  useEffect(() => {
    let current = true
    identityRequest<Sector[]>('/sectors').then(items => { if (current) setSectors(items) })
      .catch(error => { if (current) setSectorError(error.message) })
    return () => { current = false }
  }, [])
  return <div className="mb-5 grid gap-4 lg:grid-cols-2">
    <div className="grid content-start gap-4">
      <PolicyEditor config={config} sectors={sectors} asset={asset} onSaved={onSaved} />
      <CategoryEditor config={config} onSaved={onSaved} />
      <CalendarEditor config={config} sectors={sectors} onSaved={onSaved} />
    </div>
    <div className="grid content-start gap-4">
      <details className="identity-panel">
        <summary className="cursor-pointer font-semibold">Equipamento e criticidade</summary>
        <div className="mt-4 grid gap-4">
          <SubmitForm submit="Carregar patrimônio" action={async data => {
            const code = value(data, 'code').trim()
            const result = await identityRequest<AssetList>(`/assets?query=${encodeURIComponent(code)}`)
            const found = result.items.find(item => item.code === code)
            if (!found) throw new Error('Patrimônio não encontrado.')
            setAsset({ id: found.id, code: found.code })
          }}>
            <Field label="Código do patrimônio" name="code" maxLength={8} pattern="PC[0-9]{6}" required />
          </SubmitForm>
          {asset && <ProfileEditor key={asset.id} asset={asset} config={config} revision={revision} onSaved={onSaved} />}
        </div>
      </details>
      {asset && <ExceptionEditor key={asset.id} asset={asset} config={config} onSaved={onSaved} />}
      {sectorError && <p className="message-error" role="alert">{sectorError}</p>}
    </div>
  </div>
}

const weekdays = ['Dom', 'Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb']
function PolicyEditor({ config, sectors, asset, onSaved }: {
  config: Configuration; sectors: Sector[]; asset?: Target; onSaved: () => void
}) {
  const [scope, setScope] = useState('global')
  const [sector, setSector] = useState('')
  const target = scope === 'asset' ? asset?.id : scope === 'sector' ? sector : undefined
  const policy = config.policies.find(item => item.scope === scope && (scope === 'global' || item.target === target))
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Políticas e horários</summary>
    <div className="mt-4 grid gap-3">
      <label className="field">Escopo da política<select value={scope} onChange={event => setScope(event.target.value)}>
        <option value="global">Todos os equipamentos</option><option value="sector">Setor</option><option value="asset">Patrimônio</option>
      </select></label>
      {scope === 'sector' && <SectorPicker sectors={sectors} selected={sector} onSelected={setSector} label="Setor da política" first="Selecione um setor" />}
      {scope === 'asset' && <p className="text-sm text-muted">{asset ? asset.code : 'Carregue um patrimônio em Equipamento e criticidade.'}</p>}
      {(scope === 'global' || target) && <SubmitForm key={`${scope}:${target}:${policy?.version}`} submit="Salvar política" action={async data => {
        await energyApi('/policies', 'PUT', { scope, target: target || null, mode: value(data, 'mode'), enabled: data.has('enabled'),
          cutoff: `${value(data, 'cutoff')}:00`, days: data.getAll('weekdays').map(Number), noticeMinutes: Number(value(data, 'notice')),
          baselineMinutes: Number(value(data, 'minutes')), tariff: Number(value(data, 'tariff')), expectedVersion: policy?.version })
        onSaved()
        return 'Política salva.'
      }}>
        <p className="text-sm text-muted">{policy?.enabled ? 'Política habilitada para análise' : 'Política desabilitada ou ainda sem configuração'}</p>
        <label className="field">Modalidade da política<select name="mode" defaultValue={policy?.mode ?? 'simulation'}>
          <option value="simulation">Simulação</option><option value="evaluation">Simulação e avaliação</option>
        </select></label>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Horário de referência" name="cutoff" type="time" defaultValue={policy?.cutoff.slice(0, 5) ?? config.defaultCutoff} required />
          <Field label="Minutos de aviso prévio" name="notice" type="number" min={5} max={120} defaultValue={policy?.noticeMinutes ?? 15} required />
          <Field label="Minutos de funcionamento evitável" name="minutes" type="number" min={0} max={1440} defaultValue={policy?.baselineMinutes ?? 0} required />
          <Field label="Tarifa em R$ por kWh" name="tariff" type="number" step="0.0001" min={0} max={1000} defaultValue={policy?.tariff ?? 0} required />
        </div>
        <fieldset className="rounded-lg border border-line p-3">
          <legend className="px-1 text-sm">Dias da semana</legend>
          <div className="flex flex-wrap gap-2">{weekdays.map((label, day) => <label className="flex items-center gap-1 text-sm" key={label}>
            <input name="weekdays" type="checkbox" value={day} defaultChecked={policy ? !!(policy.days & (1 << day)) : day >= 1 && day <= 5} /> {label}
          </label>)}</div>
        </fieldset>
        <label className="flex items-center gap-2 text-sm"><input name="enabled" type="checkbox" defaultChecked={policy?.enabled ?? false} /> Habilitar política para análise</label>
      </SubmitForm>}
    </div>
  </details>
}

function CategoryEditor({ config, onSaved }: { config: Configuration; onSaved: () => void }) {
  const [categoryId, setCategory] = useState('')
  const category = config.categories.find(item => item.id === categoryId)
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Potência por categoria</summary>
    <div className="mt-4 grid gap-3">
      <label className="field">Categoria<select value={categoryId} onChange={event => setCategory(event.target.value)}>
        <option value="">Nova categoria</option>
        {config.categories.map(item => <option value={item.id} key={item.id}>{item.name} · {item.watts} W</option>)}
      </select></label>
      <SubmitForm key={category?.version ?? 'new'} submit="Salvar categoria" action={async data => {
        const saved = await energyApi<{ id: string }>('/categories', 'PUT', { id: category?.id, name: value(data, 'name'),
          watts: Number(value(data, 'watts')), expectedVersion: category?.version })
        setCategory(saved.id)
        onSaved()
        return 'Categoria salva.'
      }}>
        <Field label="Nome da categoria" name="name" defaultValue={category?.name} maxLength={100} required />
        <Field label="Potência estimada em watts" name="watts" type="number" min="0.01" max={10000} step="0.01" defaultValue={category?.watts} required />
      </SubmitForm>
    </div>
  </details>
}

function ProfileEditor({ asset, config, revision, onSaved }: {
  asset: Target; config: Configuration; revision: number; onSaved: () => void
}) {
  const resource = useEnergy<Profile>(`/profiles/${asset.id}`, revision)
  const profile = resource?.data
  return <section className="rounded-lg border border-line p-3" aria-label="Classificação energética">
    <h3 className="mb-3 font-mono font-semibold">{asset.code}</h3>
    {resource?.error ? <p className="message-error" role="alert">{resource.error}</p> :
      !profile ? <p role="status">Carregando perfil…</p> :
        <ProfileForm key={profile.version ?? 'new'} asset={asset} profile={profile} config={config} onSaved={onSaved} />}
  </section>
}

function ProfileForm({ asset, profile, config, onSaved }: {
  asset: Target; profile: Profile; config: Configuration; onSaved: () => void
}) {
  const [classification, setClassification] = useState(profile.classification)
  return <SubmitForm submit="Salvar classificação" action={async data => {
    await energyApi(`/profiles/${asset.id}`, 'PUT', { classification, categoryId: classification === 'standard' ? value(data, 'category') : null,
      baseline: value(data, 'baseline'), note: value(data, 'note'), expectedVersion: profile.version })
    onSaved()
  }}>
    <label className="field">Classificação<select value={classification} onChange={event => setClassification(event.target.value)}>
      {Object.entries(classifications).map(([key, label]) => <option value={key} key={key}>{label}</option>)}
    </select></label>
    {classification === 'standard' && <label className="field">Categoria de potência<select name="category" defaultValue={profile.categoryId ?? ''} required>
      <option value="">Selecione</option>
      {config.categories.map(item => <option value={item.id} key={item.id}>{item.name}</option>)}
    </select></label>}
    <label className="field">Funcionamento de referência<select name="baseline" defaultValue={profile.baseline}>
      {Object.entries(baselines).map(([key, label]) => <option value={key} key={key}>{label}</option>)}
    </select></label>
    <Field label="Justificativa da classificação" name="note" defaultValue={profile.note} maxLength={350} required />
  </SubmitForm>
}

function CalendarEditor({ config, sectors, onSaved }: { config: Configuration; sectors: Sector[]; onSaved: () => void }) {
  const [sector, setSector] = useState('')
  const entry = config.calendar.find(item => (item.sectorId ?? '') === sector)
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Calendário corporativo</summary>
    <div className="mt-4 grid gap-3">
      <SectorPicker sectors={sectors} selected={sector} onSelected={setSector} label="Escopo do calendário" first="Global" />
      <SubmitForm key={`${sector}:${entry?.version}`} submit="Salvar dia no calendário" action={async data => {
        await energyApi('/calendar', 'PUT', { date: config.date, sectorId: sector || null, closed: data.has('closed'),
          reason: value(data, 'reason'), expectedVersion: entry?.version })
        onSaved()
        return 'Calendário atualizado.'
      }}>
        <label className="flex items-center gap-2 text-sm"><input name="closed" type="checkbox" defaultChecked={entry?.closed ?? true} /> Bloquear programação nesta data</label>
        <Field label="Motivo, feriado ou evento" name="reason" defaultValue={entry?.reason} maxLength={350} required />
      </SubmitForm>
    </div>
  </details>
}

function ExceptionEditor({ asset, config, onSaved }: { asset: Target; config: Configuration; onSaved: () => void }) {
  const item = config.exceptions.find(entry => entry.assetId === asset.id)
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Exceção de {asset.code}</summary>
    <div className="mt-4"><ExceptionForm key={item?.version ?? 'new'} asset={asset} config={config} onSaved={onSaved} /></div>
  </details>
}

function ExceptionForm({ asset, config, onSaved }: { asset: Target; config: Configuration; onSaved: () => void }) {
  const item = config.exceptions.find(entry => entry.assetId === asset.id)
  const [kind, setKind] = useState(item?.kind ?? 'exclude')
  return <SubmitForm submit="Salvar exceção" action={async data => {
    await energyApi('/exceptions', 'PUT', { assetId: asset.id, date: config.date, kind,
      delayMinutes: kind === 'defer' ? Number(value(data, 'delay')) : null,
      reason: value(data, 'reason'), expectedVersion: item?.version })
    onSaved()
    return 'Exceção salva.'
  }}>
    <label className="field">Exceção<select value={kind} onChange={event => setKind(event.target.value)}>
      {Object.entries(exceptionKinds).map(([key, label]) => <option value={key} key={key}>{label}</option>)}
    </select></label>
    {kind === 'defer' && <Field label="Minutos de adiamento" name="delay" min={5} max={720} type="number" defaultValue={item?.delayMinutes} required />}
    <Field label="Motivo da exceção" name="reason" defaultValue={item?.reason} maxLength={350} required />
  </SubmitForm>
}

function SectorPicker({ sectors, selected, onSelected, label, first }: {
  sectors: Sector[]; selected: string; onSelected: (id: string) => void; label: string; first: string
}) {
  return <label className="field">{label}<select value={selected} onChange={event => onSelected(event.target.value)}>
    <option value="">{first}</option>
    {sectors.map(sector => <option value={sector.id} key={sector.id}>{sectorLabel(sector)}</option>)}
  </select></label>
}
