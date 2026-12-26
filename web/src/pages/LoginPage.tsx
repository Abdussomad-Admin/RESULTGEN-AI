import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router'
import { Alert, Box, Button, IconButton, InputAdornment, Stack, TextField, Typography } from '@mui/material'
import Visibility from '@mui/icons-material/VisibilityOutlined'
import VisibilityOff from '@mui/icons-material/VisibilityOffOutlined'
import MailIcon from '@mui/icons-material/MailOutlined'
import LockIcon from '@mui/icons-material/LockOutlined'
import LoginIcon from '@mui/icons-material/LoginOutlined'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { GlassPanel } from '../components/GlassPanel'
import { Backdrop } from '../components/Backdrop'
import { Logo } from '../components/Logo'

const tall = { minHeight: 56 }

export function LoginPage() {
  const { me, login } = useAuth()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  if (me) return <Navigate to="/" replace />

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await login(email.trim(), password)
    } catch (err) {
      if (err instanceof ApiError && err.status === 401) {
        setError(
          err.problem.detail === 'LockedOut'
            ? 'This account is locked after too many failed attempts. Try again in 15 minutes.'
            : 'Email or password is incorrect.',
        )
      } else {
        setError(err instanceof Error ? err.message : 'Could not sign in.')
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <Box component="main" sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', p: 2 }}>
      <Backdrop />
      <GlassPanel sx={{ width: '100%', maxWidth: 620, p: { xs: 3, sm: 6 } }}>
        <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'center', textAlign: 'center', mb: { xs: 3.5, sm: 5 } }}>
          <Logo size={{ xs: 30, sm: 44 }} component="h1" />
          <Typography color="text.secondary" sx={{ mt: 1, fontSize: { xs: 16, sm: 18 } }}>From results to understanding.</Typography>
        </Box>
        <form onSubmit={handleSubmit}>
          <Stack spacing={2.5}>
            {error && (
              <Alert severity="error" variant="outlined" role="alert">
                {error}
              </Alert>
            )}
            <TextField
              label="Email"
              type="email"
              autoComplete="username"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
              autoFocus
              placeholder="Enter your email address..."
              slotProps={{ input: { sx: tall, startAdornment: <InputAdornment position="start"><MailIcon /></InputAdornment> } }}
            />
            <TextField
              label="Password"
              type={showPassword ? 'text' : 'password'}
              autoComplete="current-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
              placeholder="Enter your password..."
              slotProps={{
                input: {
                  sx: tall,
                  startAdornment: <InputAdornment position="start"><LockIcon /></InputAdornment>,
                  endAdornment: (
                    <InputAdornment position="end">
                      <IconButton
                        aria-label={showPassword ? 'Hide password' : 'Show password'}
                        onClick={() => setShowPassword((v) => !v)}
                        edge="end"
                      >
                        {showPassword ? <VisibilityOff /> : <Visibility />}
                      </IconButton>
                    </InputAdornment>
                  ),
                },
              }}
            />
            <Button type="submit" variant="contained" size="large" disabled={busy} startIcon={<LoginIcon />} sx={{ height: 56, fontSize: 19, fontWeight: 700, mt: 1 }}>
              {busy ? 'Signing in…' : 'Sign In'}
            </Button>
          </Stack>
        </form>
      </GlassPanel>
    </Box>
  )
}
