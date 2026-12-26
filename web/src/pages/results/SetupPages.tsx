import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import DeleteIcon from '@mui/icons-material/DeleteOutlined'
import { api } from '../../api/client'
import type { AssessmentComponent, GradingScheme, InsightSettings, Topic } from '../../api/types'
import { FormDialog } from '../../components/FormDialog'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { SelectField, formatScore, useSubjects } from '../../components/Pickers'
import { useFormMutation } from '../../components/useFormMutation'

type ComponentRow = { id: string | null; code: string; name: string; maxScore: string; inUse: boolean }
type BandRow = { minScore: string; grade: string; remark: string }

/** The same checks the API makes (GradingRules), shown while typing. */
function componentProblems(rows: ComponentRow[]) {
  const problems: string[] = []
  const sum = rows.reduce((total, r) => total + (Number(r.maxScore) || 0), 0)
  if (rows.length === 0) problems.push('Add at least one component.')
  if (Math.abs(sum - 100) > 0.0001) problems.push(`Maximum scores must add up to 100 (now ${formatScore(sum)}).`)
  if (rows.some((r) => !(Number(r.maxScore) > 0))) problems.push('Every component needs a maximum above 0.')
  if (rows.some((r) => !r.code.trim() || !r.name.trim())) problems.push('Every component needs a code and a name.')
  if (new Set(rows.map((r) => r.code.trim().toUpperCase())).size !== rows.length) problems.push('Each code can appear only once.')
  return { problems, sum }
}

function bandProblems(rows: BandRow[]) {
  const problems: string[] = []
  const mins = rows.map((r) => Number(r.minScore))
  if (rows.length === 0) problems.push('Add at least one band.')
  if (rows.some((r) => r.minScore.trim() === '' || Number.isNaN(Number(r.minScore)) || Number(r.minScore) < 0 || Number(r.minScore) > 100))
    problems.push('Every minimum score must be between 0 and 100.')
  if (!mins.includes(0)) problems.push('One band must start at 0, otherwise low totals would have no grade.')
  if (new Set(mins).size !== mins.length) problems.push('Two bands start at the same score, so they overlap.')
  if (rows.some((r) => !r.grade.trim())) problems.push('Every band needs a grade.')
  if (new Set(rows.map((r) => r.grade.trim().toUpperCase())).size !== rows.length) problems.push('Each grade can appear only once.')
  return problems
}

