import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams } from 'react-router'
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Link,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import { ApiError, api } from '../../api/client'
import type { Intervention, InterventionStatus, InterventionSummary, OutcomeCategory } from '../../api/types'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { formatScore } from '../../components/Pickers'

const statusColor: Record<InterventionStatus, 'default' | 'info' | 'success'> = { Planned: 'default', Active: 'info', Completed: 'success' }

export const signedPoints = (value: number | null | undefined) =>
  value === null || value === undefined ? '—' : `${value > 0 ? '+' : ''}${formatScore(value)} pts`

const categoryLabel: Record<OutcomeCategory, { label: string; color: 'success' | 'default' | 'warning' | 'info' }> = {
  Improved: { label: 'Improved', color: 'success' },
  Same: { label: 'About the same', color: 'default' },
  Declined: { label: 'Declined', color: 'warning' },
  NoReassessment: { label: 'Not reassessed yet', color: 'info' },
  NoBaseline: { label: 'No baseline', color: 'info' },
}

/** One line a teacher can read at a glance: "3 of 6 reassessed · median +12 pts · 2 improved, 1 same". */
export function ChangeLine({ s }: { s: InterventionSummary }) {
  if (s.reassessed === 0) return <>No reassessment yet · {s.studentCount} students</>
  return (
    <>
      Measured change: median {signedPoints(s.medianChange)} ({s.reassessed} of {s.studentCount} reassessed) · {s.improved} improved,{' '}
      {s.same} about the same, {s.declined} declined
    </>
  )
}

export function InterventionsPage() {
  const [filter, setFilter] = useState<InterventionStatus | 'all'>('Active')
  const list = useQuery({
    queryKey: ['interventions', filter],
    queryFn: () => api<InterventionSummary[]>(`/api/v1/interventions${filter === 'all' ? '' : `?status=${filter}`}`),
  })

  return (
    <>
      <PageHeader
        title="Interventions"
        subtitle="Support groups for a topic, with each student's starting point frozen and the measured change after a reassessment. A measured change is not proof that the support caused it."
      />
      <ToggleButtonGroup size="small" exclusive value={filter} onChange={(_, v) => v && setFilter(v)} sx={{ mb: 2 }} aria-label="Status filter">
        <ToggleButton value="Active">Active</ToggleButton>
        <ToggleButton value="Planned">Planned</ToggleButton>
        <ToggleButton value="Completed">Completed</ToggleButton>
        <ToggleButton value="all">All</ToggleButton>
      </ToggleButtonGroup>
      <QueryState isLoading={list.isLoading} error={list.error} />
      {list.data?.length === 0 && (
        <Alert severity="info">
          No interventions here. Approve an AI plan under <Link component={RouterLink} to="/ai-reviews">AI reviews</Link> and choose "Create interventions".
        </Alert>
      )}
      <Stack spacing={1.5}>
        {list.data?.map((s) => (
          <Card key={s.id} variant="outlined">
            <CardContent>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
                <Box>
                  <Typography variant="subtitle1" sx={{ fontWeight: 600 }}>{s.title}</Typography>
                  <Typography variant="body2" color="text.secondary">
                    {s.className} · {s.subjectName}: {s.topicName} · from {formatDate(s.startDate)}{s.endDate ? ` to ${formatDate(s.endDate)}` : ''}
                  </Typography>
                  <Typography variant="body2" sx={{ mt: 0.5 }}><ChangeLine s={s} /></Typography>
                </Box>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                  <Chip size="small" color={statusColor[s.status]} label={s.status} />
                  <Button component={RouterLink} to={`/interventions/${s.id}`} size="small" variant="outlined">Open</Button>
                </Stack>
              </Stack>
            </CardContent>
          </Card>
        ))}
      </Stack>
    </>
  )
}

