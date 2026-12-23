import { useEffect, useState } from 'react'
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
  Divider,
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
import type { InterventionItem, InterventionPlan, Recommendation, RecommendationStatus, RecommendationSummary } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { formatScore } from '../../components/Pickers'

const statusColor: Record<RecommendationStatus, 'warning' | 'success' | 'info' | 'error'> = {
  Pending: 'warning',
  Approved: 'success',
  Edited: 'info',
  Rejected: 'error',
}

export function StatusChip({ status }: { status: RecommendationStatus }) {
  return <Chip size="small" color={statusColor[status]} label={status === 'Edited' ? 'Edited and approved' : status} />
}

export function useRecommendations(status?: RecommendationStatus) {
  return useQuery({
    queryKey: ['recommendations', status ?? 'all'],
    queryFn: () => api<RecommendationSummary[]>(`/api/v1/ai/recommendations${status ? `?status=${status}` : ''}`),
  })
}

export function RecommendationsPage() {
  const [filter, setFilter] = useState<RecommendationStatus | 'all'>('Pending')
  const list = useRecommendations(filter === 'all' ? undefined : filter)

  return (
    <>
      <PageHeader
        title="AI reviews"
        subtitle="Every AI suggestion waits here until a teacher or admin approves, edits or rejects it. Nothing reaches students or parents before that."
      />
      <ToggleButtonGroup size="small" exclusive value={filter} onChange={(_, v) => v && setFilter(v)} sx={{ mb: 2 }} aria-label="Status filter">
        <ToggleButton value="Pending">Pending</ToggleButton>
        <ToggleButton value="Approved">Approved</ToggleButton>
        <ToggleButton value="Edited">Edited</ToggleButton>
        <ToggleButton value="Rejected">Rejected</ToggleButton>
        <ToggleButton value="all">All</ToggleButton>
      </ToggleButtonGroup>
      <QueryState isLoading={list.isLoading} error={list.error} />
      {list.data?.length === 0 && (
        <Alert severity="info">
          No {filter === 'all' ? '' : filter.toLowerCase()} recommendations. Open <Link component={RouterLink} to="/insights">Learning insights</Link> and choose "Suggest interventions".
        </Alert>
      )}
      {list.data && list.data.length > 0 && (
        <TableContainer component={Paper}>
          <Table size="small" aria-label="AI recommendations">
            <TableHead>
              <TableRow>
                <TableCell>Class and subject</TableCell>
                <TableCell>Summary</TableCell>
                <TableCell>Status</TableCell>
                <TableCell>Requested</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {list.data.map((r) => (
                <TableRow key={r.id} hover>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>
                    {r.className} · {r.subjectName}
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.termLabel}</Typography>
                  </TableCell>
                  <TableCell sx={{ maxWidth: 480 }}>{r.summary}</TableCell>
                  <TableCell><StatusChip status={r.status} /></TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>
                    {formatDate(r.createdAt)}
                    {r.requestedBy && <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.requestedBy}</Typography>}
                  </TableCell>
                  <TableCell align="right">
                    <Button component={RouterLink} to={`/ai-reviews/${r.id}`} size="small" variant={r.status === 'Pending' ? 'contained' : 'outlined'}>
                      {r.status === 'Pending' ? 'Review' : 'Open'}
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </>
  )
}

const lines = (text: string) => text.split('\n').map((l) => l.trim()).filter(Boolean)

/** Evidence on one side, the editable plan on the other, Approve / Save edits / Reject. */
export function RecommendationReviewPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const rec = useQuery({ queryKey: ['recommendation', id], queryFn: () => api<Recommendation>(`/api/v1/ai/recommendations/${id}`) })
  const [plan, setPlan] = useState<InterventionPlan | null>(null)
  const [note, setNote] = useState('')
  const [rejecting, setRejecting] = useState(false)
  const [busy, setBusy] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  const data = rec.data
  useEffect(() => {
    if (data) setPlan(structuredClone(data.editedPlan ?? data.plan))
  }, [data])

  const names = new Map((data?.students ?? []).map((s) => [s.code, s]))
  const nameOf = (code: string) => names.get(code)?.name ?? code
  const edited = data && plan ? JSON.stringify(plan) !== JSON.stringify(data.plan) : false

  function updateItem(index: number, change: Partial<InterventionItem>) {
    setPlan((p) => (p ? { ...p, interventions: p.interventions.map((it, i) => (i === index ? { ...it, ...change } : it)) } : p))
  }

  async function decide(action: 'approve' | 'edit' | 'reject') {
    setBusy(true)
    setErrors([])
    try {
      const body = action === 'edit' ? { plan, note: note || null } : { note: note || null }
      await api(`/api/v1/ai/recommendations/${id}/${action}`, 'POST', body)
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['recommendation', id] }),
        queryClient.invalidateQueries({ queryKey: ['recommendations'] }),
      ])
      setRejecting(false)
    } catch (e) {
      if (e instanceof ApiError && e.problem.errors) setErrors(Object.values(e.problem.errors).flat())
      else setErrors([e instanceof Error ? e.message : 'Something went wrong.'])
    } finally {
      setBusy(false)
    }
  }

  const readOnly = !data?.canReview
  const { can } = useAuth()
  const [creating, setCreating] = useState(false)
  const [startDialog, setStartDialog] = useState(false)
  const [startDate, setStartDate] = useState('')
  const [termDates, setTermDates] = useState<{ termStart: string | null; termEnd: string | null } | null>(null)

  async function openStartDialog() {
    if (!data) return
    try {
      const d = await api<{ startDate: string; termStart: string | null; termEnd: string | null }>(`/api/v1/interventions/default-start/${data.info.termId}`)
      setStartDate(d.startDate)
      setTermDates({ termStart: d.termStart, termEnd: d.termEnd })
      setStartDialog(true)
    } catch (e) {
      setErrors([e instanceof Error ? e.message : 'Something went wrong.'])
    }
  }

  async function createInterventions() {
    setCreating(true)
    setErrors([])
    try {
      await api(`/api/v1/interventions/from-recommendation/${id}`, 'POST', { startDate: startDate || null })
      setStartDialog(false)
      await queryClient.invalidateQueries({ queryKey: ['interventions'] })
      navigate('/interventions')
    } catch (e) {
      if (e instanceof ApiError && e.problem.errors) setErrors(Object.values(e.problem.errors).flat())
      else setErrors([e instanceof Error ? e.message : 'Something went wrong.'])
      setStartDialog(false)
    } finally {
      setCreating(false)
    }
  }

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate('/ai-reviews')} sx={{ mb: 1 }}>All AI reviews</Button>
      <QueryState isLoading={rec.isLoading} error={rec.error} />
      {data && plan && (
        <>
          <PageHeader
            title={`Intervention plan: ${data.info.className} · ${data.info.subjectName}`}
            subtitle={`${data.info.termLabel} · suggested ${formatDate(data.info.createdAt)}${data.info.requestedBy ? ` for ${data.info.requestedBy}` : ''} · answered by ${data.model}${data.fallbackFromModel ? ` (backup: ${data.fallbackFromModel} was busy)` : ''} · prompt ${data.promptVersion}`}
            action={<StatusChip status={data.info.status} />}
          />
          {data.reviewedBy && (
            <Alert severity={data.info.status === 'Rejected' ? 'error' : 'success'} sx={{ mb: 2 }}>
              {data.info.status === 'Rejected' ? 'Rejected' : 'Approved'} by {data.reviewedBy} on {formatDate(data.reviewedAt)}
              {data.reviewNote ? `: "${data.reviewNote}"` : '.'}
            </Alert>
          )}
          {(data.info.status === 'Approved' || data.info.status === 'Edited') && can('interventions.manage') && (
            <Alert severity="info" sx={{ mb: 2 }} action={
              <Button color="inherit" variant="outlined" size="small" disabled={creating} onClick={() => void openStartDialog()}>Create interventions</Button>
            }>
              Turn each item of this approved plan into an intervention. Each student's current topic figure is frozen as the baseline.
            </Alert>
          )}
          {data.canReview && (
            <Alert severity="info" sx={{ mb: 2 }}>
              This is an AI suggestion. Check it against the evidence, change anything you disagree with, then approve or reject it. Student codes are shown with names here; the AI only ever saw the codes.
            </Alert>
          )}
          {errors.length > 0 && (
            <Alert severity="error" sx={{ mb: 2 }} onClose={() => setErrors([])}>
              {errors.map((e) => <div key={e}>{e}</div>)}
            </Alert>
          )}
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 2fr) minmax(0, 3fr)' }, alignItems: 'start' }}>
            <Card variant="outlined">
              <CardContent>
                <Typography variant="h6">Evidence the AI was given</Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                  Gap threshold {data.evidence.thresholdPercent}% · {data.evidence.classSize} students
                </Typography>
                <Table size="small" aria-label="Topic averages">
                  <TableHead>
                    <TableRow><TableCell>Topic</TableCell><TableCell align="right">Class average</TableCell><TableCell align="right">Below threshold</TableCell></TableRow>
                  </TableHead>
                  <TableBody>
                    {data.evidence.topics.map((t) => (
                      <TableRow key={t.topic}>
                        <TableCell>{t.topic}</TableCell>
                        <TableCell align="right">{t.classAverageMastery === null ? '—' : `${formatScore(t.classAverageMastery)}%`}</TableCell>
                        <TableCell align="right">{t.studentsBelowThreshold} of {t.studentsWithData}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
                {data.evidence.weakTopics.map((w) => (
                  <Box key={w.topic} sx={{ mt: 2 }}>
                    <Typography variant="subtitle2">{w.topic}: students below {data.evidence.thresholdPercent}%</Typography>
                    <Stack spacing={0.25} sx={{ mt: 0.5 }}>
                      {w.studentsBelowThreshold.map((s) => {
                        const student = names.get(s.student)
                        return (
                          <Typography key={s.student} variant="body2">
                            {student ? (
                              <Link component={RouterLink} to={`/insights/students/${data.info.termId}/${student.studentId}`} underline="hover">{student.name}</Link>
                            ) : s.student}{' '}
                            <Typography component="span" variant="caption" color="text.secondary">({s.student})</Typography>
                            {' '}· {formatScore(s.mastery)}% from {s.assessmentCount} assessment(s){s.limitedEvidence ? ' · limited evidence' : ''}
                          </Typography>
                        )
                      })}
                    </Stack>
                  </Box>
                ))}
              </CardContent>
            </Card>

            <Card variant="outlined">
              <CardContent>
                <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1 }}>
                  <Typography variant="h6">{readOnly ? 'Plan' : 'Plan (editable)'}</Typography>
                  {data.editedPlan && <Chip size="small" variant="outlined" label="Showing the reviewer's edited version" />}
                </Stack>
                <Stack spacing={2}>
                  <TextField label="Summary" multiline minRows={2} value={plan.summary} disabled={readOnly}
                    onChange={(e) => setPlan({ ...plan, summary: e.target.value })} slotProps={{ htmlInput: { maxLength: 600 } }} />
                  {plan.interventions.map((item, index) => (
                    <Box key={index} sx={{ border: 1, borderColor: 'divider', borderRadius: 2, p: 2 }}>
                      <Stack spacing={1.5}>
                        <TextField label={`Intervention ${index + 1}`} value={item.title} disabled={readOnly} onChange={(e) => updateItem(index, { title: e.target.value })} />
                        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
                          <TextField label="Topic" value={item.targetTopic} disabled sx={{ flex: 1 }} />
                          <TextField select label="Grouping" value={item.grouping} disabled={readOnly} sx={{ minWidth: 160 }}
                            onChange={(e) => updateItem(index, { grouping: e.target.value as InterventionItem['grouping'] })}>
                            <MenuItem value="whole-class">Whole class</MenuItem>
                            <MenuItem value="small-group">Small group</MenuItem>
                            <MenuItem value="individual">Individual</MenuItem>
                          </TextField>
                          <TextField type="number" label="Weeks" value={item.durationWeeks} disabled={readOnly} sx={{ width: 100 }}
                            slotProps={{ htmlInput: { min: 1, max: 6 } }} onChange={(e) => updateItem(index, { durationWeeks: Number(e.target.value) })} />
                          <TextField select label="Confidence" value={item.confidence} disabled={readOnly} sx={{ minWidth: 130 }}
                            onChange={(e) => updateItem(index, { confidence: e.target.value as InterventionItem['confidence'] })}>
                            <MenuItem value="low">Low</MenuItem>
                            <MenuItem value="medium">Medium</MenuItem>
                            <MenuItem value="high">High</MenuItem>
                          </TextField>
                        </Stack>
                        {item.targetStudents.length > 0 && (
                          <Stack direction="row" spacing={0.75} sx={{ flexWrap: 'wrap', rowGap: 0.75 }} aria-label="Target students">
                            {item.targetStudents.map((code) => (
                              <Chip key={code} size="small" label={`${nameOf(code)} (${code})`}
                                onDelete={readOnly ? undefined : () => updateItem(index, { targetStudents: item.targetStudents.filter((c) => c !== code) })} />
                            ))}
                          </Stack>
                        )}
                        <TextField label="Activities (one per line)" multiline minRows={2} value={item.activities.join('\n')} disabled={readOnly}
                          onChange={(e) => updateItem(index, { activities: lines(e.target.value) })} />
                        <TextField label="How to reassess" value={item.howToReassess} disabled={readOnly} onChange={(e) => updateItem(index, { howToReassess: e.target.value })} />
                        <TextField label="Rationale (cites the evidence)" multiline value={item.rationale} disabled={readOnly} onChange={(e) => updateItem(index, { rationale: e.target.value })} />
                      </Stack>
                    </Box>
                  ))}
                  <TextField label="Limitations" multiline value={plan.limitations} disabled={readOnly} onChange={(e) => setPlan({ ...plan, limitations: e.target.value })} />
                  {data.canReview && (
                    <>
                      <Divider />
                      <TextField label="Note for the record (optional)" value={note} onChange={(e) => setNote(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} />
                      <Stack direction="row" spacing={1.5} sx={{ justifyContent: 'flex-end', flexWrap: 'wrap', rowGap: 1 }}>
                        <Button color="error" variant="outlined" onClick={() => setRejecting(true)} disabled={busy}>Reject</Button>
                        {edited ? (
                          <Button variant="contained" onClick={() => decide('edit')} disabled={busy}>Save edits and approve</Button>
                        ) : (
                          <Button variant="contained" onClick={() => decide('approve')} disabled={busy}>Approve</Button>
                        )}
                      </Stack>
                    </>
                  )}
                </Stack>
              </CardContent>
            </Card>
          </Box>
          <Dialog open={startDialog} onClose={() => setStartDialog(false)} fullWidth maxWidth="xs">
            <DialogTitle>When does the support start?</DialogTitle>
            <DialogContent>
              <Typography variant="body2" sx={{ mb: 2 }}>
                Each student's baseline uses only assessments dated before this day, so work done during the support never counts as the starting point.
                {termDates?.termEnd ? ` The term ends ${formatDate(termDates.termEnd)}.` : ''}
              </Typography>
              <TextField fullWidth type="date" label="Start date" value={startDate} onChange={(e) => setStartDate(e.target.value)}
                slotProps={{ inputLabel: { shrink: true } }} />
            </DialogContent>
            <DialogActions>
              <Button onClick={() => setStartDialog(false)}>Cancel</Button>
              <Button variant="contained" disabled={creating || !startDate} onClick={() => void createInterventions()}>Create interventions</Button>
            </DialogActions>
          </Dialog>
          <Dialog open={rejecting} onClose={() => setRejecting(false)} fullWidth maxWidth="sm">
            <DialogTitle>Reject this plan?</DialogTitle>
            <DialogContent>
              <TextField autoFocus fullWidth multiline minRows={2} sx={{ mt: 1 }} label="Why? (required)" value={note} onChange={(e) => setNote(e.target.value)} />
            </DialogContent>
            <DialogActions>
              <Button onClick={() => setRejecting(false)}>Cancel</Button>
              <Button color="error" variant="contained" disabled={busy || !note.trim()} onClick={() => decide('reject')}>Reject</Button>
            </DialogActions>
          </Dialog>
        </>
      )}
    </>
  )
}
