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
import type { LearningPath, LearningPathContent, LearningPathSummary, LearningPathView, OrchestrationRun, PathWeek, RecommendationStatus } from '../../api/types'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { formatScore } from '../../components/Pickers'
import { QueryState } from '../../components/QueryState'
import { StatusChip } from '../insights/AiReviewPages'

const difficultyLabel: Record<PathWeek['difficulty'], string> = { foundation: 'Basics', building: 'Class level', stretch: 'Challenge' }

/** The path as a student or parent reads it. */
export function PathWeeks({ content }: { content: LearningPathContent }) {
  return (
    <Stack spacing={2}>
      <Typography variant="body1">{content.summary}</Typography>
      {content.weeks.map((w) => (
        <Card key={w.week} variant="outlined">
          <CardContent>
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 1 }}>
              <Typography variant="h6">Week {w.week}: {w.topic}</Typography>
              <Chip size="small" variant="outlined" label={difficultyLabel[w.difficulty]} />
            </Stack>
            <Typography variant="body2" sx={{ mb: 1 }}><strong>Goal:</strong> {w.objective}</Typography>
            {([['Activities', w.activities], ['Practice questions', w.practiceQuestions], ['What you need', w.resources]] as const).map(([label, items]) => (
              <Box key={label} sx={{ mb: 1 }}>
                <Typography variant="subtitle2">{label}</Typography>
                <Box component="ul" sx={{ m: 0, pl: 2.5 }}>{items.map((x) => <li key={x}><Typography variant="body2">{x}</Typography></li>)}</Box>
              </Box>
            ))}
            <Typography variant="body2"><strong>Target for the week:</strong> {w.target}</Typography>
          </CardContent>
        </Card>
      ))}
      <Typography variant="body2" color="text.secondary">{content.limitations}</Typography>
    </Stack>
  )
}

