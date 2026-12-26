import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams } from 'react-router'
import {
  Alert, Button, Chip, IconButton, MenuItem, Paper, Stack,
  Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField, Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import DeleteIcon from '@mui/icons-material/DeleteOutlined'
import { ApiError, api } from '../../api/client'
import type { AiStatus, OrchestrationRun, QuestionSet, Topic } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { formatScore } from '../../components/Pickers'

type Row = { maxMark: string; text: string; topicId: string }

export function QuestionsPage() {
  const { id = '' } = useParams()
  const { can } = useAuth()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const set = useQuery({ queryKey: ['questions', id], queryFn: () => api<QuestionSet>(`/api/v1/assessments/${id}/questions`) })
  const summary = set.data?.assessment
  const topics = useQuery({
    queryKey: ['topics', summary?.subjectId],
    queryFn: () => api<Topic[]>(`/api/v1/subjects/${summary?.subjectId}/topics`),
    enabled: Boolean(summary),
  })
  const aiStatus = useQuery({ queryKey: ['ai-status'], queryFn: () => api<AiStatus>('/api/v1/ai/status'), enabled: can('ai.review') })

  const [draft, setDraft] = useState<Row[] | null>(null)
  const [count, setCount] = useState('10')
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null)

  const saved: Row[] = (set.data?.questions ?? []).map((q) => ({ maxMark: String(q.maxMark), text: q.text ?? '', topicId: q.topicId ?? '' }))
  const rows = draft ?? saved
  const max = summary?.maxScore ?? 0
  const sum = rows.reduce((t, r) => t + (Number(r.maxMark) || 0), 0)
  const sumFits = Math.abs(sum - max) < 0.0001
  const editable = set.data?.canEdit ?? false
  const fixedMarks = set.data?.hasMarks ?? false
  const change = (i: number, patch: Partial<Row>) => setDraft(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)))

  function addEvenly() {
    const n = Math.min(100, Math.max(1, Math.floor(Number(count) || 1)))
    const share = Math.floor((max / n) * 100) / 100
    if (share <= 0) return
    setDraft(Array.from({ length: n }, (_, i) => ({
      maxMark: String(i === n - 1 ? Number((max - share * (n - 1)).toFixed(2)) : share), text: '', topicId: '',
    })))
  }

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setMessage(null)
    try {
      await action()
    } catch (e) {
      setMessage({ severity: 'error', text: e instanceof ApiError ? (Object.values(e.fieldErrors())[0] ?? e.message) : 'Something went wrong.' })
    } finally {
      setBusy(false)
    }
  }

  const save = () => run(async () => {
    await api(`/api/v1/assessments/${id}/questions`, 'PUT', {
      questions: rows.map((r) => ({ maxMark: Number(r.maxMark) || 0, text: r.text || null, topicId: r.topicId || null })),
    })
    for (const key of [['questions', id], ['scores', id], ['assessments'], ['class-insights'], ['student-insights']]) await queryClient.invalidateQueries({ queryKey: key })
    setDraft(null)
    setMessage({ severity: 'success', text: rows.length ? 'Questions saved. The scores page now has one column per question.' : 'Questions removed. Marks are entered per topic section again.' })
  })

  const suggest = () => run(async () => {
    const started = await api<OrchestrationRun>('/api/v1/ai/orchestration/runs', 'POST', {
      workflow: 'TopicCheck', termId: summary?.termId, schoolClassId: summary?.schoolClassId, subjectId: summary?.subjectId,
    })
    navigate(`/orchestration/${started.info.id}`)
  })

  const unmapped = saved.filter((r) => !r.topicId).length

  return (
    <>
      <Button component={RouterLink} to={`/assessments/${id}`} startIcon={<ArrowBackIcon />} sx={{ mb: 1 }}>Back to scores</Button>
      <PageHeader
        title={summary ? `Questions: ${summary.title}` : 'Questions'}
        subtitle={summary ? `${summary.className} · ${summary.subjectName} · marked out of ${formatScore(max)}` : undefined}
        action={
          <Button variant="contained" disabled={!editable || draft === null || busy || (rows.length > 0 && !sumFits)} onClick={() => void save()}>
            {draft === null ? 'No changes' : 'Save questions'}
          </Button>
        }
      />
      <QueryState isLoading={set.isLoading} error={set.error ?? topics.error} />
      {message && <Alert severity={message.severity} onClose={() => setMessage(null)} sx={{ mb: 2 }}>{message.text}</Alert>}
      {set.data && !editable && <Alert severity="info" sx={{ mb: 2 }}>{set.data.whyNot}</Alert>}
      {set.data && editable && fixedMarks && (
        <Alert severity="info" sx={{ mb: 2 }}>Marks have been entered, so the number of questions and their marks are fixed. You can still change topics and texts.</Alert>
      )}
      {set.data && rows.length === 0 && editable && (
        <Paper sx={{ p: 3 }}>
          <Typography sx={{ mb: 2 }}>
            This assessment is marked by topic section. Add its questions to enter a mark for each one. Topic figures then rest on more evidence.
          </Typography>
          <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
            <TextField size="small" label="Number of questions" type="number" value={count} onChange={(e) => setCount(e.target.value)} sx={{ width: 170 }} />
            <Button variant="outlined" startIcon={<AddIcon />} onClick={addEvenly}>Add questions</Button>
          </Stack>
        </Paper>
      )}
      {set.data && rows.length > 0 && (
        <>
          <Stack direction="row" spacing={2} sx={{ mb: 1.5, alignItems: 'center', flexWrap: 'wrap', rowGap: 1 }}>
            <Chip label={`Marks: ${formatScore(sum)} of ${formatScore(max)}`} color={sumFits ? 'success' : 'warning'} variant="outlined" />
            {can('ai.review') && draft === null && editable && unmapped > 0 && (
              <Button variant="outlined" disabled={busy || aiStatus.data?.configured === false} onClick={() => void suggest()}>
                Ask AI to suggest topics for {unmapped} question{unmapped === 1 ? '' : 's'}
              </Button>
            )}
          </Stack>
          <TableContainer component={Paper}>
            <Table size="small" aria-label="Questions">
              <TableHead>
                <TableRow>
                  <TableCell>No.</TableCell>
                  <TableCell sx={{ width: 110 }}>Marks</TableCell>
                  <TableCell sx={{ width: 240 }}>Topic</TableCell>
                  <TableCell>Question (optional)</TableCell>
                  {editable && !fixedMarks && <TableCell />}
                </TableRow>
              </TableHead>
              <TableBody>
                {rows.map((r, i) => (
                  <TableRow key={i}>
                    <TableCell>{i + 1}</TableCell>
                    <TableCell>
                      <TextField size="small" type="number" value={r.maxMark} disabled={!editable || fixedMarks} onChange={(e) => change(i, { maxMark: e.target.value })}
                        slotProps={{ htmlInput: { 'aria-label': `Marks for question ${i + 1}`, min: 0, step: 0.5 } }} />
                    </TableCell>
                    <TableCell>
                      <TextField select fullWidth size="small" value={topics.data ? r.topicId : ''} disabled={!editable} onChange={(e) => change(i, { topicId: e.target.value })}
                        slotProps={{ select: { displayEmpty: true, SelectDisplayProps: { 'aria-label': `Topic of question ${i + 1}` } } }}>
                        <MenuItem value="">No topic yet</MenuItem>
                        {(topics.data ?? []).map((t) => <MenuItem key={t.id} value={t.id}>{t.name}</MenuItem>)}
                      </TextField>
                    </TableCell>
                    <TableCell>
                      <TextField fullWidth size="small" multiline maxRows={3} value={r.text} disabled={!editable} onChange={(e) => change(i, { text: e.target.value })}
                        slotProps={{ htmlInput: { 'aria-label': `Text of question ${i + 1}`, maxLength: 500 } }} />
                    </TableCell>
                    {editable && !fixedMarks && (
                      <TableCell>
                        <IconButton aria-label={`Remove question ${i + 1}`} onClick={() => setDraft(rows.filter((_, j) => j !== i))}><DeleteIcon /></IconButton>
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
          {editable && !fixedMarks && (
            <Button startIcon={<AddIcon />} sx={{ mt: 1 }} onClick={() => setDraft([...rows, { maxMark: '', text: '', topicId: '' }])}>Add question</Button>
          )}
          <Typography variant="body2" color="text.secondary" sx={{ mt: 2 }}>
            Don't write student names in questions. The AI only gets question texts when you ask it to suggest topics, and texts that contain a name from this class are left out.
          </Typography>
        </>
      )}
      {set.data && rows.length === 0 && draft !== null && saved.length > 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>Save to remove all questions.</Typography>
      )}
    </>
  )
}
