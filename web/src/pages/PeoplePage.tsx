import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Alert, Button, Chip, MenuItem, Paper, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField } from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import { api } from '../api/client'
import type { InviteCreated, SchoolRole, SchoolUser } from '../api/types'
import { FormDialog } from '../components/FormDialog'
import { OneTimeLinkDialog } from '../components/OneTimeLinkDialog'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { useFormMutation } from '../components/useFormMutation'

type UserForm = { email: string; fullName: string; role: SchoolRole; password: string }

export function PeoplePage() {
  const users = useQuery({ queryKey: ['users'], queryFn: () => api<SchoolUser[]>('/api/v1/users') })
  const [form, setForm] = useState<UserForm | null>(null)
  const create = useFormMutation(() => api('/api/v1/users', 'POST', form), [['users']], () => setForm(null))
  const [created, setCreated] = useState<InviteCreated | null>(null)
  const reset = useFormMutation((id: string) => api<InviteCreated>(`/api/v1/users/${id}/password-link`, 'POST'), [], setCreated)

  return (
    <>
      <PageHeader
        title="Teachers & parents"
        subtitle="There is no public sign-up: you create accounts and share the first password with the person."
        action={
          <Button
            variant="contained"
            startIcon={<AddIcon />}
            onClick={() => { create.reset(); setForm({ email: '', fullName: '', role: 'Teacher', password: '' }) }}
          >
            Add person
          </Button>
        }
      />
      {reset.error && <Alert severity="error" sx={{ mb: 2 }}>{reset.error}</Alert>}
      <QueryState isLoading={users.isLoading} error={users.error} />
      {users.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Teachers and parents">
            <TableHead>
              <TableRow>
                <TableCell>Name</TableCell>
                <TableCell>Email</TableCell>
                <TableCell>Role</TableCell>
                <TableCell>Status</TableCell>
                <TableCell align="right">Forgot the password?</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {users.data.map((u) => (
                <TableRow key={u.id}>
                  <TableCell>{u.fullName}</TableCell>
                  <TableCell>{u.email}</TableCell>
                  <TableCell>{u.role === 'SchoolAdmin' ? 'School admin' : u.role}</TableCell>
                  <TableCell>{u.isLockedOut ? <Chip label="Locked" color="warning" size="small" /> : 'Active'}</TableCell>
                  <TableCell align="right">
                    {u.role === 'SchoolAdmin' ? 'Ask the platform owner'
                      : <Button size="small" disabled={reset.busy} aria-label={`Password link for ${u.fullName}`} onClick={() => reset.submit(u.id)}>Password link</Button>}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {created && <OneTimeLinkDialog created={created} warning="Send it only to this person: whoever opens it can set the password. Older links for them stop working." onClose={() => setCreated(null)} />}
      <FormDialog
        open={form !== null}
        title="Add teacher or parent"
        submitLabel="Create account"
        busy={create.busy}
        error={create.error}
        onClose={() => setForm(null)}
        onSubmit={() => create.submit(undefined)}
      >
        {form && (
          <>
            <TextField select label="Role" value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value as SchoolRole })}>
              <MenuItem value="Teacher">Teacher</MenuItem>
              <MenuItem value="Parent">Parent</MenuItem>
            </TextField>
            <TextField
              label="Full name"
              value={form.fullName}
              onChange={(e) => setForm({ ...form, fullName: e.target.value })}
              error={Boolean(create.fieldErrors.fullName)}
              helperText={create.fieldErrors.fullName}
              required
            />
            <TextField
              label="Email"
              type="email"
              value={form.email}
              onChange={(e) => setForm({ ...form, email: e.target.value })}
              error={Boolean(create.fieldErrors.email)}
              helperText={create.fieldErrors.email}
              required
            />
            <TextField
              label="First password"
              type="password"
              autoComplete="new-password"
              value={form.password}
              onChange={(e) => setForm({ ...form, password: e.target.value })}
              error={Boolean(create.fieldErrors.password)}
              helperText={create.fieldErrors.password ?? 'At least 10 characters, with upper and lower case, a digit and a symbol.'}
              required
            />
          </>
        )}
      </FormDialog>
    </>
  )
}
