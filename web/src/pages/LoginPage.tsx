import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router'
import { Alert, Box, Button, IconButton, InputAdornment, Stack, TextField, Typography } from '@mui/material'
import Visibility from '@mui/icons-material/VisibilityOutlined'
import VisibilityOff from '@mui/icons-material/VisibilityOffOutlined'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/AuthContext'
import { GlassPanel } from '../components/GlassPanel'
import { colors } from '../theme/theme'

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
    <Box component="main" sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', p: 2, position: 'relative', overflow: 'hidden' }}>
      {/* Decorative glows behind the card */}
      <Box aria-hidden sx={{ position: 'absolute', width: 420, height: 420, borderRadius: '50%', top: '12%', left: '18%', bgcolor: colors.primary, opacity: 0.25, filter: 'blur(120px)' }} />
      <Box aria-hidden sx={{ position: 'absolute', width: 360, height: 360, borderRadius: '50%', bottom: '8%', right: '16%', bgcolor: colors.teal, opacity: 0.18, filter: 'blur(120px)' }} />

      <GlassPanel sx={{ width: '100%', maxWidth: 440, p: { xs: 3, sm: 5 }, position: 'relative' }}>
        <Typography variant="h4" component="h1" sx={{ fontWeight: 750 }}>
          ResultGen{' '}
          <Box component="span" sx={{ color: colors.teal }}>
            AI
          </Box>
        </Typography>
        <Typography color="text.secondary" sx={{ mt: 0.5, mb: 4 }}>
          From results to understanding.
        </Typography>
        <form onSubmit={handleSubmit} noValidate>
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
            />
            <TextField
              label="Password"
              type={showPassword ? 'text' : 'password'}
              autoComplete="current-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
              slotProps={{
                input: {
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
            <Button type="submit" variant="contained" size="large" disabled={busy || !email || !password} sx={{ py: 1.4 }}>
              {busy ? 'Signing in…' : 'Sign in'}
            </Button>
          </Stack>
        </form>
      </GlassPanel>
    </Box>
  )
}
