import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Button,
  Card,
  CardContent,
  Chip,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import { api } from '../api/client'
import type { AcademicSession, TermName } from '../api/types'
import { FormDialog } from '../components/FormDialog'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { useFormMutation } from '../components/useFormMutation'

const termNames: TermName[] = ['First', 'Second', 'Third']

export function SessionsPage() {
  const queryClient = useQueryClient()
  const sessions = useQuery({ queryKey: ['sessions'], queryFn: () => api<AcademicSession[]>('/api/v1/sessions') })

  const [sessionOpen, setSessionOpen] = useState(false)
  const [sessionForm, setSessionForm] = useState({ name: '', startDate: '', endDate: '' })
  const createSession = useFormMutation(
    () => api('/api/v1/sessions', 'POST', sessionForm),
    [['sessions']],
    () => setSessionOpen(false),
  )

  const [termFor, setTermFor] = useState<AcademicSession | null>(null)
  const [termForm, setTermForm] = useState<{ name: TermName; startDate: string; endDate: string }>({
    name: 'First',
    startDate: '',
    endDate: '',
  })
  const createTerm = useFormMutation(
    () =>
      api('/api/v1/terms', 'POST', {
        academicSessionId: termFor?.id,
        name: termForm.name,
        startDate: termForm.startDate || null,
        endDate: termForm.endDate || null,
      }),
    [['sessions']],
    () => setTermFor(null),
  )

  const setCurrentTerm = useMutation({
    mutationFn: (termId: string) => api(`/api/v1/terms/${termId}/set-current`, 'POST'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['sessions'] }),
  })

  return (
    <>
      <PageHeader
        title="Sessions & terms"
        subtitle="The school year and its three terms. One term is current at a time."
        action={
          <Button
            variant="contained"
            startIcon={<AddIcon />}
            onClick={() => {
              createSession.reset()
              setSessionForm({ name: '', startDate: '', endDate: '' })
              setSessionOpen(true)
            }}
          >
            Add session
          </Button>
        }
      />
      <QueryState isLoading={sessions.isLoading} error={sessions.error} />

      <Stack spacing={3}>
        {sessions.data?.map((session) => (
          <Card key={session.id}>
            <CardContent>
              <Stack direction="row" spacing={1} sx={{ mb: 1, alignItems: "center" }}>
                <Typography variant="h6" component="h2">
                  {session.name}
                </Typography>
                {session.isCurrent && <Chip label="Current" color="primary" size="small" />}
                <Typography color="text.secondary" sx={{ flexGrow: 1 }}>
                  {session.startDate} to {session.endDate}
                </Typography>
                <Button
                  size="small"
                  disabled={session.terms.length >= 3}
                  onClick={() => {
                    createTerm.reset()
                    const next = termNames.find((n) => !session.terms.some((t) => t.name === n)) ?? 'First'
                    setTermForm({ name: next, startDate: '', endDate: '' })
                    setTermFor(session)
                  }}
                >
                  Add term
                </Button>
              </Stack>
              <Table size="small" aria-label={`Terms of ${session.name}`}>
                <TableHead>
                  <TableRow>
                    <TableCell>Term</TableCell>
                    <TableCell>Starts</TableCell>
                    <TableCell>Ends</TableCell>
                    <TableCell align="right">Status</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {session.terms.map((term) => (
                    <TableRow key={term.id}>
                      <TableCell>{term.name} term</TableCell>
                      <TableCell>{term.startDate ?? '–'}</TableCell>
                      <TableCell>{term.endDate ?? '–'}</TableCell>
                      <TableCell align="right">
                        {term.isCurrent ? (
                          <Chip label="Current term" color="success" size="small" />
                        ) : (
                          <Button size="small" onClick={() => setCurrentTerm.mutate(term.id)} disabled={setCurrentTerm.isPending}>
                            Make current
                          </Button>
                        )}
                      </TableCell>
                    </TableRow>
                  ))}
                  {session.terms.length === 0 && (
                    <TableRow>
                      <TableCell colSpan={4}>No terms yet.</TableCell>
                    </TableRow>
                  )}
                </TableBody>
              </Table>
            </CardContent>
          </Card>
        ))}
        {sessions.data?.length === 0 && <Typography>No sessions yet. Add the current school year to begin.</Typography>}
      </Stack>

      <FormDialog
        open={sessionOpen}
        title="Add session"
        busy={createSession.busy}
        error={createSession.error}
        onClose={() => setSessionOpen(false)}
        onSubmit={() => createSession.submit(undefined)}
      >
        <TextField
          label="Name"
          placeholder="2026/2027"
          value={sessionForm.name}
          onChange={(e) => setSessionForm({ ...sessionForm, name: e.target.value })}
          error={Boolean(createSession.fieldErrors.name)}
          helperText={createSession.fieldErrors.name ?? 'Two consecutive years, e.g. 2026/2027'}
          required
        />
        <TextField
          label="Start date"
          type="date"
          value={sessionForm.startDate}
          onChange={(e) => setSessionForm({ ...sessionForm, startDate: e.target.value })}
          error={Boolean(createSession.fieldErrors.startDate)}
          helperText={createSession.fieldErrors.startDate}
          slotProps={{ inputLabel: { shrink: true } }}
          required
        />
        <TextField
          label="End date"
          type="date"
          value={sessionForm.endDate}
          onChange={(e) => setSessionForm({ ...sessionForm, endDate: e.target.value })}
          error={Boolean(createSession.fieldErrors.endDate)}
          helperText={createSession.fieldErrors.endDate}
          slotProps={{ inputLabel: { shrink: true } }}
          required
        />
      </FormDialog>

      <FormDialog
        open={termFor !== null}
        title={`Add term to ${termFor?.name ?? ''}`}
        busy={createTerm.busy}
        error={createTerm.error}
        onClose={() => setTermFor(null)}
        onSubmit={() => createTerm.submit(undefined)}
      >
        <TextField
          select
          label="Term"
          value={termForm.name}
          onChange={(e) => setTermForm({ ...termForm, name: e.target.value as TermName })}
        >
          {termNames.map((n) => (
            <MenuItem key={n} value={n}>
              {n} term
            </MenuItem>
          ))}
        </TextField>
        <TextField
          label="Start date"
          type="date"
          value={termForm.startDate}
          onChange={(e) => setTermForm({ ...termForm, startDate: e.target.value })}
          slotProps={{ inputLabel: { shrink: true } }}
        />
        <TextField
          label="End date"
          type="date"
          value={termForm.endDate}
          onChange={(e) => setTermForm({ ...termForm, endDate: e.target.value })}
          error={Boolean(createTerm.fieldErrors.endDate)}
          helperText={createTerm.fieldErrors.endDate}
          slotProps={{ inputLabel: { shrink: true } }}
        />
      </FormDialog>
    </>
  )
}
