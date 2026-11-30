import { useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { identityRequest } from '../identity/client'
import { sectorLabel, type Sector } from './models'

export function SectorEditor({ sectors, onSaved }: { sectors: Sector[]; onSaved: () => void }) {
  const [id, setId] = useState('')
  const sector = sectors.find(item => item.id === id)
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Gerenciar setores</summary>
    <label className="field mt-4">Setor
      <select value={id} onChange={event => setId(event.target.value)}>
        <option value="">Novo setor</option>
        {sectors.map(item => <option key={item.id} value={item.id}>
          {sectorLabel(item)}{item.active ? '' : ' (inativo)'}
        </option>)}
      </select>
    </label>
    <div className="mt-4">
      <SubmitForm key={sector?.id ?? 'new'} submit={sector ? 'Salvar setor' : 'Criar setor'} action={async data => {
        const saved = await identityRequest<Sector>(sector ? `/sectors/${sector.id}` : '/sectors', sector ? 'PATCH' : 'POST', {
          name: value(data, 'name'), floor: value(data, 'floor').trim() || null, color: value(data, 'color'),
          active: sector ? data.has('active') : undefined, expectedVersion: sector?.version,
        })
        setId(saved.id)
        onSaved()
        return 'Setor salvo.'
      }}>
        <div className="grid gap-4 sm:grid-cols-3">
          <Field label="Nome do setor" name="name" defaultValue={sector?.name} maxLength={120} required />
          <Field label="Andar" name="floor" defaultValue={sector?.floor ?? ''} maxLength={40} />
          <Field label="Cor" name="color" type="color" defaultValue={sector?.color ?? '#2684FF'} required />
        </div>
        {sector && <label className="flex items-center gap-2">
          <input name="active" type="checkbox" defaultChecked={sector.active} /> Setor ativo
        </label>}
      </SubmitForm>
    </div>
  </details>
}
