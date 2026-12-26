import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography } from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import { api } from '../api/client'
import type { InviteCreated, PlatformSchool } from '../api/types'
import { FormDialog } from '../components/FormDialog'
import { GlassPanel } from '../components/GlassPanel'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { formatDate } from '../components/format'
import { useFormMutation } from '../components/useFormMutation'

/** The platform owner's start page: schools with counts only. No student or score is ever shown here. */
export function PlatformPage() {
  const schools = useQuery({ queryKey: ['platform-schools'], queryFn: () => api<PlatformSchool[]>('/api/v1/platform/schools') })
  const [created, setCreated] = useState<InviteCreated | null>(null)
  const [copied, setCopied] = useState(false)
  const [form, setForm] = useState<{ name: string; adminFullName: string; adminEmail: string } | null>(null)
  const [invite, setInvite] = useState<{ school: PlatformSchool; fullName: string; email: string } | null>(null)
  const show = (result: InviteCreated) => { setForm(null); setInvite(null); setCopied(false); setCreated(result) }
  const create = useFormMutation(() => api<InviteCreated>('/api/v1/platform/schools', 'POST', form), [['platform-schools']], show)
  const sendInvite = useFormMutation(
    () => api<InviteCreated>(`/api/v1/platform/schools/${invite?.school.id}/invites`, 'POST', { fullName: invite?.fullName, email: invite?.email }), [['platform-schools']], show)
  // The secret sits behind "#", so browsers never send it to a server or write it in a log.
  const link = created ? `${window.location.origin}/invite#${created.token}` : ''

  return (
    <GlassPanel sx={{ minHeight: { md: 'calc(100vh - 32px)' } }}>
      <PageHeader title="Schools" subtitle="Create a school and invite its first admin. You see counts only: each school's students and results stay private to that school."
        action={<Button variant="contained" startIcon={<AddIcon />} onClick={() => { create.reset(); setForm({ name: '', adminFullName: '', adminEmail: '' }) }}>Add school</Button>} />
      <QueryState isLoading={schools.isLoading} error={schools.error} />
      {schools.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Schools">
            <TableHead>
              <TableRow>
                <TableCell>School</TableCell><TableCell>Added</TableCell><TableCell align="right">Students</TableCell><TableCell align="right">Staff</TableCell><TableCell>Admin</TableCell><TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {schools.data.length === 0 && <TableRow><TableCell colSpan={6}>No schools yet. Add the first one.</TableCell></TableRow>}
              {schools.data.map((s) => (
                <TableRow key={s.id}>
                  <TableCell>{s.name}</TableCell>
                  <TableCell>{formatDate(s.createdAt)}</TableCell>
                  <TableCell align="right">{s.students}</TableCell>
                  <TableCell align="right">{s.staff}</TableCell>
                  <TableCell>{s.openInviteUntil ? `Invited, link works until ${new Date(s.openInviteUntil).toLocaleString()}` : s.admins > 0 ? `${s.admins} active` : 'No admin yet'}</TableCell>
                  <TableCell align="right"><Button size="small" onClick={() => { sendInvite.reset(); setInvite({ school: s, fullName: '', email: '' }) }}>New admin link</Button></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}

      <FormDialog open={form !== null} title="Add a school" submitLabel="Create school" busy={create.busy} error={create.error} onClose={() => setForm(null)} onSubmit={() => create.submit(undefined)}>
        {form && (
          <>
            <TextField label="School name" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={Boolean(create.fieldErrors.name)} helperText={create.fieldErrors.name} />
            <TextField label="Admin's full name" required value={form.adminFullName} onChange={(e) => setForm({ ...form, adminFullName: e.target.value })} error={Boolean(create.fieldErrors.adminFullName)} helperText={create.fieldErrors.adminFullName} />
            <TextField label="Admin's email" type="email" required value={form.adminEmail} onChange={(e) => setForm({ ...form, adminEmail: e.target.value })} error={Boolean(create.fieldErrors.adminEmail)} helperText={create.fieldErrors.adminEmail} />
            <Typography variant="body2" color="text.secondary">The school starts with CA 40, Exam 60 and grades A to F. Its admin can change these.</Typography>
          </>
        )}
      </FormDialog>

      <FormDialog open={invite !== null} title={`New admin link for ${invite?.school.name ?? ''}`} submitLabel="Create link" busy={sendInvite.busy} error={sendInvite.error} onClose={() => setInvite(null)} onSubmit={() => sendInvite.submit(undefined)}>
        {invite && (
          <>
            <Typography variant="body2">Use a new email to add an admin, or the email of an admin who forgot their password. Older links for that email stop working.</Typography>
            <TextField label="Full name" required value={invite.fullName} onChange={(e) => setInvite({ ...invite, fullName: e.target.value })} error={Boolean(sendInvite.fieldErrors.fullName)} helperText={sendInvite.fieldErrors.fullName} />
            <TextField label="Email" type="email" required value={invite.email} onChange={(e) => setInvite({ ...invite, email: e.target.value })} error={Boolean(sendInvite.fieldErrors.email)} helperText={sendInvite.fieldErrors.email} />
          </>
        )}
      </FormDialog>

      <Dialog open={created !== null} fullWidth maxWidth="sm">
        <DialogTitle>Link for {created?.email}</DialogTitle>
        <DialogContent>
          <Stack spacing={2}>
            <Alert severity="warning">Copy this link now. It is shown only once. Send it only to this person: whoever opens it first becomes the admin of {created?.schoolName}.</Alert>
            <TextField label="Invite link" value={link} multiline slotProps={{ input: { readOnly: true } }} onFocus={(e) => e.target.select()} />
            <Typography variant="body2" color="text.secondary">It works once, until {created && new Date(created.expiresAt).toLocaleString()}.</Typography>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => void navigator.clipboard.writeText(link).then(() => setCopied(true))}>{copied ? 'Copied' : 'Copy link'}</Button>
          <Button variant="contained" onClick={() => setCreated(null)}>Done</Button>
        </DialogActions>
      </Dialog>
    </GlassPanel>
  )
}
