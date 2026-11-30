import { useId, useState, type FormEvent, type InputHTMLAttributes, type ReactNode } from 'react'
import { Eye, EyeOff } from 'lucide-react'

export function Field({ label, ...input }: InputHTMLAttributes<HTMLInputElement> & { label: string }) {
  const id = useId()
  return <label htmlFor={id} className="field">{label}<input {...input} id={id} /></label>
}

export function PasswordField({ label, ...input }: InputHTMLAttributes<HTMLInputElement> & { label: string }) {
  const id = useId()
  const [visible, setVisible] = useState(false)
  const Icon = visible ? EyeOff : Eye
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <div className="relative">
        <input {...input} id={id} type={visible ? 'text' : 'password'} maxLength={128} required className="pr-12" />
        <button className="password-toggle" type="button" aria-controls={id}
          aria-label={visible ? 'Ocultar senha' : 'Mostrar senha'} onClick={() => setVisible(value => !value)}>
          <Icon size={18} aria-hidden="true" />
        </button>
      </div>
    </div>
  )
}

export function SubmitForm({ action, children, submit }: {
  action: (data: FormData) => Promise<string | void>
  children: ReactNode
  submit: string
}) {
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [failed, setFailed] = useState(false)

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const form = event.currentTarget
    setBusy(true)
    setMessage('')
    setFailed(false)
    try {
      setMessage(await action(new FormData(form)) ?? '')
      form.querySelectorAll<HTMLInputElement>('input[data-secret]').forEach(input => { input.value = '' })
    } catch (error) {
      setFailed(true)
      setMessage(error instanceof Error ? error.message : 'A solicitação falhou.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="grid gap-4">
      {children}
      {message && <p role={failed ? 'alert' : 'status'} className={failed ? 'message-error' : 'message-ok'}>{message}</p>}
      <div><button type="submit" className="primary-button" disabled={busy}>{busy ? 'Aguarde…' : submit}</button></div>
    </form>
  )
}

export const value = (data: FormData, key: string) => String(data.get(key) ?? '')