export function GradingPage() {
  const components = useQuery({ queryKey: ['components'], queryFn: () => api<AssessmentComponent[]>('/api/v1/assessment-components') })
  const schemes = useQuery({ queryKey: ['grading-schemes'], queryFn: () => api<GradingScheme[]>('/api/v1/grading-schemes') })
  const scheme = schemes.data?.find((s) => s.isDefault) ?? schemes.data?.[0]

  const [componentRows, setComponentRows] = useState<ComponentRow[]>([])
  const [bandRows, setBandRows] = useState<BandRow[]>([])
  const [saved, setSaved] = useState<string | null>(null)

  useEffect(() => {
    if (components.data)
      setComponentRows(components.data.map((c) => ({ id: c.id, code: c.code, name: c.name, maxScore: String(c.maxScore), inUse: c.inUse })))
  }, [components.data])
  useEffect(() => {
    if (scheme) setBandRows(scheme.bands.map((b) => ({ minScore: String(b.minScore), grade: b.grade, remark: b.remark })))
  }, [scheme])

  const saveComponents = useFormMutation(
    () =>
      api('/api/v1/assessment-components', 'PUT', {
        components: componentRows.map((r) => ({ id: r.id, code: r.code, name: r.name, maxScore: Number(r.maxScore) })),
      }),
    [['components']],
    () => setSaved('Components saved.'),
  )
  const saveBands = useFormMutation(
    () =>
      api(`/api/v1/grading-schemes/${scheme?.id}/bands`, 'PUT', {
        bands: bandRows.map((r) => ({ minScore: Number(r.minScore), grade: r.grade.trim(), remark: r.remark.trim() })),
      }),
    [['grading-schemes']],
    () => setSaved('Grade bands saved. Draft results use them straight away; published results keep the bands they were published with.'),
  )

  const { problems: cProblems, sum } = componentProblems(componentRows)
  const bProblems = bandProblems(bandRows)
  const sortedBands = bandRows
    .map((b, index) => ({ ...b, index }))
    .sort((a, b) => Number(b.minScore) - Number(a.minScore))

  return (
    <>
      <PageHeader title="Grading" subtitle="What each subject's 100 marks are made of, and which total earns which grade." />
      {saved && (
        <Alert severity="success" onClose={() => setSaved(null)} sx={{ mb: 2 }}>
          {saved}
        </Alert>
      )}
      <QueryState isLoading={components.isLoading || schemes.isLoading} error={components.error ?? schemes.error} />

      <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: { xs: 'minmax(0, 1fr)', lg: 'repeat(2, minmax(0, 1fr))' }, alignItems: 'start' }}>
        <Paper sx={{ p: 2.5 }}>
          <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', mb: 1 }}>
            <Typography variant="h6" component="h2">Components</Typography>
            <Chip label={`Total ${formatScore(sum)} / 100`} color={Math.abs(sum - 100) < 0.0001 ? 'success' : 'warning'} size="small" />
          </Stack>
          <Typography color="text.secondary" variant="body2" sx={{ mb: 2 }}>
            Every subject's term total is the sum of these, so they must add up to 100. A component that assessments use can be renamed but not removed or resized.
          </Typography>
          <Stack spacing={1.5}>
            {componentRows.map((row, i) => (
              <Stack key={row.id ?? `new-${i}`} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                <TextField size="small" label="Code" value={row.code} sx={{ width: 100 }}
                  onChange={(e) => setComponentRows(componentRows.map((r, j) => (j === i ? { ...r, code: e.target.value } : r)))} />
                <TextField size="small" label="Name" value={row.name} sx={{ flex: 1 }}
                  onChange={(e) => setComponentRows(componentRows.map((r, j) => (j === i ? { ...r, name: e.target.value } : r)))} />
                <TextField size="small" label="Max" type="number" value={row.maxScore} sx={{ width: 90 }} disabled={row.inUse}
                  onChange={(e) => setComponentRows(componentRows.map((r, j) => (j === i ? { ...r, maxScore: e.target.value } : r)))} />
                <IconButton aria-label={`Remove ${row.code || 'component'}`} disabled={row.inUse}
                  onClick={() => setComponentRows(componentRows.filter((_, j) => j !== i))}>
                  <DeleteIcon />
                </IconButton>
              </Stack>
            ))}
          </Stack>
          <Problems problems={cProblems} error={saveComponents.error} />
          <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
            <Button startIcon={<AddIcon />} onClick={() => setComponentRows([...componentRows, { id: null, code: '', name: '', maxScore: '', inUse: false }])}>
              Add component
            </Button>
            <Box sx={{ flex: 1 }} />
            <Button variant="contained" disabled={cProblems.length > 0 || saveComponents.busy} onClick={() => saveComponents.submit(undefined)}>
              Save components
            </Button>
          </Stack>
        </Paper>

        <Paper sx={{ p: 2.5 }}>
          <Typography variant="h6" component="h2">Grade bands{scheme ? ` · ${scheme.name}` : ''}</Typography>
          <Typography color="text.secondary" variant="body2" sx={{ mb: 2 }}>
            A total earns the band with the highest minimum it reaches. 69.5 is below 70, so it is not an A: boundaries are exact, with no rounding up.
          </Typography>
          <Stack spacing={1.5}>
            {sortedBands.map((row, position) => {
              const upper = position === 0 ? 100 : Number(sortedBands[position - 1].minScore) - 0.01
              return (
                <Stack key={row.index} direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
                  <TextField size="small" label="From" type="number" value={row.minScore} sx={{ width: 90 }}
                    onChange={(e) => setBandRows(bandRows.map((r, j) => (j === row.index ? { ...r, minScore: e.target.value } : r)))} />
                  <Typography variant="body2" color="text.secondary" sx={{ width: 64 }}>
                    to {Number.isFinite(upper) ? formatScore(upper) : '—'}
                  </Typography>
                  <TextField size="small" label="Grade" value={row.grade} sx={{ width: 80 }}
                    onChange={(e) => setBandRows(bandRows.map((r, j) => (j === row.index ? { ...r, grade: e.target.value } : r)))} />
                  <TextField size="small" label="Remark" value={row.remark} sx={{ flex: 1 }}
                    onChange={(e) => setBandRows(bandRows.map((r, j) => (j === row.index ? { ...r, remark: e.target.value } : r)))} />
                  <IconButton aria-label={`Remove grade ${row.grade || 'band'}`} onClick={() => setBandRows(bandRows.filter((_, j) => j !== row.index))}>
                    <DeleteIcon />
                  </IconButton>
                </Stack>
              )
            })}
          </Stack>
          <Problems problems={bProblems} error={saveBands.error} />
          <Stack direction="row" spacing={1} sx={{ mt: 2 }}>
            <Button startIcon={<AddIcon />} onClick={() => setBandRows([...bandRows, { minScore: '', grade: '', remark: '' }])}>
              Add band
            </Button>
            <Box sx={{ flex: 1 }} />
            <Button variant="contained" disabled={!scheme || bProblems.length > 0 || saveBands.busy} onClick={() => saveBands.submit(undefined)}>
              Save bands
            </Button>
          </Stack>
        </Paper>
      </Box>
      <GapThresholdCard />
    </>
  )
}

