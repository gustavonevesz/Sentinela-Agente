import { StrictMode, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { Activity, Database, RefreshCw } from 'lucide-react'
import mark from '../../../design/sentinela-symbol.svg'
import './styles.css'

type Status = 'loading' | 'healthy' | 'unhealthy' | 'unreachable'

const labels: Record<Status, string> = {
  loading: 'Verificando',
  healthy: 'Disponível',
  unhealthy: 'Indisponível',
  unreachable: 'Sem resposta',
}

async function readHealth(path: string, signal: AbortSignal): Promise<Status> {
  try {
    const response = await fetch(path, {
      signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]),
      cache: 'no-store',
    })
    const data: unknown = await response.json()
    if (typeof data === 'object' && data !== null && 'status' in data) {
      if (response.ok && data.status === 'healthy') return 'healthy'
      if (response.status === 503 && data.status === 'unhealthy') return 'unhealthy'
    }
  } catch {
    return 'unreachable'
  }
  return 'unreachable'
}

function App() {
  const [revision, setRevision] = useState(0)
  const [health, setHealth] = useState<{ revision: number; api: Status; database: Status }>()
  const currentHealth = health?.revision === revision ? health : undefined
  const checking = currentHealth === undefined

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([
      readHealth('/health/live', controller.signal),
      readHealth('/health/ready', controller.signal),
    ]).then(([api, database]) => {
      if (!controller.signal.aborted) setHealth({ revision, api, database })
    })
    return () => controller.abort()
  }, [revision])

  return (
    <>
      <header className="border-b border-line bg-panel">
        <div className="mx-auto flex max-w-6xl items-center gap-3 px-6 py-4">
          <img src={mark} width="40" height="40" alt="" />
          <div>
            <p className="text-base font-semibold tracking-[.15em]">SENTINELA</p>
            <p className="text-xs tracking-wide text-muted">Master Health · Infraestrutura</p>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-6 py-12">
        <div className="mb-8 flex flex-wrap items-center justify-between gap-4">
          <h1 className="text-3xl font-semibold tracking-tight">Estado do sistema</h1>
          <button
            className="flex items-center gap-2 rounded-lg border border-line bg-panel px-4 py-2.5 text-sm font-medium hover:bg-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent disabled:opacity-60"
            disabled={checking}
            onClick={() => setRevision(value => value + 1)}
          >
            <RefreshCw size={16} aria-hidden="true" /> Atualizar
          </button>
        </div>
        <div className="grid gap-4 sm:grid-cols-2" aria-live="polite" aria-busy={checking}>
          <HealthCard title="API do Sentinela" icon={Activity} status={currentHealth?.api ?? 'loading'} />
          <HealthCard title="Banco de dados" icon={Database} status={currentHealth?.database ?? 'loading'} />
        </div>
      </main>
    </>
  )
}

function HealthCard({ title, icon: Icon, status }: {
  title: string
  icon: typeof Activity
  status: Status
}) {
  return (
    <section className="rounded-xl border border-line bg-panel p-6">
      <Icon className="mb-4 text-accent" size={22} aria-hidden="true" />
      <h2 className="font-semibold">{title}</h2>
      <p className={status === 'healthy' ? 'mt-2 text-success' : status === 'loading' ? 'mt-2 text-muted' : 'mt-2 text-warning'}>
        {labels[status]}
      </p>
    </section>
  )
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
