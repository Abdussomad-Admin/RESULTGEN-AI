/**
 * Small fetch wrapper for the ResultGen API.
 * The auth cookie is HttpOnly, so JavaScript never sees it: the browser sends it automatically because
 * the page and the API share one origin (the Vite proxy in development).
 */

export type ProblemDetails = {
  status?: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Request failed (${status})`)
    this.status = status
    this.problem = problem
  }

  /** Field errors from a 400 validation response, keyed by camelCase field name. */
  fieldErrors(): Record<string, string> {
    const result: Record<string, string> = {}
    for (const [field, messages] of Object.entries(this.problem.errors ?? {})) {
      result[field] = messages.join(' ')
    }
    return result
  }
}

type Method = 'GET' | 'POST' | 'PUT' | 'DELETE'

export async function api<T>(path: string, method: Method = 'GET', body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    credentials: 'same-origin',
    headers: body === undefined ? { Accept: 'application/json' } : { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  })

  if (!response.ok) {
    let problem: ProblemDetails = { status: response.status }
    const text = await response.text()
    if (text) {
      try {
        problem = JSON.parse(text) as ProblemDetails
      } catch {
        problem = { status: response.status, detail: text }
      }
    }
    if (response.status === 403 && !problem.detail) problem.detail = 'You do not have permission to do that.'
    if (response.status === 429) problem.detail = 'Too many attempts. Please wait a minute and try again.'
    throw new ApiError(response.status, problem)
  }

  if (response.status === 204) return undefined as T
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

/** Builds a query string, skipping empty values. */
export function query(params: Record<string, string | number | undefined | null>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}
