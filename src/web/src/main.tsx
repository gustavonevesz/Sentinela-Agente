import { StrictMode, useCallback, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { Activity, Boxes, ChartNoAxesCombined, Download, LogOut, Network, Shield, TriangleAlert, UserRound, Zap } from 'lucide-react'
import mark from '../../../design/sentinela-symbol.svg'
import { SystemHealth } from './SystemHealth'
import { AssetDashboard } from './assets/AssetDashboard'
import { EnergyPage } from './energy/EnergyPage'
import { ReportsPage } from './reports/ReportsPage'
import { IpMap } from './ipam/IpMap'
import { IpIncidents, IpNotifications } from './ipam/IpIncidents'
import { AdminDirectory } from './identity/AdminDirectory'
import { Login } from './identity/Login'
import { AccountProfile } from './identity/AccountProfile'
import { ApiError, identityRequest, type Profile } from './identity/client'
import './styles.css'

type View = 'assets' | 'system' | 'profile' | 'directory' | 'ipam' | 'incidents' | 'energy' | 'reports'

function Brand() {
  return <div className="flex items-center gap-3">
    <img src={mark} alt="" width="42" height="42" />
    <div>
      <p className="text-base font-semibold tracking-[.15em]">SENTINELA</p>
      <p className="text-xs tracking-wide text-muted">Master Health · Infraestrutura</p>
    </div>
  </div>
}

function App() {
  const [profile, setProfile] = useState<Profile | null>()
  const [view, setView] = useState<View>('assets')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [signingOut, setSigningOut] = useState(false)
  const [incident, setIncident] = useState<string>()
  const [alertRevision, setAlertRevision] = useState(0)
  const refreshAlerts = () => setAlertRevision(value => value + 1)

  const load = useCallback(async () => {
    try {
      setProfile(await identityRequest<Profile>('/me'))
      setError('')
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 401) {
        setProfile(null)
        return
      }
      setError(failure instanceof Error ? failure.message : 'Não foi possível consultar sua sessão.')
    }
  }, [])

  useEffect(() => {
    const invalidate = () => setProfile(null)
    window.addEventListener('sentinela:session-ended', invalidate)
    void load()
    return () => window.removeEventListener('sentinela:session-ended', invalidate)
  }, [load])

  const endSession = (message = '') => {
    setNotice(message)
    setProfile(null)
    setView('assets')
    setIncident(undefined)
  }
  async function signOut() {
    setSigningOut(true)
    try {
      await identityRequest('/auth/sign-out', 'POST')
      endSession()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Não foi possível sair.')
    } finally {
      setSigningOut(false)
    }
  }

  if (!profile) {
    return <main className="mx-auto flex min-h-dvh max-w-xl flex-col items-center justify-center px-5 py-10">
      <div className="mb-7"><Brand /></div>
      {profile === null ? <Login notice={notice} signedIn={load} /> :
        <div className="identity-panel w-full max-w-md" role="status">
          <p>{error || 'Verificando sessão…'}</p>
          {error && <button className="secondary-button mt-4" onClick={() => void load()}>Tentar novamente</button>}
        </div>}
    </main>
  }

  const account = profile.account
  const canAdmin = account.permissions.includes('identity.directory.manage')
  const canReadAssets = account.permissions.includes('assets.read')
  const canManageAssets = account.permissions.includes('assets.manage')
  const selected = account.mustChangePassword ? 'profile' :
    (view === 'directory' && !canAdmin) || (['assets', 'ipam', 'incidents', 'energy', 'reports'].includes(view) && !canReadAssets) ? 'system' : view

  return <>
    <header className="border-b border-line bg-panel">
      <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-6 py-4">
        <Brand />
        <div className="flex flex-wrap items-center gap-3">
          {canReadAssets && <IpNotifications revision={alertRevision} onChanged={refreshAlerts}
            onOpen={id => { setIncident(id); setView('incidents') }} />}
          <button type="button" className="secondary-button" onClick={() => setView('profile')}>
            <UserRound size={16} aria-hidden="true" /> {account.name}
          </button>
          <button type="button" className="secondary-button" onClick={() => void signOut()} disabled={signingOut}>
            <LogOut size={16} aria-hidden="true" /> Sair
          </button>
        </div>
      </div>
    </header>
    <main className="mx-auto max-w-6xl px-6 py-8">
      {!account.mustChangePassword && <nav aria-label="Navegação principal" className="mb-7 flex flex-wrap gap-3">
        {canReadAssets && <button className="secondary-button" aria-current={selected === 'assets' ? 'page' : undefined}
          onClick={() => setView('assets')}><Boxes size={16} aria-hidden="true" /> Patrimônios</button>}
        {canReadAssets && <button className="secondary-button" aria-current={selected === 'ipam' ? 'page' : undefined}
          onClick={() => setView('ipam')}><Network size={16} aria-hidden="true" /> Mapa de IPs</button>}
        {canReadAssets && <button className="secondary-button" aria-current={selected === 'incidents' ? 'page' : undefined}
          onClick={() => { setView('incidents'); refreshAlerts() }}><TriangleAlert size={16} aria-hidden="true" /> Conflitos</button>}
        {canReadAssets && <button className="secondary-button" aria-current={selected === 'energy' ? 'page' : undefined}
          onClick={() => setView('energy')}><Zap size={16} aria-hidden="true" /> Energy</button>}
        {canReadAssets && <button className="secondary-button" aria-current={selected === 'reports' ? 'page' : undefined}
          onClick={() => setView('reports')}><ChartNoAxesCombined size={16} aria-hidden="true" /> Relatórios</button>}
        <button className="secondary-button" aria-current={selected === 'system' ? 'page' : undefined} onClick={() => setView('system')}>
          <Activity size={16} aria-hidden="true" /> Estado do sistema
        </button>
        {canAdmin && <button className="secondary-button" aria-current={selected === 'directory' ? 'page' : undefined}
          onClick={() => setView('directory')}><Shield size={16} aria-hidden="true" /> Usuários e permissões</button>}
      </nav>}
      {error && <p className="message-error mb-5" role="alert">{error}</p>}
      {selected === 'assets' && <>
        {canManageAssets && <div className="mb-4 flex justify-end">
          <a className="secondary-button" href="/api/v1/agent/download/windows-x64" download>
            <Download size={16} aria-hidden="true" /> Baixar agente Windows (x64)
          </a>
        </div>}
        <AssetDashboard canWrite={canManageAssets} />
      </>}
      {selected === 'ipam' && <IpMap canWrite={canManageAssets} />}
      {selected === 'incidents' && <IpIncidents canWrite={canManageAssets} selected={incident} onSelected={setIncident}
        revision={alertRevision} onChanged={refreshAlerts} />}
      {selected === 'energy' && <EnergyPage canWrite={canManageAssets} />}
      {selected === 'reports' && <ReportsPage canWrite={canManageAssets} />}
      {selected === 'system' && <SystemHealth />}
      {selected === 'profile' && <AccountProfile profile={profile} refresh={load}
        signedOut={endSession} />}
      {selected === 'directory' && <AdminDirectory currentId={account.id} />}
    </main>
  </>
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
