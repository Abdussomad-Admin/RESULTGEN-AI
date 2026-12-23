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
import type { ChildCard, ParentReportContent, ParentReportDraft, ParentReportSummary, RecommendationStatus } from '../../api/types'
import { runAiJob } from '../../api/aiJobs'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { formatScore } from '../../components/Pickers'
import { RecommendationsPage, StatusChip } from './AiReviewPages'

const lines = (text: string) => text.split('\n').map((l) => l.trim()).filter(Boolean)

/** The approved wording as a parent reads it. The child's first name is added here, never sent to the AI. */
export function ParentReportBody({ report, firstName }: { report: ParentReportContent; firstName: string }) {
  return (
    <Stack spacing={1.5}>
      <Typography variant="h6">{report.headline}</Typography>
      <Box>
        <Typography variant="subtitle2">What {firstName} did well</Typography>
        <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
          {report.strengths.map((s, i) => (
            <li key={i}><Typography variant="body2"><strong>{s.subject}{s.topic ? `: ${s.topic}` : ''}.</strong> {s.explanation}</Typography></li>
          ))}
        </Box>
      </Box>
      {report.areasToImprove.length > 0 && (
        <Box>
          <Typography variant="subtitle2">What {firstName} is working on</Typography>
          <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
            {report.areasToImprove.map((a, i) => (
              <li key={i}>
                <Typography variant="body2"><strong>{a.subject}: {a.topic}.</strong> {a.explanation}</Typography>
                <Typography variant="caption" color="text.secondary">{a.evidence}</Typography>
              </li>
            ))}
          </Box>
        </Box>
      )}
      <Box>
        <Typography variant="subtitle2">How you can help at home</Typography>
        <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
          {report.homeSupport.map((h, i) => <li key={i}><Typography variant="body2">{h}</Typography></li>)}
        </Box>
      </Box>
      {report.schoolSupport && (
        <Box>
          <Typography variant="subtitle2">What the school is doing</Typography>
          <Typography variant="body2">{report.schoolSupport}</Typography>
        </Box>
      )}
      <Typography variant="caption" color="text.secondary">{report.limitations}</Typography>
    </Stack>
  )
}

export function useParentReports(status?: RecommendationStatus) {
  return useQuery({
    queryKey: ['parent-reports', status ?? 'all'],
    queryFn: () => api<ParentReportSummary[]>(`/api/v1/ai/parent-reports${status ? `?status=${status}` : ''}`),
  })
}

