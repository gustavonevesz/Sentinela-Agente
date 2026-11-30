import { useEffect, useState } from 'react'
import { identityRequest } from '../identity/client'

export type IpState = 'occupied' | 'available' | 'candidate' | 'reserved' | 'conflict' | 'unknown' | 'special'
export type IncidentState = 'suspected' | 'confirmed' | 'investigating' | 'resolved'
export const ipLabels: Record<IpState, string> = {
  occupied: 'Ocupado', available: 'Disponível validado', candidate: 'Candidato', reserved: 'Reservado',
  conflict: 'Em conflito', unknown: 'Desconhecido', special: 'Endereço especial',
}
export const incidentLabels: Record<IncidentState, string> = {
  suspected: 'Suspeita', confirmed: 'Confirmado', investigating: 'Em investigação', resolved: 'Resolvido',
}
export interface NetworkContext { id: string; name: string }
export interface NetworkRange { id: string; contextId: string; cidr: string; first: string; last: string; category: string }
export interface IpCell { address: string; cidr: string; category: string; status: IpState; reservationId: string | null; incidentId: string | null }
export interface IpPage { items: IpCell[]; next?: string | null; hasNext?: boolean }
export interface AddressEvidence {
  id: string; origin: 'dhcp' | 'inventory' | 'inspection'; kind: string; detail: string;
  assetId: string | null; seenAt: string; expiresAt: string; endedAt: string | null;
}
export interface AddressDetail {
  cell: IpCell; evidence: AddressEvidence[];
  reservations: { id: string; reason: string; createdAt: string; releasedAt: string | null }[];
}
export interface IpIncident {
  id: string; contextId: string; context: string; address: string; status: IncidentState; openedAt: string;
  lastEvidenceAt: string; resolvedAt: string | null; durationSeconds: number;
  participants: { id: string; code: string | null }[];
}
export interface IncidentDetail {
  incident: IpIncident;
  events: { id: string; status: IncidentState; note: string; at: string }[];
}
export interface IncidentPage { items: IpIncident[]; hasNext: boolean }

export const ipApi = <T,>(path: string, method?: string, body?: object) =>
  identityRequest<T>(`/ipam${path}`, method, body)

export function useIpam<T>(path: string | null, revision = 0) {
  const [state, setState] = useState<{ key: string; data?: T; error?: string }>()
  const key = `${path}:${revision}`
  useEffect(() => {
    if (!path) return
    let current = true
    ipApi<T>(path).then(data => { if (current) setState({ key, data }) })
      .catch(error => { if (current) setState({ key, error: error instanceof Error ? error.message : 'Falha na consulta.' }) })
    return () => { current = false }
  }, [path, key])
  return state?.key === key ? state : undefined
}
