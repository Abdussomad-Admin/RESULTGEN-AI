import { useEffect, useMemo, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink } from 'react-router'
import {
  Alert,
  Box,
  Button,
  Chip,
  IconButton,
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
  Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import DeleteIcon from '@mui/icons-material/DeleteOutlined'
import LockIcon from '@mui/icons-material/LockOutlined'
import { api } from '../../api/client'
import type { AssessmentComponent, AssessmentKind, AssessmentSummary, Topic } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { FormDialog } from '../../components/FormDialog'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { SelectField, formatScore, useClasses, useSubjects, useTerms } from '../../components/Pickers'
import { useFormMutation } from '../../components/useFormMutation'

type SectionRow = { topicId: string; maxScore: string }

type Draft = {
  schoolClassId: string
  subjectId: string
  kind: AssessmentKind
  componentId: string
  title: string
  date: string
  maxScore: string
  sections: SectionRow[]
}

export function AssessmentsPage() {
  const { can } = useAuth()
  const queryClient = useQueryClient()
  const { terms, termId, setTermId } = useTerms()
  const classes = useClasses()
  const subjects = useSubjects()
  const [classId, setClassId] = useState('')
  const [subjectId, setSubjectId] = useState('')
  const [actionError, setActionError] = useState<string | null>(null)

  const assessments = useQuery({
    queryKey: ['assessments', termId, classId, subjectId],
    queryFn: () =>
      api<AssessmentSummary[]>(
        `/api/v1/assessments?termId=${termId}${classId ? `&schoolClassId=${classId}` : ''}${subjectId ? `&subjectId=${subjectId}` : ''}`,
      ),
    enabled: Boolean(termId),
  })

  const [draft, setDraft] = useState<Draft | null>(null)

  async function act(run: () => Promise<unknown>) {
    setActionError(null)
    try {
      await run()
      await queryClient.invalidateQueries({ queryKey: ['assessments'] })
    } catch (e) {
      setActionError(e instanceof Error ? e.message : 'Something went wrong.')
    }
  }

  return (
    <>
      <PageHeader
        title="Assessments"
        subtitle="Each subject has a CA and an Exam per term, split into topic sections. Diagnostic checks never count toward results."
        action={
          <Button variant="contained" startIcon={<AddIcon />} disabled={!termId}
            onClick={() => setDraft({ schoolClassId: classId, subjectId, kind: 'TermComponent', componentId: '', title: '', date: '', maxScore: '10', sections: [{ topicId: '', maxScore: '' }] })}>
            New assessment
          </Button>
        }
      />
      <Stack direction="row" spacing={2} sx={{ mb: 2, flexWrap: 'wrap', rowGap: 2 }}>
        <SelectField label="Term" value={termId} onChange={setTermId} options={terms.map((t) => ({ id: t.id, label: t.label }))} minWidth={240} />
        <SelectField label="Class" value={classId} onChange={setClassId} allLabel="All classes"
          options={(classes.data ?? []).map((c) => ({ id: c.id, label: c.name }))} />
        <SelectField label="Subject" value={subjectId} onChange={setSubjectId} allLabel="All subjects"
          options={(subjects.data ?? []).map((s) => ({ id: s.id, label: s.name }))} />
      </Stack>
      {actionError && <Alert severity="error" onClose={() => setActionError(null)} sx={{ mb: 2 }}>{actionError}</Alert>}
      <QueryState isLoading={assessments.isLoading} error={assessments.error} />
      {assessments.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Assessments">
            <TableHead>
              <TableRow>
                <TableCell>Class</TableCell>
                <TableCell>Subject</TableCell>
                <TableCell>Assessment</TableCell>
                <TableCell align="right">Max</TableCell>
                <TableCell align="right">Parts</TableCell>
                <TableCell align="right">Scores</TableCell>
                <TableCell>Status</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {assessments.data.length === 0 && (
                <TableRow><TableCell colSpan={8}>No assessments for these filters yet.</TableCell></TableRow>
              )}
              {assessments.data.map((a) => (
                <TableRow key={a.id} hover>
                  <TableCell>{a.className}</TableCell>
                  <TableCell>{a.subjectName}</TableCell>
                  <TableCell>
                    <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                      <Chip size="small" label={a.kind === 'Diagnostic' ? 'Diagnostic' : a.componentCode} color={a.kind === 'Diagnostic' ? 'secondary' : 'primary'} variant="outlined" />
                      <span>{a.title}</span>
                    </Stack>
                  </TableCell>
                  <TableCell align="right">{formatScore(a.maxScore)}</TableCell>
                  <TableCell align="right">{a.questionCount > 0 ? `${a.questionCount} questions` : a.sectionCount}</TableCell>
                  <TableCell align="right">{a.scoreCount}</TableCell>
                  <TableCell>
                    {a.status === 'Locked' ? <Chip size="small" icon={<LockIcon />} label="Locked" /> : <Chip size="small" label="Open" color="success" variant="outlined" />}
                  </TableCell>
                  <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
                    <Button size="small" variant="contained" component={RouterLink} to={`/assessments/${a.id}`}>Scores</Button>
                    {a.status === 'Open' ? (
                      <Button size="small" onClick={() => void act(() => api(`/api/v1/assessments/${a.id}/lock`, 'POST'))}>Lock</Button>
                    ) : (
                      can('school.manage') && <Button size="small" onClick={() => void act(() => api(`/api/v1/assessments/${a.id}/unlock`, 'POST'))}>Unlock</Button>
                    )}
                    {a.scoreCount === 0 && a.status === 'Open' && (
                      <Button size="small" color="error" onClick={() => void act(() => api(`/api/v1/assessments/${a.id}`, 'DELETE'))}>Delete</Button>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {draft && (
        <NewAssessmentDialog
          draft={draft}
          setDraft={setDraft}
          termId={termId}
          classes={(classes.data ?? []).map((c) => ({ id: c.id, label: c.name }))}
          subjects={(subjects.data ?? []).map((s) => ({ id: s.id, label: s.name }))}
        />
      )}
    </>
  )
}

function NewAssessmentDialog({
  draft,
  setDraft,
  termId,
  classes,
  subjects,
}: {
  draft: Draft
  setDraft: (d: Draft | null) => void
  termId: string
  classes: { id: string; label: string }[]
  subjects: { id: string; label: string }[]
}) {
  const components = useQuery({ queryKey: ['components'], queryFn: () => api<AssessmentComponent[]>('/api/v1/assessment-components') })
  const topics = useQuery({
    queryKey: ['topics', draft.subjectId],
    queryFn: () => api<Topic[]>(`/api/v1/subjects/${draft.subjectId}/topics`),
    enabled: Boolean(draft.subjectId),
  })
  const component = components.data?.find((c) => c.id === draft.componentId)
  const maxScore = draft.kind === 'TermComponent' ? component?.maxScore ?? 0 : Number(draft.maxScore) || 0
  const sectionSum = draft.sections.reduce((t, s) => t + (Number(s.maxScore) || 0), 0)

  // When the component or subject changes, offer one section per topic with the marks split evenly.
  useEffect(() => {
    if (!topics.data || topics.data.length === 0 || maxScore <= 0) return
    if (draft.sections.some((s) => s.topicId)) return
    const share = Math.floor((maxScore / topics.data.length) * 100) / 100
    const rows = topics.data.map((t, i) => ({
      topicId: t.id,
      maxScore: String(i === topics.data!.length - 1 ? Number((maxScore - share * (topics.data!.length - 1)).toFixed(2)) : share),
    }))
    setDraft({ ...draft, sections: rows })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [topics.data, maxScore])

  const problems = useMemo(() => {
    const list: string[] = []
    if (draft.sections.length === 0) list.push('Add at least one section.')
    if (maxScore > 0 && Math.abs(sectionSum - maxScore) > 0.0001)
      list.push(`Sections must add up to ${formatScore(maxScore)} (now ${formatScore(sectionSum)}).`)
    const topicIds = draft.sections.map((s) => s.topicId).filter(Boolean)
    if (new Set(topicIds).size !== topicIds.length) list.push('Each topic can appear only once.')
    return list
  }, [draft.sections, maxScore, sectionSum])

  const save = useFormMutation(
    () =>
      api('/api/v1/assessments', 'POST', {
        termId,
        schoolClassId: draft.schoolClassId,
        subjectId: draft.subjectId,
        kind: draft.kind,
        componentId: draft.kind === 'TermComponent' ? draft.componentId || null : null,
        title: draft.title,
        date: draft.date || null,
        maxScore,
        sections: draft.sections.map((s) => ({ topicId: s.topicId || null, maxScore: Number(s.maxScore) })),
      }),
    [['assessments']],
    () => setDraft(null),
  )

  const set = (patch: Partial<Draft>) => setDraft({ ...draft, ...patch })

  return (
    <FormDialog open title="New assessment" submitLabel="Create" busy={save.busy} error={save.error ?? (save.fieldErrors.sections || null)}
      onClose={() => setDraft(null)} onSubmit={() => save.submit(undefined)}>
      <Stack direction="row" spacing={2}>
        <TextField select label="Class" required value={draft.schoolClassId} sx={{ flex: 1 }} onChange={(e) => set({ schoolClassId: e.target.value })}>
          {classes.map((c) => <MenuItem key={c.id} value={c.id}>{c.label}</MenuItem>)}
        </TextField>
        <TextField select label="Subject" required value={draft.subjectId} sx={{ flex: 1 }}
          onChange={(e) => set({ subjectId: e.target.value, sections: [{ topicId: '', maxScore: '' }] })}>
          {subjects.map((s) => <MenuItem key={s.id} value={s.id}>{s.label}</MenuItem>)}
        </TextField>
      </Stack>
      <Stack direction="row" spacing={2}>
        <TextField select label="Counts as" value={draft.kind} sx={{ flex: 1 }}
          onChange={(e) => set({ kind: e.target.value as AssessmentKind, sections: [{ topicId: '', maxScore: '' }] })}>
          <MenuItem value="TermComponent">Term result component</MenuItem>
          <MenuItem value="Diagnostic">Diagnostic check (not in results)</MenuItem>
        </TextField>
        {draft.kind === 'TermComponent' ? (
          <TextField select label="Component" required value={draft.componentId} sx={{ flex: 1 }}
            error={Boolean(save.fieldErrors.componentId)} helperText={save.fieldErrors.componentId}
            onChange={(e) => set({ componentId: e.target.value, sections: [{ topicId: '', maxScore: '' }] })}>
            {(components.data ?? []).map((c) => <MenuItem key={c.id} value={c.id}>{c.code} · {c.name} /{formatScore(c.maxScore)}</MenuItem>)}
          </TextField>
        ) : (
          <TextField label="Marked out of" type="number" value={draft.maxScore} sx={{ flex: 1 }}
            onChange={(e) => set({ maxScore: e.target.value, sections: [{ topicId: '', maxScore: '' }] })} />
        )}
      </Stack>
      <Stack direction="row" spacing={2}>
        <TextField label="Title" required placeholder="First term CA" value={draft.title} sx={{ flex: 2 }}
          error={Boolean(save.fieldErrors.title)} helperText={save.fieldErrors.title} onChange={(e) => set({ title: e.target.value })} />
        <TextField label="Date" type="date" value={draft.date} sx={{ flex: 1 }} slotProps={{ inputLabel: { shrink: true } }}
          onChange={(e) => set({ date: e.target.value })} />
      </Stack>

      <Box>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', mb: 1 }}>
          <Typography variant="subtitle2">Sections by topic</Typography>
          <Chip size="small" label={`${formatScore(sectionSum)} / ${formatScore(maxScore)}`}
            color={maxScore > 0 && Math.abs(sectionSum - maxScore) < 0.0001 ? 'success' : 'warning'} />
        </Stack>
        <Stack spacing={1}>
          {draft.sections.map((s, i) => (
            <Stack key={i} direction="row" spacing={1} sx={{ alignItems: 'center' }}>
              <TextField select size="small" label="Topic" value={s.topicId} sx={{ flex: 1 }}
                onChange={(e) => set({ sections: draft.sections.map((r, j) => (j === i ? { ...r, topicId: e.target.value } : r)) })}>
                <MenuItem value="">No topic</MenuItem>
                {(topics.data ?? []).map((t) => <MenuItem key={t.id} value={t.id}>{t.name}</MenuItem>)}
              </TextField>
              <TextField size="small" label="Marks" type="number" value={s.maxScore} sx={{ width: 100 }}
                onChange={(e) => set({ sections: draft.sections.map((r, j) => (j === i ? { ...r, maxScore: e.target.value } : r)) })} />
              <IconButton aria-label="Remove section" onClick={() => set({ sections: draft.sections.filter((_, j) => j !== i) })}>
                <DeleteIcon />
              </IconButton>
            </Stack>
          ))}
        </Stack>
        <Button size="small" startIcon={<AddIcon />} sx={{ mt: 1 }} onClick={() => set({ sections: [...draft.sections, { topicId: '', maxScore: '' }] })}>
          Add section
        </Button>
        {problems.length > 0 && <Alert severity="warning" sx={{ mt: 1 }}>{problems.map((p) => <div key={p}>{p}</div>)}</Alert>}
        {!draft.sections.some((s) => s.topicId) && (
          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 1 }}>
            Without topics the scores still count for results, but they cannot show which topics a student needs help with.
          </Typography>
        )}
      </Box>
    </FormDialog>
  )
}
