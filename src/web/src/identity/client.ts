export type Role = 'administrator' | 'member'
export type Contact = 'email' | 'phone'

export interface Account {
  id: string
  login: string
  name: string
  email: string
  emailVerified: boolean
  phone: string | null
  role: Role
  permissions: string[]
  active: boolean
  mustChangePassword: boolean
  createdAt: string
  lastSignedInAt: string | null
  updatedAt: string
}

export interface Profile {
  account: Account
  emailDeliveryAvailable: boolean
  phoneDeliveryAvailable: boolean
}

export interface Session {
  id: string
  createdAt: string
  expiresAt: string
  current: boolean
}

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message)
  }
}

const messages: Record<number, string> = {
  401: 'Acesso inválido ou sessão expirada.',
  403: 'Ação sem permissão.',
  429: 'Muitas tentativas. Aguarde um minuto e tente novamente.',
  503: 'Serviço indisponível. Tente novamente em instantes.',
}

export async function identityRequest<T>(path: string, method = 'GET', body?: object): Promise<T> {
  let response: Response
  try {
    response = await fetch('/api/v1' + path, {
      method,
      cache: 'no-store',
      credentials: 'same-origin',
      headers: method === 'GET' ? undefined : {
        'Content-Type': 'application/json',
        'X-Sentinela-Request': '1',
      },
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: AbortSignal.timeout(15000),
    })
  } catch {
    throw new ApiError(0, 'O servidor não respondeu. Tente novamente.')
  }
  if (!response.ok) {
    const detail = await response.json().catch(() => null)
    if (response.status === 401 && path !== '/auth/sign-in') {
      window.dispatchEvent(new Event('sentinela:session-ended'))
    }
    const message = typeof detail?.message === 'string' ? detail.message : messages[response.status]
    throw new ApiError(response.status, message ?? 'Não foi possível concluir a solicitação.')
  }
  if (response.status === 204 || response.headers.get('Content-Length') === '0') {
    return undefined as T
  }
  const text = await response.text()
  return text ? JSON.parse(text) as T : undefined as T
}

export const formatDate = (value: string) => new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short', timeStyle: 'short',
}).format(new Date(value))
