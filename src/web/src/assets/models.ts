export interface Sector {
  id: string
  name: string
  floor: string | null
  color: string
  active: boolean
  version: string
}

export const states: Record<string, string> = {
  active: 'Ativo',
  maintenance: 'Em manutenção',
  'awaiting-format': 'Aguardando formatação',
  'awaiting-reactivation': 'Aguardando reativação',
  stock: 'Em estoque',
  replaced: 'Substituído',
  discarded: 'Descartado',
}

export type Communication = 'unmonitored' | 'online' | 'offline' | 'unknown'
export const communicationLabels: Record<Communication, string> = {
  unmonitored: 'Ainda sem monitoramento',
  online: 'Online',
  offline: 'Sem comunicação',
  unknown: 'Cobertura indisponível',
}

export interface AssetRow {
  id: string
  code: string
  state: string
  sectorId: string
  sector: string
  hostname: string | null
  hostnameMismatch: boolean | null
  address: string | null
  observedAt: string | null
  communication: Communication
  lastSeenAt: string | null
}

export interface AssetList {
  items: AssetRow[]
  total: number
  active: number
  observed: number
  hasNext: boolean
}

export interface InterfaceObservation {
  name: string
  mac: string | null
  dhcp: boolean | null
  addresses: string[]
  gateway: string | null
  dns: string[]
  up: boolean | null
  prefixLengths: (number | null)[] | null
}

export interface ObservationRow {
  id: string
  hostname: string
  observedAt: string
  receivedAt: string
}

export interface Observation extends ObservationRow {
  primaryAddress: string | null
  source: 'manual' | 'agent'
  data: {
    model: string | null
    manufacturer: string | null
    serial: string | null
    hardwareUuid: string | null
    operatingSystem: string | null
    user: string | null
    interfaces: InterfaceObservation[]
  }
}

export interface AssetDetail {
  asset: { id: string; code: string; state: string; version: string; successorId: string | null }
  sector: Sector
  successor: string | null
  expectedHostname: string
  hostnameMismatch: boolean
  communication: Communication
  agent: { id: string; version: string; lastSeenAt: string | null } | null
  inventory: Observation | null
  nextStates: string[]
}

export interface AssetEvent {
  id: string
  action: string
  before: string | null
  after: string
  occurredAt: string
}

export interface Page<T> { items: T[]; hasNext: boolean }
export const sectorLabel = (sector: Sector) => sector.floor ? `${sector.name} · ${sector.floor}` : sector.name