export function LearningPathsPage() {
  const [filter, setFilter] = useState<RecommendationStatus | 'all'>('all')
  const list = useQuery({
    queryKey: ['learning-paths', filter],
    queryFn: () => api<LearningPathSummary[]>(`/api/v1/ai/learning-paths${filter === 'all' ? '' : `?status=${filter}`}`),
  })
  return (
    <>
      <PageHeader
        title="Learning paths"
        subtitle="A weekly plan for one student and subject. Our software picks the topics, their order and the difficulty; the AI writes the activities. Parents see a path only after you approve it."
      />
      <ToggleButtonGroup size="small" exclusive value={filter} onChange={(_, v) => v && setFilter(v)} sx={{ mb: 2 }} aria-label="Status filter">
        <ToggleButton value="all">All</ToggleButton>
        <ToggleButton value="Pending">To review</ToggleButton>
        <ToggleButton value="Approved">Approved</ToggleButton>
        <ToggleButton value="Edited">Edited</ToggleButton>
        <ToggleButton value="Rejected">Rejected</ToggleButton>
      </ToggleButtonGroup>
      <QueryState isLoading={list.isLoading} error={list.error} />
      {list.data?.length === 0 && (
        <Alert severity="info">No learning paths here. Open a student under Learning insights and choose "Draft learning path", or start a class review under AI orchestration.</Alert>
      )}
      {list.data && list.data.length > 0 && (
        <TableContainer component={Paper}>
          <Table size="small" aria-label="Learning paths">
            <TableHead>
              <TableRow><TableCell>Student</TableCell><TableCell>Subject and topics</TableCell><TableCell>Length</TableCell><TableCell>Reassess on</TableCell><TableCell>Status</TableCell><TableCell /></TableRow>
            </TableHead>
            <TableBody>
              {list.data.map((p) => (
                <TableRow key={p.id} hover>
                  <TableCell>{p.studentName}<Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{p.className} · {p.termLabel}</Typography></TableCell>
                  <TableCell>{p.subjectName}: {p.topics.join(', ')}</TableCell>
                  <TableCell>{p.weeks} weeks</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{formatDate(p.reassessmentDate)}</TableCell>
                  <TableCell>
                    <StatusChip status={p.status} />
                    {(p.status === 'Approved' || p.status === 'Edited') && <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>Student has done {p.itemsDone} of {p.itemsTotal}</Typography>}
                  </TableCell>
                  <TableCell align="right">
                    <Button component={RouterLink} to={`/learning-paths/${p.id}`} size="small" variant={p.status === 'Pending' ? 'contained' : 'outlined'}>{p.status === 'Pending' ? 'Review' : 'Open'}</Button>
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

/** "Draft learning path" for one student and subject; opens the run so the teacher can follow it. */
export function DraftLearningPathButton({ termId, studentId, subjectId }: { termId: string; studentId: string; subjectId: string }) {
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  async function draft() {
    setBusy(true)
    setError(null)
    try {
      const run = await api<OrchestrationRun>('/api/v1/ai/orchestration/runs', 'POST', { workflow: 'StudentLearningPath', termId, studentId, subjectId })
      navigate(`/orchestration/${run.info.id}`)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Something went wrong.')
      setBusy(false)
    }
  }
  return (
    <Box sx={{ mt: 1.5 }}>
      <Button size="small" variant="outlined" onClick={() => void draft()} disabled={busy}>{busy ? 'Starting…' : 'Draft learning path'}</Button>
      {error && <Alert severity="info" sx={{ mt: 1 }} onClose={() => setError(null)}>{error}</Alert>}
    </Box>
  )
}

const lines = (text: string) => text.split('\n')
const tidy = (content: LearningPathContent): LearningPathContent => {
  const clean = (items: string[]) => items.map((x) => x.trim()).filter(Boolean)
  return { ...content, weeks: content.weeks.map((w) => ({ ...w, activities: clean(w.activities), practiceQuestions: clean(w.practiceQuestions), resources: clean(w.resources) })) }
}

export function LearningPathReviewPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const query = useQuery({ queryKey: ['learning-path', id], queryFn: () => api<LearningPath>(`/api/v1/ai/learning-paths/${id}`) })
  const data = query.data
  const [content, setContent] = useState<LearningPathContent | null>(null)
  const [date, setDate] = useState('')
  const [editing, setEditing] = useState(false)
  const [note, setNote] = useState('')
  const [rejecting, setRejecting] = useState(false)
  const [busy, setBusy] = useState(false)
  const [errors, setErrors] = useState<string[]>([])

  useEffect(() => {
    if (!data) return
    setContent(structuredClone(data.content))
    setDate(data.info.reassessmentDate)
    setEditing(false)
  }, [data])

  const setWeek = (index: number, change: Partial<PathWeek>) =>
    setContent((c) => c && { ...c, weeks: c.weeks.map((w, i) => (i === index ? { ...w, ...change } : w)) })

  async function decide(action: 'approve' | 'edit' | 'reject') {
    if (!content) return
    setBusy(true)
    setErrors([])
    try {
      await api(`/api/v1/ai/learning-paths/${id}/${action}`, 'POST',
        action === 'edit' ? { content: tidy(content), reassessmentDate: date || null, note: note || null } : { note: note || null })
      setRejecting(false)
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['learning-path', id] }),
        queryClient.invalidateQueries({ queryKey: ['learning-paths'] }),
      ])
    } catch (e) {
      setErrors(e instanceof ApiError && e.problem.errors ? Object.values(e.problem.errors).flat() : [e instanceof Error ? e.message : 'Something went wrong.'])
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate('/learning-paths')} sx={{ mb: 1 }}>All learning paths</Button>
      <QueryState isLoading={query.isLoading} error={query.error} />
      {data && content && (
        <>
          <PageHeader
            title={`${data.info.subjectName} path: ${data.info.studentName}`}
            subtitle={`${data.info.className} · ${data.info.termLabel} · starts ${formatDate(data.info.startDate)} · reassess on ${formatDate(data.info.reassessmentDate)} · written by ${data.model === 'demo-sample' ? 'a stored demo reply (no live AI)' : data.model}`}
            action={<StatusChip status={data.info.status} />}
          />
          {data.reviewedBy && (
            <Alert severity={data.info.status === 'Rejected' ? 'error' : 'success'} sx={{ mb: 2 }}>
              {data.info.status === 'Rejected' ? 'Rejected' : 'Approved, so the parents can now read it'} by {data.reviewedBy} on {formatDate(data.reviewedAt)}{data.reviewNote ? `: "${data.reviewNote}"` : '.'}
            </Alert>
          )}
          {data.canReview && (
            <Alert severity="warning" sx={{ mb: 2 }}>
              Check every practice question before you approve. The AI wrote them and gives no answers. It was told only "a {data.evidence.classLevel} student", never the name.
            </Alert>
          )}
          {errors.length > 0 && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setErrors([])}>{errors.map((e) => <div key={e}>{e}</div>)}</Alert>}
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 1fr) minmax(0, 3fr)' }, alignItems: 'start' }}>
            <Card variant="outlined">
              <CardContent>
                <Typography variant="h6" sx={{ mb: 1 }}>Why these topics</Typography>
                {data.evidence.gaps.map((g) => (
                  <Typography key={g.topic} variant="body2">{g.topic}: {formatScore(g.percent)}% from {g.assessmentCount} assessment{g.assessmentCount === 1 ? '' : 's'}{g.limitedEvidence ? ' (limited evidence)' : ''}</Typography>
                ))}
                <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>The gap threshold is {formatScore(data.evidence.thresholdPercent)}%.</Typography>
                {data.evidence.strongTopics.length > 0 && <Typography variant="body2" sx={{ mt: 1 }}>Strong in: {data.evidence.strongTopics.join(', ')}</Typography>}
              </CardContent>
            </Card>
            <Box>
              {!editing && <PathWeeks content={content} />}
              {editing && (
                <Stack spacing={2}>
                  <TextField multiline label="Summary" value={content.summary} onChange={(e) => setContent({ ...content, summary: e.target.value })} />
                  <TextField type="date" label="Reassess on" value={date} onChange={(e) => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} sx={{ maxWidth: 220 }} />
                  {content.weeks.map((w, i) => (
                    <Card key={w.week} variant="outlined">
                      <CardContent>
                        <Typography variant="h6" sx={{ mb: 1.5 }}>Week {w.week}: {w.topic} ({difficultyLabel[w.difficulty]})</Typography>
                        <Stack spacing={1.5}>
                          <TextField multiline label="Goal" value={w.objective} onChange={(e) => setWeek(i, { objective: e.target.value })} />
                          <TextField multiline label="Activities (one per line)" value={w.activities.join('\n')} onChange={(e) => setWeek(i, { activities: lines(e.target.value) })} />
                          <TextField multiline label="Practice questions (one per line)" value={w.practiceQuestions.join('\n')} onChange={(e) => setWeek(i, { practiceQuestions: lines(e.target.value) })} />
                          <TextField multiline label="What the student needs (one per line)" value={w.resources.join('\n')} onChange={(e) => setWeek(i, { resources: lines(e.target.value) })} />
                          <TextField multiline label="Target for the week" value={w.target} onChange={(e) => setWeek(i, { target: e.target.value })} />
                        </Stack>
                      </CardContent>
                    </Card>
                  ))}
                  <TextField multiline label="What the marks cannot tell" value={content.limitations} onChange={(e) => setContent({ ...content, limitations: e.target.value })} />
                </Stack>
              )}
              {data.canReview && (
                <Stack spacing={1.5} sx={{ mt: 2 }}>
                  <TextField label="Note for the record (optional)" value={note} onChange={(e) => setNote(e.target.value)} slotProps={{ htmlInput: { maxLength: 500 } }} />
                  <Stack direction="row" spacing={1.5} sx={{ justifyContent: 'flex-end', flexWrap: 'wrap', rowGap: 1 }}>
                    <Button color="error" variant="outlined" onClick={() => setRejecting(true)} disabled={busy}>Reject</Button>
                    {editing ? (
                      <>
                        <Button onClick={() => { setContent(structuredClone(data.content)); setDate(data.info.reassessmentDate); setEditing(false) }} disabled={busy}>Cancel changes</Button>
                        <Button variant="contained" onClick={() => void decide('edit')} disabled={busy}>Save edits and approve</Button>
                      </>
                    ) : (
                      <>
                        <Button variant="outlined" onClick={() => setEditing(true)} disabled={busy}>Edit</Button>
                        <Button variant="contained" onClick={() => void decide('approve')} disabled={busy}>Approve</Button>
                      </>
                    )}
                  </Stack>
                </Stack>
              )}
            </Box>
          </Box>
          <Dialog open={rejecting} onClose={() => setRejecting(false)} fullWidth maxWidth="sm">
            <DialogTitle>Reject this learning path?</DialogTitle>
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

/** Parents: approved paths of their own children, read only. */
export function MyLearningPathsPage() {
  const list = useQuery({ queryKey: ['my-learning-paths'], queryFn: () => api<LearningPathView[]>('/api/v1/my-children/learning-paths') })
  return (
    <>
      <PageHeader title="Learning paths" subtitle="Weekly practice plans that your child's teacher has checked and approved." />
      <QueryState isLoading={list.isLoading} error={list.error} />
      {list.data?.length === 0 && <Alert severity="info">There is no learning path for your child at the moment.</Alert>}
      <Stack spacing={3}>
        {list.data?.map((p) => (
          <Box key={p.id}>
            <Typography variant="h5">{p.childFirstName}: {p.subjectName}</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>
              {p.termLabel} · starts {formatDate(p.startDate)} · the teacher will check progress on {formatDate(p.reassessmentDate)}
            </Typography>
            <PathWeeks content={p.content} />
          </Box>
        ))}
      </Stack>
    </>
  )
}