/** Parent reports in the AI reviews list. */
export function ParentReportsTable({ status }: { status?: RecommendationStatus }) {
  const list = useParentReports(status)
  if (list.isLoading || list.error) return <QueryState isLoading={list.isLoading} error={list.error} />
  if (!list.data?.length) {
    return <Alert severity="info">No {status ? status.toLowerCase() : ''} parent reports. Open a student's insight page and choose "Draft parent report".</Alert>
  }
  return (
    <TableContainer component={Paper}>
      <Table size="small" aria-label="Parent reports">
        <TableHead>
          <TableRow>
            <TableCell>Student</TableCell>
            <TableCell>Headline</TableCell>
            <TableCell>Status</TableCell>
            <TableCell>Requested</TableCell>
            <TableCell />
          </TableRow>
        </TableHead>
        <TableBody>
          {list.data.map((r) => (
            <TableRow key={r.id} hover>
              <TableCell sx={{ whiteSpace: 'nowrap' }}>
                {r.studentName}
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.className} · {r.termLabel}</Typography>
              </TableCell>
              <TableCell sx={{ maxWidth: 480 }}>{r.headline}</TableCell>
              <TableCell><StatusChip status={r.status} /></TableCell>
              <TableCell sx={{ whiteSpace: 'nowrap' }}>
                {formatDate(r.createdAt)}
                {r.requestedBy && <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.requestedBy}</Typography>}
              </TableCell>
              <TableCell align="right">
                <Button component={RouterLink} to={`/ai-reviews/parent-reports/${r.id}`} size="small" variant={r.status === 'Pending' ? 'contained' : 'outlined'}>
                  {r.status === 'Pending' ? 'Review' : 'Open'}
                </Button>
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </TableContainer>
  )
}

/** "Draft parent report" on a student's insight page. */
export function DraftParentReportButton({ termId, studentId }: { termId: string; studentId: string }) {
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  async function draft() {
    setBusy(true)
    setError(null)
    try {
      const id = await runAiJob('/api/v1/ai/jobs/parent-reports', { termId, studentId })
      navigate(`/ai-reviews/parent-reports/${id}`)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Something went wrong.')
    } finally {
      setBusy(false)
    }
  }
  return (
    <Stack spacing={1} sx={{ alignItems: 'flex-end' }}>
      <Button variant="contained" onClick={() => void draft()} disabled={busy}>{busy ? 'Generating… (up to a minute)' : 'Draft parent report'}</Button>
      {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
    </Stack>
  )
}

export function ParentReportReviewPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: ['parent-report', id], queryFn: () => api<ParentReportDraft>(`/api/v1/ai/parent-reports/${id}`) })
  const [report, setReport] = useState<ParentReportContent | null>(null)
  const [note, setNote] = useState('')
  const [rejecting, setRejecting] = useState(false)
  const [busy, setBusy] = useState(false)
  const [errors, setErrors] = useState<string[]>([])
  const data = query.data

  useEffect(() => {
    if (data) setReport(structuredClone(data.editedReport ?? data.report))
  }, [data])

  const edited = data && report ? JSON.stringify(report) !== JSON.stringify(data.report) : false
  const readOnly = !data?.canReview

  async function decide(action: 'approve' | 'edit' | 'reject') {
    setBusy(true)
    setErrors([])
    try {
      await api(`/api/v1/ai/parent-reports/${id}/${action}`, 'POST', action === 'edit' ? { report, note: note || null } : { note: note || null })
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['parent-report', id] }),
        queryClient.invalidateQueries({ queryKey: ['parent-reports'] }),
        queryClient.invalidateQueries({ queryKey: ['learning-dashboard'] }),
      ])
      setRejecting(false)
    } catch (e) {
      if (e instanceof ApiError && e.problem.errors) setErrors(Object.values(e.problem.errors).flat())
      else setErrors([e instanceof Error ? e.message : 'Something went wrong.'])
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate('/ai-reviews')} sx={{ mb: 1 }}>All AI reviews</Button>
      <QueryState isLoading={query.isLoading} error={query.error} />
      {data && report && (
        <>
          <PageHeader
            title={`Parent report: ${data.info.studentName}`}
            subtitle={`${data.info.className} · ${data.info.termLabel} · drafted ${formatDate(data.info.createdAt)}${data.info.requestedBy ? ` for ${data.info.requestedBy}` : ''} · answered by ${data.model}${data.fallbackFromModel ? ` (backup: ${data.fallbackFromModel} was busy)` : ''} · prompt ${data.promptVersion}`}
            action={<StatusChip status={data.info.status} />}
          />
          {data.reviewedBy && (
            <Alert severity={data.info.status === 'Rejected' ? 'error' : 'success'} sx={{ mb: 2 }}>
              {data.info.status === 'Rejected' ? 'Rejected' : `Approved, so ${data.studentFirstName}'s parents can now read it under My children`} · by {data.reviewedBy} on {formatDate(data.reviewedAt)}
              {data.reviewNote ? `: "${data.reviewNote}"` : '.'}
            </Alert>
          )}
          {data.canReview && (
            <Alert severity="info" sx={{ mb: 2 }}>
              Parents see this only after you approve it. The AI was given the results below without {data.studentFirstName}'s name, class or school; the name is added only on this screen and the parent's.
            </Alert>
          )}
          {errors.length > 0 && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setErrors([])}>{errors.map((e) => <div key={e}>{e}</div>)}</Alert>}
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 2fr) minmax(0, 3fr)' }, alignItems: 'start' }}>
            <Card variant="outlined">
              <CardContent>
                <Typography variant="h6">Evidence the AI was given</Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                  "{data.evidence.classLevel}", {data.evidence.term} · term average {data.evidence.average === null ? '—' : `${formatScore(data.evidence.average)}%`} (no class position)
                </Typography>
                <Table size="small" aria-label="Published results">
                  <TableHead><TableRow><TableCell>Subject</TableCell><TableCell align="right">Total</TableCell><TableCell align="right">Grade</TableCell></TableRow></TableHead>
                  <TableBody>
                    {data.evidence.subjects.map((s) => (
                      <TableRow key={s.subject}><TableCell>{s.subject}</TableCell><TableCell align="right">{formatScore(s.total)}</TableCell><TableCell align="right">{s.grade ?? '—'}</TableCell></TableRow>
                    ))}
                  </TableBody>
                </Table>
                {[['Topics done well', data.evidence.strengths], ['Topics to work on', data.evidence.topicsToWorkOn]].map(([label, items]) => (
                  <Box key={label as string} sx={{ mt: 2 }}>
                    <Typography variant="subtitle2">{label as string}</Typography>
                    {(items as typeof data.evidence.strengths).length === 0 && <Typography variant="body2" color="text.secondary">None.</Typography>}
                    {(items as typeof data.evidence.strengths).map((t) => (
                      <Typography key={`${t.subject}-${t.topic}`} variant="body2">{t.subject}: {t.topic} · {formatScore(t.percent)}% from {t.assessmentCount} assessment(s)</Typography>
                    ))}
                  </Box>
                ))}
                <Box sx={{ mt: 2 }}>
                  <Typography variant="subtitle2">School support</Typography>
                  {data.evidence.schoolSupport.length === 0 && <Typography variant="body2" color="text.secondary">None approved.</Typography>}
                  {data.evidence.schoolSupport.map((s) => <Typography key={`${s.subject}-${s.topic}`} variant="body2">{s.subject}: {s.topic} · {s.whatTheSchoolIsDoing}</Typography>)}
                </Box>
              </CardContent>
            </Card>

            <Card variant="outlined">
              <CardContent>
                <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 1 }}>
                  <Typography variant="h6">{readOnly ? 'Report' : 'Report (editable)'}</Typography>
                  {data.editedReport && <Chip size="small" variant="outlined" label="Showing the reviewer's edited version" />}
                </Stack>
                <Stack spacing={2}>
                  <TextField label="Headline" value={report.headline} disabled={readOnly} onChange={(e) => setReport({ ...report, headline: e.target.value })} />
                  {report.strengths.map((s, i) => (
                    <TextField key={`s${i}`} multiline label={`Done well: ${s.subject}${s.topic ? `: ${s.topic}` : ''}`} value={s.explanation} disabled={readOnly}
                      onChange={(e) => setReport({ ...report, strengths: report.strengths.map((x, j) => (j === i ? { ...x, explanation: e.target.value } : x)) })} />
                  ))}
                  {report.areasToImprove.map((a, i) => (
                    <Stack key={`a${i}`} spacing={1}>
                      <TextField multiline label={`Working on: ${a.subject}: ${a.topic}`} value={a.explanation} disabled={readOnly}
                        onChange={(e) => setReport({ ...report, areasToImprove: report.areasToImprove.map((x, j) => (j === i ? { ...x, explanation: e.target.value } : x)) })} />
                      <TextField size="small" label="Evidence (marks)" value={a.evidence} disabled={readOnly}
                        onChange={(e) => setReport({ ...report, areasToImprove: report.areasToImprove.map((x, j) => (j === i ? { ...x, evidence: e.target.value } : x)) })} />
                    </Stack>
                  ))}
                  <TextField label="How you can help at home (one per line)" multiline minRows={2} value={report.homeSupport.join('\n')} disabled={readOnly}
                    onChange={(e) => setReport({ ...report, homeSupport: lines(e.target.value) })} />
                  {(report.schoolSupport !== null || data.evidence.schoolSupport.length > 0) && (
                    <TextField label="What the school is doing" multiline value={report.schoolSupport ?? ''} disabled={readOnly}
                      onChange={(e) => setReport({ ...report, schoolSupport: e.target.value || null })} />
                  )}
                  <TextField label="What these results cannot tell" multiline value={report.limitations} disabled={readOnly} onChange={(e) => setReport({ ...report, limitations: e.target.value })} />
                  <Divider />
                  <Typography variant="subtitle2">Preview as the parent will see it</Typography>
                  <Paper variant="outlined" sx={{ p: 2 }}><ParentReportBody report={report} firstName={data.studentFirstName} /></Paper>
                  {data.canReview && (
                    <>
                      <TextField label="Note for the record (optional)" value={note} onChange={(e) => setNote(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} />
                      <Stack direction="row" spacing={1.5} sx={{ justifyContent: 'flex-end' }}>
                        <Button color="error" variant="outlined" onClick={() => setRejecting(true)} disabled={busy}>Reject</Button>
                        {edited
                          ? <Button variant="contained" onClick={() => void decide('edit')} disabled={busy}>Save edits and approve</Button>
                          : <Button variant="contained" onClick={() => void decide('approve')} disabled={busy}>Approve for parents</Button>}
                      </Stack>
                    </>
                  )}
                </Stack>
              </CardContent>
            </Card>
          </Box>
          <Dialog open={rejecting} onClose={() => setRejecting(false)} fullWidth maxWidth="sm">
            <DialogTitle>Reject this report?</DialogTitle>
            <DialogContent>
              <TextField autoFocus fullWidth multiline minRows={2} sx={{ mt: 1 }} label="Why? (required)" value={note} onChange={(e) => setNote(e.target.value)} />
            </DialogContent>
            <DialogActions>
              <Button onClick={() => setRejecting(false)}>Cancel</Button>
              <Button color="error" variant="contained" disabled={busy || !note.trim()} onClick={() => void decide('reject')}>Reject</Button>
            </DialogActions>
          </Dialog>
        </>
      )}
    </>
  )
}

