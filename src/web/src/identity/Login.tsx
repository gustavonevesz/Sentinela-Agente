import { useState } from 'react'
import { ArrowLeft } from 'lucide-react'
import { Field, PasswordField, SubmitForm, value } from './Forms'
import { identityRequest } from './client'

export function Login({ signedIn, notice }: { signedIn: () => Promise<void>; notice: string }) {
  const [screen, setScreen] = useState<'login' | 'recovery' | 'reset'>('login')
  const [resetComplete, setResetComplete] = useState(false)
  const heading = { login: 'Acesse sua conta', recovery: 'Recuperar acesso', reset: 'Redefinir senha' }[screen]

  return (
    <section className="identity-panel mx-auto w-full max-w-md">
      <h1 className="mb-2 text-2xl font-semibold">{heading}</h1>
      {screen === 'login' && (
        <>
          {(resetComplete || notice) && <p role="status" className="message-ok mb-4">
            {resetComplete ? 'Senha redefinida. Entre com a nova senha.' : notice}
          </p>}
          <SubmitForm submit="Entrar" action={async data => {
            await identityRequest('/auth/sign-in', 'POST', { login: value(data, 'login'), password: value(data, 'password') })
            await signedIn()
          }}>
            <Field label="Login" name="login" autoComplete="username" autoCapitalize="none" required maxLength={64} />
            <PasswordField label="Senha" name="password" autoComplete="current-password" data-secret />
          </SubmitForm>
          <button type="button" className="link-button mt-5" onClick={() => setScreen('recovery')}>Esqueci minha senha</button>
        </>
      )}
      {screen === 'recovery' && (
        <>
          <p className="mb-5 text-sm text-muted">Informe o login para solicitar um código pelo e-mail verificado da conta.</p>
          <SubmitForm submit="Solicitar código" action={async data => {
            const result = await identityRequest<{ message: string }>('/auth/recovery-requests', 'POST', { login: value(data, 'login') })
            return result.message
          }}>
            <Field label="Login" name="login" autoComplete="username" required maxLength={64} />
          </SubmitForm>
          <button type="button" className="link-button mt-5" onClick={() => setScreen('reset')}>Já tenho um código</button>
        </>
      )}
      {screen === 'reset' && (
        <SubmitForm submit="Redefinir senha" action={async data => {
          await identityRequest('/auth/recovery-completions', 'POST', { token: value(data, 'token').trim(), newPassword: value(data, 'password') })
          setResetComplete(true)
          setScreen('login')
        }}>
          <Field label="Código de recuperação" name="token" required minLength={64} maxLength={64} autoComplete="one-time-code" data-secret />
          <PasswordField label="Nova senha" name="password" autoComplete="new-password" minLength={14} data-secret />
        </SubmitForm>
      )}
      {screen !== 'login' && <button type="button" className="link-button mt-5 inline-flex items-center gap-2"
        onClick={() => setScreen('login')}><ArrowLeft size={15} aria-hidden="true" /> Voltar ao login</button>}
    </section>
  )
}
