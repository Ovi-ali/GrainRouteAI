import { useState, type FormEvent } from 'react'
import { useAuth } from '../auth/AuthContext'
import { Button, Field, Input, Notice } from '../components/ui'

const demoUsers = [
  ['manager@demo.grainroute.local', 'Logistics Manager'],
  ['dispatcher@demo.grainroute.local', 'Dispatcher'],
  ['admin@demo.grainroute.local', 'Organization Admin'],
  ['analyst@demo.grainroute.local', 'Analyst'],
  ['viewer@demo.grainroute.local', 'Read-only'],
]

export default function LoginPage() {
  const { login } = useAuth()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError(null)
    if (!email.includes('@')) return setError('Enter a valid email address.')
    if (!password) return setError('Enter your password.')
    setBusy(true)
    try {
      await login(email.trim(), password)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Login failed.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-gradient-to-br from-emerald-950 to-emerald-800 p-4">
      <div className="w-full max-w-md rounded-xl bg-white p-8 shadow-xl">
        <div className="mb-6 flex items-center gap-3">
          <img src="/favicon.svg" alt="" className="h-10 w-10" />
          <div>
            <h1 className="text-xl font-semibold text-slate-900">GrainRoute AI</h1>
            <p className="text-sm text-slate-500">Grain transportation disruption management</p>
          </div>
        </div>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <Field label="Email">
            <Input type="email" autoComplete="username" value={email} onChange={e => setEmail(e.target.value)} />
          </Field>
          <Field label="Password">
            <Input type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} />
          </Field>
          {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
          <Button type="submit" className="w-full" disabled={busy}>{busy ? 'Signing in...' : 'Sign in'}</Button>
        </form>
        <div className="mt-6">
          <Notice tone="sim">
            <p className="font-medium">Demo accounts (development only)</p>
            <p className="mt-1 text-xs">Password for all: <code>Demo#2026!</code></p>
            <div className="mt-2 flex flex-wrap gap-1.5">
              {demoUsers.map(([e, r]) => (
                <button key={e} type="button" className="rounded border border-violet-300 bg-white px-2 py-0.5 text-xs hover:bg-violet-100"
                  onClick={() => { setEmail(e); setPassword('Demo#2026!') }}>{r}</button>
              ))}
            </div>
          </Notice>
        </div>
      </div>
    </div>
  )
}