export function useMyChildren() {
  return useQuery({ queryKey: ['my-children'], queryFn: () => api<ChildCard[]>('/api/v1/my-children') })
}

/** One child: latest published average, active support and (optionally) the full approved report. */
export function ChildCardView({ child, full }: { child: ChildCard; full?: boolean }) {
  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'baseline', mb: 1 }}>
          <Box>
            <Typography variant="h6">{child.fullName}</Typography>
            <Typography variant="body2" color="text.secondary">{child.className ?? ''}</Typography>
          </Box>
          <Box sx={{ textAlign: 'right' }}>
            <Typography variant="h5">{child.latestAverage === null ? '—' : `${formatScore(child.latestAverage)}%`}</Typography>
            <Typography variant="caption" color="text.secondary">{child.latestTermLabel ? `average, ${child.latestTermLabel}` : 'no published results yet'}</Typography>
          </Box>
        </Stack>
        {child.activeSupport.length > 0 && (
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1, mb: 1.5 }}>
            {[...new Set(child.activeSupport.map((s) => `${s.subject}, ${s.topic}`))].map((label) => (
              <Chip key={label} size="small" color="info" variant="outlined" label={`School support: ${label}`} />
            ))}
          </Stack>
        )}
        {child.report ? (
          full ? (
            <>
              <Typography variant="caption" color="text.secondary">{child.report.termLabel} report, approved by the school {formatDate(child.report.approvedAt)}</Typography>
              <Box sx={{ mt: 1 }}><ParentReportBody report={child.report.report} firstName={child.firstName} /></Box>
            </>
          ) : (
            <>
              <Typography variant="body2">{child.report.report.headline}</Typography>
              <Button component={RouterLink} to="/my-children" size="small" sx={{ mt: 1 }}>Read the full report</Button>
            </>
          )
        ) : (
          <Typography variant="body2" color="text.secondary">No report from the school yet.</Typography>
        )}
      </CardContent>
    </Card>
  )
}

