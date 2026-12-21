import { useEffect, useState } from 'react'
import './App.css'

type HealthState =
  | { kind: 'loading' }
  | { kind: 'ok'; status: string }
  | { kind: 'error'; message: string }

function App() {
  const [health, setHealth] = useState<HealthState>({ kind: 'loading' })

  useEffect(() => {
    const controller = new AbortController()

    fetch('/api/health', { signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(`HTTP ${response.status}`)
        }
        const body: { status: string } = await response.json()
        setHealth({ kind: 'ok', status: body.status })
      })
      .catch((error: unknown) => {
        if (controller.signal.aborted) return
        const message = error instanceof Error ? error.message : 'Unknown error'
        setHealth({ kind: 'error', message })
      })

    return () => controller.abort()
  }, [])

  return (
    <main className="app">
      <h1>ResultGen AI</h1>
      <p className="tagline">From results to understanding.</p>
      <p className="health" role="status">
        API health:{' '}
        {health.kind === 'loading' && <span>checking…</span>}
        {health.kind === 'ok' && <strong className="ok">{health.status}</strong>}
        {health.kind === 'error' && (
          <strong className="error">unreachable ({health.message})</strong>
        )}
      </p>
    </main>
  )
}

export default App
