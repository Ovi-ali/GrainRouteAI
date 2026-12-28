// Small fetch wrapper: adds the JWT, parses JSON, and turns RFC 7807 ProblemDetails into readable errors.

const TOKEN_KEY = 'grainroute.token'

export function getToken(): string | null {
  try {
    return localStorage.getItem(TOKEN_KEY)
  } catch {
    return null
  }
}

export function setToken(token: string | null) {
  try {
    if (token) localStorage.setItem(TOKEN_KEY, token)
    else localStorage.removeItem(TOKEN_KEY)
  } catch {
    /* storage unavailable: token lives only for this page load */
  }
}

export class ApiError extends Error {
  status: number
  fieldErrors: Record<string, string[]>
  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

let onUnauthorized: (() => void) | null = null
export function setUnauthorizedHandler(fn: () => void) {
  onUnauthorized = fn
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const headers = new Headers(options.headers)
  if (options.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  const token = getToken()
  if (token) headers.set('Authorization', `Bearer ${token}`)

  let res: Response
  try {
    res = await fetch(path, { ...options, headers })
  } catch {
    throw new ApiError(0, 'Cannot reach the GrainRoute API. Check that the backend is running.')
  }

  if (res.status === 401 && token) {
    setToken(null)
    onUnauthorized?.()
  }
  if (res.status === 204) return undefined as T

  const text = await res.text()
  const body = text ? safeJson(text) : null
  if (!res.ok) {
    const title = (body && (body.title as string)) || defaultMessage(res.status)
    const errors = (body && (body.errors as Record<string, string[]>)) || {}
    const detail = Object.values(errors).flat()
    throw new ApiError(res.status, detail.length ? `${title} ${detail.join(' ')}` : title, errors)
  }
  return body as T
}

function safeJson(text: string): Record<string, unknown> | null {
  try {
    return JSON.parse(text)
  } catch {
    return null
  }
}

function defaultMessage(status: number) {
  if (status === 403) return 'You do not have permission for this action.'
  if (status === 404) return 'Not found.'
  if (status === 429) return 'Too many requests. Please wait a minute and try again.'
  if (status >= 500) return 'Server error. Please try again.'
  return `Request failed (${status}).`
}

export const post = <T>(path: string, body?: unknown) =>
  api<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) })
export const put = <T>(path: string, body?: unknown) =>
  api<T>(path, { method: 'PUT', body: body === undefined ? undefined : JSON.stringify(body) })
