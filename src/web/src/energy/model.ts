import { useEffect, useState } from 'react'
import { identityRequest } from '../identity/client'

export type Mode = 'simulation' | 'evaluation'
export interface Category { id: string; name: string; watts: number; version: string }
export interface Profile { classification: string; baseline: string; categoryId?: string | null; note?: string; version?: string }
export interface Policy {
  id: string; scope: 'global' | 'sector' | 'asset'; target: string; mode: Mode; enabled: boolean; cutoff: string
  days: number; noticeMinutes: number; baselineMinutes: number; tariff: number; version: string;
}
export interface CalendarDay { date: string; sectorId: string | null; closed: boolean; reason: string; version: string }
export interface EnergyException { assetId: string; date: string; kind: string; delayMinutes?: number; reason: string; version: string }
export interface Configuration { timezone: string; defaultCutoff: string; date: string; policies: Policy[]; categories: Category[]
  calendar: CalendarDay[]; exceptions: EnergyException[] }
export interface Run { id: string; date: string; mode: Mode; assumeRunningAndClear: boolean; createdAt: string }
export interface Page<T> { items: T[]; hasNext: boolean }
export interface Decision {
  assetId: string; code: string; sector: string; classification: string; baseline: string
  status: 'planned' | 'blocked' | 'deferred' | 'excluded' | 'unknown'; reason: string
  scheduledAt: string | null; noticeAt: string | null; deferredUntil: string | null; watts: number | null
  energyKwh: number; savings: number
}
export interface RunDetail extends Page<Decision> {
  run: Run
  summary: {
    eligible: number; excluded: number; scheduled: number; executed: number; blocked: number; deferred: number; unknown: number
    estimatedHours: number; estimatedKwh: number; estimatedSavings: number; currency: string
  }
}
export const classifications: Record<string, string> = {
  unclassified: 'Não classificado', standard: 'Equipamento comum', critical: 'Crítico',
  medical: 'Médico ou assistencial', server: 'Servidor', essential: 'Atividade essencial',
}
export const baselines: Record<string, string> = {
  unknown: 'Sem referência', 'would-stay-on': 'Permaneceria ligado', 'normally-off': 'Já estaria desligado',
}
export const exceptionKinds: Record<string, string> = {
  exclude: 'Excluir neste dia', defer: 'Adiar', 'essential-work': 'Atividade essencial', 'unsaved-work': 'Trabalho não salvo',
  none: 'Sem exceção',
}
export const modeLabels: Record<Mode, string> = { simulation: 'Simulação', evaluation: 'Avaliação' }

export const energyApi = <T,>(path: string, method?: string, body?: object) =>
  identityRequest<T>(`/energy${path}`, method, body)

export function useEnergy<T>(path: string | null, revision = 0) {
  const key = `${path}:${revision}`
  const [result, setResult] = useState<{ path: string; data?: T; error?: string }>()
  useEffect(() => {
    if (!path) return
    let current = true
    energyApi<T>(path).then(data => { if (current) setResult({ path, data }) })
      .catch(failure => { if (current) setResult({ path, error: failure instanceof Error ? failure.message : 'Falha na consulta.' }) })
    return () => { current = false }
  }, [path, key])
  return result?.path === path ? result : undefined
}
