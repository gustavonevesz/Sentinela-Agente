import { Field, SubmitForm, value } from '../identity/Forms'
import { identityRequest } from '../identity/client'
import { ipApi, type NetworkContext, type NetworkRange } from './model'
import type { AssetList } from '../assets/models'

export async function resolveAssetId(data: FormData) {
  const code = value(data, 'code').trim()
  if (!code) return undefined
  const { items } = await identityRequest<AssetList>(`/assets?query=${encodeURIComponent(code)}`)
  const asset = items.find(item => item.code === code)
  if (!asset) throw new Error('Patrimônio não encontrado.')
  return asset.id
}

export function IpamRegistration({ context, onContext, onRange, onSaved }: {
  context: string; onContext: (id: string) => void; onRange: (id: string) => void; onSaved: () => void
}) {
  const path = `/contexts/${context}`
  return <div className="mt-5 grid items-start gap-4 lg:grid-cols-2">
    <details className="identity-panel">
      <summary className="cursor-pointer font-semibold">Cadastrar contexto de rede</summary>
      <div className="mt-4"><SubmitForm submit="Criar contexto" action={async data => {
        const item = await ipApi<NetworkContext>('/contexts', 'POST', { name: value(data, 'name') })
        onContext(item.id)
        return 'Contexto cadastrado.'
      }}><Field label="Nome do contexto" name="name" maxLength={100} required /></SubmitForm></div>
    </details>
    {context && <>
      <details className="identity-panel">
        <summary className="cursor-pointer font-semibold">Cadastrar faixa</summary>
        <div className="mt-4"><SubmitForm submit="Criar faixa" action={async data => {
          const range = await ipApi<NetworkRange>(`${path}/ranges`, 'POST', { cidr: value(data, 'cidr'),
            first: value(data, 'first'), last: value(data, 'last'), category: value(data, 'category') })
          onRange(range.id)
          return 'Faixa cadastrada.'
        }}>
          <Field label="Sub-rede em CIDR" name="cidr" placeholder="192.0.2.0/24" maxLength={49} required />
          <Field label="Primeiro IP" name="first" maxLength={45} required />
          <Field label="Último IP" name="last" maxLength={45} required />
          <Field label="Categoria" name="category" maxLength={80} required />
        </SubmitForm></div>
      </details>
      <details className="identity-panel">
        <summary className="cursor-pointer font-semibold">Vincular interface ao contexto</summary>
        <div className="mt-4"><SubmitForm submit="Vincular interface" action={async data => {
          await ipApi(`${path}/bindings`, 'PUT', { assetId: await resolveAssetId(data), interfaceName: value(data, 'interfaceName') })
          onSaved()
          return 'Interface vinculada.'
        }}>
          <Field label="Patrimônio da interface" name="code" maxLength={8} pattern="PC[0-9]{6}" required />
          <Field label="Nome da interface no inventário" name="interfaceName" maxLength={100} required />
        </SubmitForm></div>
      </details>
      <details className="identity-panel">
        <summary className="cursor-pointer font-semibold">Registrar evidência de endereço</summary>
        <div className="mt-4"><SubmitForm submit="Registrar evidência" action={async data => {
          await ipApi(`${path}/evidence`, 'POST', { address: value(data, 'address'), origin: value(data, 'origin'),
            kind: value(data, 'kind'), detail: value(data, 'detail'), assetId: await resolveAssetId(data),
            validMinutes: Number(value(data, 'validMinutes')) })
          onSaved()
          return 'Evidência registrada.'
        }}>
          <Field label="Endereço IP" name="address" maxLength={45} required />
          <label className="field">Fonte<select name="origin"><option value="inspection">Verificação de TI</option><option value="dhcp">DHCP</option></select></label>
          <label className="field">Resultado<select name="kind"><option value="candidate">Candidato</option><option value="occupied">Ocupado</option><option value="available">Disponibilidade verificada</option></select></label>
          <Field label="Patrimônio, se ocupado e identificado" name="code" maxLength={8} pattern="PC[0-9]{6}" />
          <Field label="Justificativa e fonte verificada" name="detail" maxLength={350} required />
          <Field label="Validade em minutos" name="validMinutes" type="number" min={1} max={1440} defaultValue="60" required />
        </SubmitForm></div>
      </details>
    </>}
  </div>
}
