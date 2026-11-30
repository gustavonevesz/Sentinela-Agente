import { useEffect, useState } from 'react'
import { identityRequest } from '../identity/client'

export type Template = 'executive' | 'technical'
export type Format = 'pdf' | 'xlsx'
export const sectionLabels: Record<string, string> = {
  summary: 'Resumo executivo', inventory: 'Inventário', conflicts: 'Conflitos', network: 'Alterações de rede',
  hostname: 'Alterações de hostname', formatting: 'Formatações', reactivations: 'Reativações',
  'new-assets': 'Novos patrimônios', retirements: 'Substituições e descartes', availability: 'Disponibilidade',
  energy: 'Economia de energia', audit: 'Histórico do TI', pending: 'Pendências',
}
export const formatLabels: Record<Format, string> = { pdf: 'PDF', xlsx: 'Excel' }
export const templateLabels: Record<Template, string> = { executive: 'Executivo', technical: 'Técnico' }
export const defaultSections = ['summary', 'conflicts', 'availability', 'energy']
export const deliveryLabels: Record<string, string> = {
  pending: 'Na fila', processing: 'Enviando', accepted: 'Aceito pelo provedor', delivered: 'Entrega comprovada',
  failed: 'Falhou', unknown: 'Resultado desconhecido', simulated: 'Simulado', cancelled: 'Cancelado',
}

export interface Block { key: string; title: string; columns: string[]; rows: string[][]; truncated: boolean; numericColumns?: number[] }
export interface ReportDocument { title: string; from: string; through: string; timezone: string; generatedAt: string; notes: string[]; blocks: Block[] }
export interface Report { id: string; start: string; through: string; scheduledMonth: string | null; createdAt: string; template: Template; formats: Format[] }
export interface Page<T> { items: T[]; hasNext: boolean }
export interface Schedule {
  enabled: boolean; day: number; time: string; primary: string | null; additional: string[]; template: Template
  sections: string[]; formats: Format[]; nextMonth: string | null; version: string
}
export interface Delivery {
  id: string; reportId: string; recipient: string; primary: boolean; state: string; attemptCount: number;
  requestedAt: string; lastResultAt: string | null; start: string; through: string;
}
export interface Attempt { id: string; number: number; state: string; startedAt: string; finishedAt: string | null
  requestNote: string; providerMessageId: string | null; detail: string | null; deliveryEvidence: string | null; }
export interface DeliveryDetail { delivery: Delivery; attempts: Attempt[] }
export const isoDate = (date: string) => date.split('-').reverse().join('/')
export const ptTimestamp = (date: string) => new Intl.DateTimeFormat('pt-BR', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Sao_Paulo',
}).format(new Date(date))

export const reportsApi = <T,>(path: string, method?: string, body?: object) =>
  identityRequest<T>(`/reports${path}`, method, body)

export function useReport<T>(path: string | null, revision = 0) {
  const [state, setState] = useState<{ path: string; data?: T; error?: string }>()
  useEffect(() => {
    if (!path) return
    let current = true
    reportsApi<T>(path).then(data => { if (current) setState({ path, data }) })
      .catch(failure => { if (current) setState({ path, error: failure instanceof Error ? failure.message : 'Falha ao carregar.' }) })
    return () => { current = false }
  }, [path, revision])
  return state?.path === path ? state : undefined
}
