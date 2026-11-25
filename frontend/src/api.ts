import { useQuery } from '@tanstack/react-query'

export class ApiError extends Error {
  constructor(readonly status: number, message: string) { super(message) }
}
let renew: Promise<Response> | undefined
export async function request<T>(path: string, options: RequestInit = {}, retry = true): Promise<T> {
  const headers = new Headers(options.headers)
  if (options.body && !headers.has('Content-Type')) headers.set('Content-Type','application/json')
  const response = await fetch('/api' + path, { ...options, headers, credentials: 'same-origin' })
  if (response.status === 401 && retry && !['/auth/login','/auth/demo','/auth/refresh','/auth/logout'].includes(path)) {
    renew ??= fetch('/api/auth/refresh',{method:'POST',credentials:'same-origin'}).finally(() => { renew=undefined })
    if ((await renew).ok) return request<T>(path, options, false)
    if (path !== '/auth/me') window.dispatchEvent(new Event('utaia:expired'))
  }
  if (!response.ok) {
    const error = await response.json().catch(() => ({}))
    throw new ApiError(response.status, error.detail || error.message || 'La solicitud no pudo completarse.')
  }
  return (response.status === 204 ? undefined : await response.json()) as T
}
export const write = <T,>(path: string, method: string, data?: unknown, signal?: AbortSignal) =>
  request<T>(path,{method,body:data===undefined?undefined:JSON.stringify(data),signal})
export const useApi = <T,>(url: string | undefined | null, interval?: number) =>
  useQuery({queryKey:['api',url],queryFn:({signal})=>request<T>(url!,{signal}),enabled:!!url,refetchInterval:interval})
export function params(input: Record<string, string | number | boolean | null | undefined>) {
  const search = new URLSearchParams()
  Object.entries(input).forEach(([key,value]) => { if(value!==null && value!==undefined && value!=='') search.set(key,String(value)) })
  return search.size ? '?' + search.toString() : ''
}
export const num = (value?: number | null, places = 1) => value == null ? '—' :
  new Intl.NumberFormat('es-EC',{maximumFractionDigits:places,minimumFractionDigits:places}).format(value)
export function date(value?: string | null, long = false) {
  if(!value) return 'Sin fecha'
  const parsed = new Date(/^\d{4}-\d\d-\d\dT[\d:.]+$/.test(value) ? value+'Z' : value)
  return Number.isNaN(parsed.valueOf()) ? 'Sin fecha' :
    new Intl.DateTimeFormat('es-EC',{dateStyle:long?'medium':'short', ...(long?{timeStyle:'short'}:{}),timeZone:'America/Guayaquil'}).format(parsed)
}
export const shortDate = (value: string) => {
  const parsed=new Date(/Z$|[+-]\d\d:\d\d$/.test(value) ? value : value+'Z')
  return new Intl.DateTimeFormat('es-EC',{day:'numeric',month:'short',timeZone:'America/Guayaquil'}).format(parsed)
}
export const initials = (name:string) => name.trim().split(/\s+/).slice(0,2).map(x=>x[0]).join('').toUpperCase()
export const labelType=(kind:string) => ({assign:'Tarea',quiz:'Cuestionario',page:'Contenido',url:'Enlace',resource:'Recurso',forum:'Foro',book:'Libro'}[kind]||'Ítem')
export const err = (error:unknown) => error instanceof Error ? error.message : String(error)
