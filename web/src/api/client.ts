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

/** Shown when the browser gets no answer at all (API stopped, wrong port, or a redirect to another origin). */
export const SERVER_UNREACHABLE = "Can't reach the ResultGen server. Is the API running?"

export async function api<T>(path: string, method: Method = 'GET', body?: unknown): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, {
      method,
      credentials: 'same-origin',
      headers: body === undefined ? { Accept: 'application/json' } : { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    // fetch only throws when there is no HTTP response, e.g. "Failed to fetch".
    throw new ApiError(0, { status: 0, detail: SERVER_UNREACHABLE })
  }

  // The Vite proxy answers 502/503/504 when the API behind it is not running. Our own API also uses 502/503
  // (AI service failed / not configured), always with a problem+json body, so those keep their message.
  const isProblem = (response.headers.get('content-type') ?? '').includes('application/problem+json')
  if (response.status >= 502 && response.status <= 504 && !isProblem) {
    throw new ApiError(response.status, { status: response.status, detail: SERVER_UNREACHABLE })
  }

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

/**
 * Uploads one file as multipart/form-data (field "file"). Returns the status with the parsed body, so a
 * 422 "file has errors" answer can still show its preview. Other failures throw like api().
 */
export async function upload<T>(path: string, file: File, allowStatus: number[] = []): Promise<{ status: number; body: T }> {
  const form = new FormData()
  form.append('file', file)
  let response: Response
  try {
    response = await fetch(path, { method: 'POST', credentials: 'same-origin', body: form, headers: { Accept: 'application/json' } })
  } catch {
    throw new ApiError(0, { status: 0, detail: SERVER_UNREACHABLE })
  }
  const text = await response.text()
  let body: unknown
  try {
    body = text ? JSON.parse(text) : undefined
  } catch {
    body = undefined // e.g. an HTML error page
  }
  if (!response.ok && !allowStatus.includes(response.status)) {
    const problem: ProblemDetails = (body as ProblemDetails | undefined) ?? { status: response.status }
    if (response.status === 413) problem.detail = 'The file is larger than 2 MB.'
    throw new ApiError(response.status, problem)
  }
  return { status: response.status, body: body as T }
}
