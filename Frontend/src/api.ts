export class ApiError extends Error {
  status: number
  body: unknown
  retryAfter: number

  constructor(status: number, body: unknown, retryAfter: number) {
    super(`HTTP ${status}`)
    this.status = status
    this.body = body
    this.retryAfter = retryAfter
  }
}

export async function api<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const response = await fetch(path, {
    method,
    credentials: 'same-origin',
    ...(body instanceof Blob ? { body } : body === undefined ? {} : {
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    }),
  })
  const data: unknown = response.headers.get('content-type')?.includes('json') ? await response.json() : undefined
  if (!response.ok) throw new ApiError(response.status, data, Number(response.headers.get('Retry-After')) || 0)
  return data as T
}