export function MyChildrenPage() {
  const children = useMyChildren()
  return (
    <>
      <PageHeader title="My children" subtitle="Reports written with the help of AI and checked and approved by your child's teacher." />
      <QueryState isLoading={children.isLoading} error={children.error} />
      <Stack spacing={2}>
        {children.data?.map((c) => <ChildCardView key={c.studentId} child={c} full />)}
      </Stack>
    </>
  )
}

/** AI reviews: intervention plans, then parent reports. */
export function AllAiReviewsPage() {
  const [filter, setFilter] = useState<RecommendationStatus | 'all'>('Pending')
  return (
    <>
      <RecommendationsPage />
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mt: 4, mb: 1.5, flexWrap: 'wrap', rowGap: 1 }}>
        <Typography variant="h5">Parent reports</Typography>
        <ToggleButtonGroup size="small" exclusive value={filter} onChange={(_, v) => v && setFilter(v)} aria-label="Parent report status filter">
          <ToggleButton value="Pending">Pending</ToggleButton>
          <ToggleButton value="Approved">Approved</ToggleButton>
          <ToggleButton value="Edited">Edited</ToggleButton>
          <ToggleButton value="Rejected">Rejected</ToggleButton>
          <ToggleButton value="all">All</ToggleButton>
        </ToggleButtonGroup>
      </Stack>
      <ParentReportsTable status={filter === 'all' ? undefined : filter} />
    </>
  )
}