export function InterventionDetailPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: ['intervention', id], queryFn: () => api<Intervention>(`/api/v1/interventions/${id}`) })
  const [dialog, setDialog] = useState(false)
  const [maxScore, setMaxScore] = useState('20')
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const data = query.data

  async function recordReassessment() {
    setBusy(true)
    setError(null)
    try {
      const created = await api<{ assessmentId: string }>(`/api/v1/interventions/${id}/reassessments`, 'POST', { maxScore: Number(maxScore), date })
      navigate(`/assessments/${created.assessmentId}`)
    } catch (e) {
      setError(e instanceof ApiError ? Object.values(e.fieldErrors()).join(' ') || e.message : 'Something went wrong.')
    } finally {
      setBusy(false)
    }
  }

  async function setStatus(status: InterventionStatus) {
    await api(`/api/v1/interventions/${id}/status`, 'PUT', { status })
    await queryClient.invalidateQueries({ queryKey: ['intervention', id] })
    await queryClient.invalidateQueries({ queryKey: ['interventions'] })
  }

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate('/interventions')} sx={{ mb: 1 }}>All interventions</Button>
      <QueryState isLoading={query.isLoading} error={query.error} />
      {data && (
        <>
          <PageHeader
            title={data.info.title}
            subtitle={`${data.info.className} · ${data.info.subjectName}: ${data.info.topicName} · ${data.info.termLabel} · started ${formatDate(data.info.startDate)}${data.createdBy ? ` by ${data.createdBy}` : ''}`}
            action={
              <TextField select size="small" label="Status" value={data.info.status} onChange={(e) => void setStatus(e.target.value as InterventionStatus)} sx={{ minWidth: 150 }}>
                <MenuItem value="Planned">Planned</MenuItem>
                <MenuItem value="Active">Active</MenuItem>
                <MenuItem value="Completed">Completed</MenuItem>
              </TextField>
            }
          />
          {data.description && <Typography variant="body2" sx={{ mb: 2 }}>{data.description}</Typography>}

          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: 'repeat(4, minmax(0, 1fr))' }, mb: 2 }}>
            {[
              { label: 'Median change', value: signedPoints(data.info.medianChange) },
              { label: 'Average change', value: signedPoints(data.info.averageChange) },
              { label: 'Reassessed', value: `${data.info.reassessed} of ${data.info.studentCount}` },
              { label: 'Improved · same · declined', value: `${data.info.improved} · ${data.info.same} · ${data.info.declined}` },
            ].map((k) => (
              <Card key={k.label} variant="outlined">
                <CardContent>
                  <Typography variant="caption" color="text.secondary">{k.label}</Typography>
                  <Typography variant="h5">{k.value}</Typography>
                </CardContent>
              </Card>
            ))}
          </Box>

          <Alert severity="warning" sx={{ mb: 2 }}>
            <Typography variant="subtitle2">Read this as a measured change, not proof the support worked</Typography>
            <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
              {data.caveats.map((c) => <li key={c}><Typography variant="body2">{c}</Typography></li>)}
            </Box>
            <Typography variant="caption">"About the same" means within ±5 percentage points.</Typography>
          </Alert>

          <TableContainer component={Paper} sx={{ mb: 2 }}>
            <Table size="small" aria-label="Students and measured change">
              <TableHead>
                <TableRow>
                  <TableCell>Student</TableCell>
                  <TableCell align="right">Baseline (frozen)</TableCell>
                  <TableCell align="right">Reassessment</TableCell>
                  <TableCell align="right">Change</TableCell>
                  <TableCell>Result</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {data.students.map((s) => (
                  <TableRow key={s.studentId}>
                    <TableCell>
                      <Link component={RouterLink} to={`/insights/students/${data.info.termId}/${s.studentId}`} underline="hover">{s.name}</Link>
                      <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{s.admissionNumber}</Typography>
                    </TableCell>
                    <TableCell align="right">
                      {s.baselinePercent === null ? '—' : `${formatScore(s.baselinePercent)}%`}
                      <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>from {s.baselineAssessmentCount} assessment(s)</Typography>
                    </TableCell>
                    <TableCell align="right">{s.latestPercent === null ? '—' : `${formatScore(s.latestPercent)}%`}</TableCell>
                    <TableCell align="right">{signedPoints(s.changePoints)}</TableCell>
                    <TableCell><Chip size="small" variant="outlined" color={categoryLabel[s.category].color} label={categoryLabel[s.category].label} /></TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>

          <Card variant="outlined">
            <CardContent>
              <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1 }}>
                <Typography variant="h6">Reassessments</Typography>
                <Button variant="contained" onClick={() => setDialog(true)}>Record reassessment</Button>
              </Stack>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                A reassessment is a diagnostic check on {data.info.topicName}. It never counts toward term results.
              </Typography>
              {data.reassessments.length === 0 && <Typography variant="body2">None yet.</Typography>}
              {data.reassessments.map((r) => (
                <Stack key={r.assessmentId} direction="row" spacing={1} sx={{ alignItems: 'center', py: 0.5 }}>
                  <Typography variant="body2" sx={{ flex: 1 }}>
                    {r.title} · {formatDate(r.date)} · out of {formatScore(r.topicMaxScore)} · {r.studentsScored} of {data.info.studentCount} scored
                  </Typography>
                  <Button size="small" component={RouterLink} to={`/assessments/${r.assessmentId}`}>Enter scores</Button>
                </Stack>
              ))}
            </CardContent>
          </Card>

          <Dialog open={dialog} onClose={() => setDialog(false)} fullWidth maxWidth="xs">
            <DialogTitle>Record a reassessment</DialogTitle>
            <DialogContent>
              <Stack spacing={2} sx={{ mt: 1 }}>
                {error && <Alert severity="error">{error}</Alert>}
                <TextField label="Marked out of" type="number" value={maxScore} onChange={(e) => setMaxScore(e.target.value)} slotProps={{ htmlInput: { min: 1, max: 100 } }} />
                <TextField label="Date" type="date" value={date} onChange={(e) => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
              </Stack>
            </DialogContent>
            <DialogActions>
              <Button onClick={() => setDialog(false)}>Cancel</Button>
              <Button variant="contained" disabled={busy} onClick={() => void recordReassessment()}>Create and enter scores</Button>
            </DialogActions>
          </Dialog>
        </>
      )}
    </>
  )
}