/** The mastery percentage below which a topic counts as a learning gap (FR-5.2). */
function GapThresholdCard() {
  const settings = useQuery({ queryKey: ['insight-settings'], queryFn: () => api<InsightSettings>('/api/v1/insights/settings') })
  const [value, setValue] = useState('')
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  useEffect(() => {
    if (settings.data) setValue(String(settings.data.gapThreshold))
  }, [settings.data])

  async function save() {
    setMessage(null)
    try {
      const saved = await api<InsightSettings>('/api/v1/insights/settings', 'PUT', { gapThreshold: Number(value) })
      setMessage({ ok: true, text: `Saved. Topics below ${saved.gapThreshold}% are now flagged as gaps.` })
    } catch (e) {
      setMessage({ ok: false, text: e instanceof Error ? e.message : 'Could not save.' })
    }
  }

  return (
    <Paper sx={{ p: 2.5, mt: 2, maxWidth: 560 }}>
      <Typography variant="h6">Learning gap threshold</Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
        A topic is flagged as a gap when a student's mastery is below this percentage (10 to 69). 70% or more counts as a strength.
      </Typography>
      <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center' }}>
        <TextField size="small" type="number" label="Gap below (%)" value={value} sx={{ width: 140 }} onChange={(e) => setValue(e.target.value)}
          slotProps={{ htmlInput: { min: 10, max: 69, step: 1 } }} />
        <Button variant="contained" onClick={save} disabled={!value}>Save threshold</Button>
      </Stack>
      {message && <Alert severity={message.ok ? 'success' : 'error'} sx={{ mt: 2 }}>{message.text}</Alert>}
    </Paper>
  )
}

function Problems({ problems, error }: { problems: string[]; error: string | null }) {
  if (problems.length === 0 && !error) return null
  return (
    <Alert severity={error ? 'error' : 'warning'} sx={{ mt: 2 }}>
      {error ?? problems.map((p) => <div key={p}>{p}</div>)}
    </Alert>
  )
}

