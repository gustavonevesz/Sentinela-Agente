import { useCallback, useEffect, useState } from 'react'
import { Field, PasswordField, SubmitForm, value } from './Forms'
import { identityRequest, type Account, type Role } from './client'

const roleNames: Record<Role, string> = { member: 'Membro', administrator: 'Administrador' }

export function AdminDirectory({ currentId }: { currentId: string }) {
  const [page, setPage] = useState(1)
  const [directory, setDirectory] = useState<{ accounts: Account[]; hasNext: boolean }>()
  const [error, setError] = useState('')
  const [editing, setEditing] = useState<Account>()
  const load = useCallback(async () => {
    try {
      setDirectory(await identityRequest(`/admin/users?page=${page}`))
      setError('')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Não foi possível carregar as contas.')
    }
  }, [page])

  useEffect(() => { void load() }, [load])

  return <>
    <h1 className="mb-6 text-3xl font-semibold">Usuários e permissões</h1>
    <details className="identity-panel mb-5">
      <summary className="cursor-pointer font-semibold">Cadastrar usuário</summary>
      <div className="mt-5">
        <SubmitForm submit="Cadastrar" action={async data => {
          await identityRequest('/admin/users', 'POST', {
            login: value(data, 'login'), name: value(data, 'name'), email: value(data, 'email'),
            role: value(data, 'role'), temporaryPassword: value(data, 'password'),
          })
          await load()
          return 'Conta cadastrada. A senha temporária deve ser alterada no primeiro acesso.'
        }}>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Nome" name="name" maxLength={150} required />
            <Field label="Login" name="login" minLength={3} maxLength={64} required />
            <Field label="E-mail" name="email" type="email" maxLength={254} required />
            <RoleSelect initial="member" />
            <PasswordField label="Senha temporária" name="password" minLength={14} autoComplete="new-password" data-secret />
          </div>
        </SubmitForm>
      </div>
    </details>
    <section className="identity-panel">
      <h2 className="mb-4 text-xl font-semibold">Contas cadastradas</h2>
      {error ? <p className="message-error" role="alert">{error} <button className="link-button" onClick={() => void load()}>Atualizar</button></p> :
        !directory ? <p role="status">Carregando usuários…</p> :
        !directory.accounts.length ? <p>Nenhuma conta encontrada.</p> : null}
      {directory && directory.accounts.length > 0 && <>
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="text-muted"><tr><th scope="col">Nome</th><th scope="col">Login</th>
              <th scope="col">Papel</th><th scope="col">Estado</th><th scope="col">Ações</th></tr></thead>
            <tbody>{directory.accounts.map(account =>
              <tr className="border-t border-line" key={account.id}>
                <td>{account.name}</td><td className="font-mono">{account.login}</td>
                <td>{roleNames[account.role]}</td><td>{account.active ? 'Ativa' : 'Desativada'}</td>
                <td><button className="secondary-button" aria-label={`Editar ${account.login}`} onClick={() => setEditing(account)}>Editar</button></td>
              </tr>)}</tbody>
          </table>
        </div>
        {(page > 1 || directory.hasNext) && <nav aria-label="Páginas de usuários" className="mt-4 flex items-center gap-3">
          <button className="secondary-button" disabled={page <= 1} onClick={() => setPage(number => number - 1)}>Anterior</button>
          <span>Página {page}</span>
          <button className="secondary-button" disabled={!directory.hasNext} onClick={() => setPage(number => number + 1)}>Próxima</button>
        </nav>}
      </>}
    </section>
    {editing && <section className="identity-panel mt-5" aria-label={`Editar ${editing.login}`} key={editing.id}>
      <div className="mb-4 flex items-center justify-between gap-4">
        <h2 className="text-xl font-semibold">Editar {editing.login}</h2>
        <button className="secondary-button" onClick={() => setEditing(undefined)}>Fechar</button>
      </div>
      <p className="mb-4 text-sm text-muted">E-mail: {editing.email} · Permissões: {editing.permissions.length ? 'Gerenciar usuários' : 'Acesso à própria conta'}</p>
      <SubmitForm submit="Salvar" action={async data => {
        const updated = await identityRequest<Account>(`/admin/users/${editing.id}`, 'PATCH', {
          name: value(data, 'name'), role: editing.id === currentId ? editing.role : value(data, 'role'),
          active: editing.id === currentId ? editing.active : data.has('active'),
          expectedUpdatedAt: editing.updatedAt,
        })
        setEditing(updated)
        await load()
        return 'Conta atualizada.'
      }}>
        <Field label="Nome" name="name" defaultValue={editing.name} maxLength={150} required />
        <RoleSelect initial={editing.role} disabled={editing.id === currentId} />
        <label className="flex items-center gap-2"><input type="checkbox" name="active" defaultChecked={editing.active}
          disabled={editing.id === currentId} /> Conta ativa</label>
      </SubmitForm>
      {editing.id !== currentId && <div className="mt-5 border-t border-line pt-5">
        <SubmitForm submit="Encerrar todas as sessões" action={async () => {
          await identityRequest(`/admin/users/${editing.id}/session-revocations`, 'POST')
          return 'Sessões encerradas.'
        }}>
          <label className="flex items-center gap-2"><input type="checkbox" required /> Confirmo o encerramento das sessões desta conta</label>
        </SubmitForm>
      </div>}
    </section>}
  </>
}

function RoleSelect({ initial, disabled }: { initial: Role; disabled?: boolean }) {
  return <label className="field">Papel
    <select name="role" defaultValue={initial} disabled={disabled}>
      <option value="member">Membro</option>
      <option value="administrator">Administrador</option>
    </select>
  </label>
}
