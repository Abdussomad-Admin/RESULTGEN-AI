import { useState } from 'react'
import { Alert, TextField } from '@mui/material'
import { ApiError, api } from '../api/client'
import { FormDialog } from './FormDialog'

export const passwordHint = 'At least 10 characters, with upper and lower case, a digit and a symbol.'

export function ChangePasswordDialog({ onClose }: { onClose: () => void }) {
  const [form, setForm] = useState({ oldPassword: '', newPassword: '', repeat: '' })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState(false)

  async function submit() {
    if (done) return onClose()
    if (form.newPassword !== form.repeat) return setError('The two new passwords are not the same.')
    setBusy(true)
    setError(null)
    try {
      await api('/api/auth/manage/info', 'POST', { oldPassword: form.oldPassword, newPassword: form.newPassword })
      setDone(true)
    } catch (e) {
      const fields = e instanceof ApiError ? e.fieldErrors() : {}
      setError(Object.keys(fields).some((k) => /mismatch/i.test(k)) ? 'The current password is not correct.' : (Object.values(fields).join(' ') || (e instanceof Error ? e.message : 'Could not change the password.')))
    } finally {
      setBusy(false)
    }
  }

  return (
    <FormDialog open title="Change password" submitLabel={done ? 'Close' : 'Change password'} busy={busy} error={error} onClose={onClose} onSubmit={() => void submit()}>
      {done ? <Alert severity="success">Your password is changed. Use the new one the next time you sign in.</Alert> : (
        <>
          <TextField label="Current password" type="password" autoComplete="current-password" required value={form.oldPassword} onChange={(e) => setForm({ ...form, oldPassword: e.target.value })} />
          <TextField label="New password" type="password" autoComplete="new-password" required helperText={passwordHint} value={form.newPassword} onChange={(e) => setForm({ ...form, newPassword: e.target.value })} />
          <TextField label="New password again" type="password" autoComplete="new-password" required value={form.repeat} onChange={(e) => setForm({ ...form, repeat: e.target.value })} />
        </>
      )}
    </FormDialog>
  )
}