export function TopicsPage() {
  const subjects = useSubjects()
  const [subjectId, setSubjectId] = useState('')
  useEffect(() => {
    if (!subjectId && subjects.data?.length) setSubjectId(subjects.data[0].id)
  }, [subjects.data, subjectId])

  const topics = useQuery({
    queryKey: ['topics', subjectId],
    queryFn: () => api<Topic[]>(`/api/v1/subjects/${subjectId}/topics`),
    enabled: Boolean(subjectId),
  })
  const [editing, setEditing] = useState<{ id: string | null; name: string; order: string } | null>(null)
  const [deleteError, setDeleteError] = useState<string | null>(null)
  const save = useFormMutation(
    () => {
      const body = { name: editing?.name ?? '', order: Number(editing?.order) || 0 }
      return editing?.id
        ? api(`/api/v1/subjects/${subjectId}/topics/${editing.id}`, 'PUT', body)
        : api(`/api/v1/subjects/${subjectId}/topics`, 'POST', body)
    },
    [['topics', subjectId]],
    () => setEditing(null),
  )

  async function remove(topic: Topic) {
    setDeleteError(null)
    try {
      await api(`/api/v1/subjects/${subjectId}/topics/${topic.id}`, 'DELETE')
      await topics.refetch()
    } catch (e) {
      setDeleteError(e instanceof Error ? e.message : 'Could not delete the topic.')
    }
  }

  return (
    <>
      <PageHeader
        title="Topics"
        subtitle="Assessments are split into topic sections, so the same scores show which topics each student has mastered."
        action={
          <Button variant="contained" startIcon={<AddIcon />} disabled={!subjectId}
            onClick={() => { save.reset(); setEditing({ id: null, name: '', order: String(topics.data?.length ?? 0) }) }}>
            Add topic
          </Button>
        }
      />
      <Box sx={{ mb: 2 }}>
        <SelectField label="Subject" value={subjectId} onChange={setSubjectId}
          options={(subjects.data ?? []).map((s) => ({ id: s.id, label: `${s.name} (${s.code})` }))} minWidth={260} />
      </Box>
      {deleteError && <Alert severity="error" onClose={() => setDeleteError(null)} sx={{ mb: 2 }}>{deleteError}</Alert>}
      <QueryState isLoading={subjects.isLoading || topics.isLoading} error={subjects.error ?? topics.error} />
      {topics.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Topics">
            <TableHead>
              <TableRow>
                <TableCell>Order</TableCell>
                <TableCell>Topic</TableCell>
                <TableCell>Used by assessments</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {topics.data.length === 0 && (
                <TableRow><TableCell colSpan={4}>No topics yet for this subject.</TableCell></TableRow>
              )}
              {topics.data.map((t) => (
                <TableRow key={t.id}>
                  <TableCell>{t.order + 1}</TableCell>
                  <TableCell>{t.name}</TableCell>
                  <TableCell>{t.inUse ? <Chip size="small" label="In use" color="primary" /> : 'No'}</TableCell>
                  <TableCell align="right">
                    <Button size="small" onClick={() => { save.reset(); setEditing({ id: t.id, name: t.name, order: String(t.order) }) }}>Edit</Button>
                    <Button size="small" color="error" disabled={t.inUse} onClick={() => void remove(t)}>Delete</Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <FormDialog open={editing !== null} title={editing?.id ? 'Edit topic' : 'Add topic'} busy={save.busy} error={save.error}
        onClose={() => setEditing(null)} onSubmit={() => save.submit(undefined)}>
        <TextField label="Name" placeholder="Algebra" required value={editing?.name ?? ''}
          error={Boolean(save.fieldErrors.name)} helperText={save.fieldErrors.name}
          onChange={(e) => editing && setEditing({ ...editing, name: e.target.value })} />
        <TextField label="Order" type="number" value={editing?.order ?? '0'} helperText="Topics are listed in this order (0 first)."
          onChange={(e) => editing && setEditing({ ...editing, order: e.target.value })} />
      </FormDialog>
    </>
  )
}

