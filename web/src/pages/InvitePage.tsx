import { useEffect, useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { Alert, Box, Button, CircularProgress, Stack, TextField, Typography } from '@mui/material'
import { ApiError, api } from '../api/client'
import type { InviteInfo } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { passwordHint } from '../components/ChangePasswordDialog'
import { Backdrop } from '../components/Backdrop'
import { Logo } from '../components/Logo'
import { GlassPanel } from '../components/GlassPanel'

/** Opened from an invite link. The secret is read from behind "#" and sent in the request body only. */
export function InvitePage() {
  const { login } = useAuth()
  const navigate = useNavigate()
  const [token] = useState(() => window.location.hash.slice(1))
  const [info, setInfo] = useState<InviteInfo | null>(null)
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api<InviteInfo>('/api/v1/invites/lookup', 'POST', { token }).then(setInfo, (e: unknown) => setError(e instanceof Error ? e.message : 'This link could not be opened.'))
  }, [token])

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!info) return
    if (password !== repeat) return setError('The two passwords are not the same.')
    setBusy(true)
    setError(null)
    try {
      await api('/api/v1/invites/accept', 'POST', { token, password })
      await login(info.email, password)
      void navigate('/', { replace: true })
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors()).join(' ') || e.message : 'Something went wrong.')
      setBusy(false)
    }
  }

  return (
    <Box component="main" sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', p: 2 }}>
      <Backdrop />
      <GlassPanel sx={{ width: '100%', maxWidth: 560, p: { xs: 3, sm: 5 } }}>
        <Box sx={{ mb: 3 }}><Logo size={24} /></Box>
        <Typography variant="h4" component="h1" sx={{ mb: 1 }}>{info ? (info.isNewAccount ? `Welcome, ${info.fullName}` : 'Set a new password') : 'Your invitation'}</Typography>
        {!info && !error && <CircularProgress aria-label="Loading" />}
        {error && <Alert severity="error" sx={{ my: 2 }}>{error}</Alert>}
        {info && (
          <form onSubmit={(e) => void submit(e)}>
            <Typography color="text.secondary" sx={{ mb: 3 }}>
              {info.isNewAccount ? `You will be an admin of ${info.schoolName}. Choose your password. ` : `For your account at ${info.schoolName}. `}You sign in with {info.email}.
            </Typography>
            <Stack spacing={2.5}>
              <input type="hidden" autoComplete="username" value={info.email} readOnly />
              <TextField label="Password" type="password" autoComplete="new-password" required helperText={passwordHint} value={password} onChange={(e) => setPassword(e.target.value)} />
              <TextField label="Password again" type="password" autoComplete="new-password" required value={repeat} onChange={(e) => setRepeat(e.target.value)} />
              <Button type="submit" variant="contained" size="large" disabled={busy || !password || !repeat}>{info.isNewAccount ? 'Create my account' : 'Save the new password'}</Button>
            </Stack>
          </form>
        )}
      </GlassPanel>
    </Box>
  )
}
