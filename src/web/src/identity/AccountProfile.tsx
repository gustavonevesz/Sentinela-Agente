import { useEffect, useState } from 'react'
import { Field, PasswordField, SubmitForm, value } from './Forms'
import { formatDate, identityRequest, type Contact, type Profile, type Session } from './client'

export function AccountProfile({ profile, refresh, signedOut }: {
  profile: Profile
  refresh: () => Promise<void>
  signedOut: (message: string) => void
}) {
  const { account } = profile
  return <>
    <h1 className="mb-6 text-3xl font-semibold">Meu perfil</h1>
    {account.mustChangePassword ? <p className="message-ok mb-5" role="status">
      Altere a senha temporária para liberar as funções da sua conta.
    </p> : <section className="identity-panel mb-5">
      <h2 className="mb-4 text-xl font-semibold">Dados pessoais</h2>
      <p className="mb-4 text-sm text-muted">Login: <span className="font-mono">{account.login}</span></p>
      <SubmitForm submit="Salvar nome" action={async data => {
        await identityRequest('/me', 'PATCH', { name: value(data, 'name') })
        await refresh()
        return 'Nome atualizado.'
      }}>
        <Field label="Nome" name="name" defaultValue={account.name} maxLength={150} required />
      </SubmitForm>
    </section>}

    <section className="identity-panel mb-5">
      <h2 className="mb-4 text-xl font-semibold">Segurança</h2>
      <SubmitForm submit="Alterar senha" action={async data => {
        const newPassword = value(data, 'newPassword')
        if (newPassword !== value(data, 'repeat')) throw new Error('As novas senhas precisam ser iguais.')
        await identityRequest('/me/password', 'POST', { currentPassword: value(data, 'currentPassword'), newPassword })
        signedOut('Senha alterada. Entre novamente.')
      }}>
        <div className="grid gap-4 sm:grid-cols-3">
          <PasswordField label="Senha atual" name="currentPassword" autoComplete="current-password" data-secret />
          <PasswordField label="Nova senha" name="newPassword" minLength={14} autoComplete="new-password" data-secret />
          <PasswordField label="Repita a nova senha" name="repeat" minLength={14} autoComplete="new-password" data-secret />
        </div>
      </SubmitForm>
      {!account.mustChangePassword && <>
        <h3 className="mb-3 mt-7 text-base font-semibold">Contatos e recuperação</h3>
        <p className="mb-4 text-sm text-muted">A recuperação de senha usa o e-mail verificado da conta.</p>
        <div className="grid gap-4 lg:grid-cols-2">
          <ContactEditor kind="email" current={account.email}
            verified={account.emailVerified} available={profile.emailDeliveryAvailable} refresh={refresh} />
          <ContactEditor kind="phone" current={account.phone}
            verified={Boolean(account.phone)} available={profile.phoneDeliveryAvailable} refresh={refresh} />
        </div>
      </>}
    </section>
    <Sessions signedOut={signedOut} />
  </>
}

function ContactEditor({ kind, current, verified, available, refresh }: {
  kind: Contact
  current: string | null
  verified: boolean
  available: boolean
  refresh: () => Promise<void>
}) {
  const [confirm, setConfirm] = useState(false)
  const [notice, setNotice] = useState('')
  const label = kind === 'email' ? 'E-mail' : 'Telefone'
  return <section className="rounded-lg border border-line p-4">
    <h4 className="font-semibold">{label}</h4>
    <p className="mb-4 mt-1 text-sm text-muted">
      {current ? `${current} · ${verified ? 'Verificado' : 'Aguardando verificação'}` : 'Nenhum contato cadastrado'}
    </p>
    {notice && <p className="message-ok mb-3" role="status">{notice}</p>}
    {!available ? <p className="text-sm text-warning">Canal de validação indisponível.</p> :
      confirm ? <>
        <SubmitForm key="confirm" submit="Confirmar contato" action={async data => {
          await identityRequest(`/me/contacts/${kind}/confirmations`, 'POST', {
            token: value(data, 'token').trim(), currentPassword: value(data, 'password'),
          })
          await refresh()
          setNotice('Contato verificado.')
          setConfirm(false)
        }}>
          <Field label="Código" name="token" autoComplete="one-time-code" minLength={64} maxLength={64} required data-secret />
          <PasswordField label="Senha atual" name="password" autoComplete="current-password" data-secret />
        </SubmitForm>
        <button className="link-button mt-3" onClick={() => { setConfirm(false); setNotice('') }}>Solicitar outro código</button>
      </> : <SubmitForm key="request" submit="Solicitar código" action={async data => {
        await identityRequest(`/me/contacts/${kind}/requests`, 'POST', {
          value: value(data, 'contact'), currentPassword: value(data, 'password'),
        })
        setNotice('Solicitação registrada. Confira o código no contato informado.')
        setConfirm(true)
      }}>
        <Field label={kind === 'email' ? 'E-mail a verificar' : 'Telefone a verificar'} name="contact"
          type={kind === 'email' ? 'email' : 'tel'} maxLength={kind === 'email' ? 254 : 16}
          placeholder={kind === 'phone' ? '+5511999999999' : undefined} defaultValue={current ?? ''} required />
        <PasswordField label="Senha atual" name="password" autoComplete="current-password" data-secret />
      </SubmitForm>}
  </section>
}

function Sessions({ signedOut }: { signedOut: (message: string) => void }) {
  const [sessions, setSessions] = useState<Session[]>()
  const [error, setError] = useState('')
  const [pending, setPending] = useState<string>()
  async function refresh() {
    try {
      setSessions(await identityRequest<Session[]>('/me/sessions'))
      setError('')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Falha ao consultar as sessões.')
    }
  }
  useEffect(() => { void refresh() }, [])

  async function revoke(session: Session) {
    setPending(session.id)
    try {
      await identityRequest(`/me/sessions/${session.id}`, 'DELETE')
      if (session.current) signedOut('Sessão encerrada.')
      else await refresh()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Falha ao encerrar a sessão.')
    } finally {
      setPending(undefined)
    }
  }

  return <section className="identity-panel">
    <h2 className="mb-4 text-xl font-semibold">Sessões</h2>
    {error ? <p className="message-error" role="alert">{error} <button className="link-button" onClick={() => void refresh()}>Atualizar</button></p> :
      sessions === undefined ? <p role="status">Carregando sessões…</p> :
      sessions.length === 0 ? <p className="text-muted">Nenhuma sessão ativa.</p> : null}
    <ul className="grid gap-3">
      {sessions?.map(session => <li key={session.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-line p-3">
        <div><p>{session.current ? 'Sessão atual' : 'Outra sessão'}</p>
          <p className="text-sm text-muted">Início {formatDate(session.createdAt)} · Expira {formatDate(session.expiresAt)}</p></div>
        <button className="secondary-button" onClick={() => void revoke(session)} disabled={Boolean(pending)}>
          {pending === session.id ? 'Encerrando…' : 'Encerrar sessão'}
        </button>
      </li>)}
    </ul>
  </section>
}
