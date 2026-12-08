import { useState } from 'react'
import { Field, SubmitForm, value } from '../identity/Forms'
import { identityRequest } from '../identity/client'
import { sectorLabel, type Sector } from './models'

export function SectorEditor({ sectors, onSaved, onDeleted }: {
  sectors: Sector[]; onSaved: () => void; onDeleted: (id: string) => void
}) {
  const [id, setId] = useState('')
  const [notice, setNotice] = useState('')
  const sector = sectors.find(item => item.id === id)
  return <details className="identity-panel">
    <summary className="cursor-pointer font-semibold">Gerenciar setores</summary>
    <label className="field mt-4">Setor
      <select value={id} onChange={event => { setId(event.target.value); setNotice('') }}>
        <option value="">Novo setor</option>
        {sectors.map(item => <option key={item.id} value={item.id}>
          {sectorLabel(item)}{item.active ? '' : ' (inativo)'}
        </option>)}
      </select>
    </label>
    {notice && <p role="status" className="message-ok mt-4">{notice}</p>}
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
    {sector && <details key={sector.id} className="mt-4">
      <summary className="cursor-pointer text-sm text-warning">Excluir setor</summary>
      <div className="mt-3">
        <SubmitForm submit="Confirmar exclusão" action={async () => {
          await identityRequest(`/sectors/${sector.id}?expectedVersion=${sector.version}`, 'DELETE')
          setId('')
          setNotice(`Setor ${sectorLabel(sector)} excluído.`)
          onDeleted(sector.id)
        }}>
          <label className="flex items-center gap-2">
            <input type="checkbox" required /> Confirmo a exclusão definitiva de {sectorLabel(sector)}.
          </label>
        </SubmitForm>
      </div>
    </details>}
  </details>
}
