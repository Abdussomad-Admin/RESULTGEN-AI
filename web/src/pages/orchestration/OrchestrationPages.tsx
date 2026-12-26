import { useState, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams } from 'react-router'
import {
  Accordion,
  AccordionDetails,
  AccordionSummary,
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import ExpandMoreIcon from '@mui/icons-material/ExpandMore'
import PlayArrowIcon from '@mui/icons-material/PlayArrowOutlined'
import { api } from '../../api/client'
import type {
  AiStatus,
  AnalysisReport,
  AssessmentAdvice,
  AssessmentCheck,
  ClassPerformance,
  GapDetection,
  InsightOption,
  OrchestrationRun,
  OrchestrationRunSummary,
  OrchestrationStep,
  ProgressEvidence,
  RunStatus,
  StepStatus,
  WorkflowKind,
} from '../../api/types'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { SelectField, formatScore, useTerms } from '../../components/Pickers'
import { QueryState } from '../../components/QueryState'
import { signedPoints } from '../interventions/InterventionPages'

const workflowLabel: Record<WorkflowKind, string> = {
  ClassTermReview: 'Class term review',
  StudentLearningPath: 'Student learning path',
  ParentUpdate: 'Parent update',
  TopicCheck: 'Topic check',
}

const agents: Record<string, { name: string; does: string }> = {
  'assessment-intelligence': { name: 'Assessment Intelligence', does: 'Checks that every part of each assessment is linked to a topic' },
  'performance-analysis': { name: 'Performance Analysis', does: 'Describes the patterns in the class figures' },
  'learning-gap-detection': { name: 'Learning Gap Detection', does: 'Explains the evidence behind each gap' },
  'teacher-intervention': { name: 'Teacher Intervention', does: 'Drafts a support plan for the class' },
  'learning-path': { name: 'Learning Path', does: 'Drafts a weekly path for the student who needs it most' },
  'progress-monitoring': { name: 'Progress Monitoring', does: 'Describes the measured change after support' },
  'parent-insight': { name: 'Parent Insight', does: 'Drafts a report for the parents' },
}

type ChipColor = 'default' | 'info' | 'success' | 'warning' | 'error'
const stepChip: Record<StepStatus, { label: string; color: ChipColor }> = {
  Waiting: { label: 'Waiting', color: 'default' },
  Running: { label: 'Running', color: 'info' },
  Succeeded: { label: 'Done', color: 'success' },
  Partial: { label: 'Figures only', color: 'warning' },
  Skipped: { label: 'Not needed', color: 'default' },
  Failed: { label: 'Failed', color: 'error' },
}
const runChip: Record<RunStatus, { label: string; color: ChipColor }> = {
  Queued: { label: 'In the queue', color: 'default' },
  Running: { label: 'Running', color: 'info' },
  Succeeded: { label: 'Done', color: 'success' },
  PartlySucceeded: { label: 'Partly done', color: 'warning' },
  Failed: { label: 'Failed', color: 'error' },
}

const isActive = (status?: RunStatus) => status === 'Queued' || status === 'Running'
const modelName = (model: string) => (model === 'demo-sample' ? 'stored demo reply (no live AI)' : model)

function seconds(from: string | null, to: string | null) {
  if (!from || !to) return null
  const s = (new Date(to).getTime() - new Date(from).getTime()) / 1000
  return s < 1 ? 'under 1 s' : `${Math.round(s)} s`
}

export function OrchestrationPage() {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { terms, termId, setTermId } = useTerms()
  const options = useQuery({
    queryKey: ['insight-options', termId],
    queryFn: () => api<InsightOption[]>(`/api/v1/insights/options?termId=${termId}`),
    enabled: Boolean(termId),
  })
  const aiStatus = useQuery({ queryKey: ['ai-status'], queryFn: () => api<AiStatus>('/api/v1/ai/status') })
  const runs = useQuery({
    queryKey: ['orchestration-runs'],
    queryFn: () => api<OrchestrationRunSummary[]>('/api/v1/ai/orchestration/runs'),
    refetchInterval: (q) => (q.state.data?.some((r) => isActive(r.status)) ? 3000 : false),
  })
  const [picked, setPicked] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const key = (o: InsightOption) => `${o.schoolClassId}|${o.subjectId}`
  const selected = options.data?.find((o) => key(o) === picked) ?? options.data?.find((o) => o.subjectCode === 'MTH') ?? options.data?.[0]

  async function start() {
    if (!selected) return
    setBusy(true)
    setError(null)
    try {
      const run = await api<OrchestrationRun>('/api/v1/ai/orchestration/runs', 'POST', {
        workflow: 'ClassTermReview', termId, schoolClassId: selected.schoolClassId, subjectId: selected.subjectId,
      })
      await queryClient.invalidateQueries({ queryKey: ['orchestration-runs'] })
      navigate(`/orchestration/${run.info.id}`)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Something went wrong.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <PageHeader
        title="AI orchestration"
        subtitle="One click runs all the class agents in the right order. Our software calculates every figure; the AI only explains them. Plans and learning paths are drafts until you approve them."
      />
      <Stack direction="row" spacing={2} sx={{ mb: 2, flexWrap: 'wrap', rowGap: 1.5, alignItems: 'center' }}>
        <SelectField label="Term" value={termId} onChange={setTermId} options={terms.map((t) => ({ id: t.id, label: t.label }))} minWidth={240} />
        <SelectField
          label="Class and subject"
          value={selected ? key(selected) : ''}
          onChange={setPicked}
          options={(options.data ?? []).map((o) => ({ id: key(o), label: `${o.className} · ${o.subjectName}` }))}
          minWidth={260}
        />
        <Button variant="contained" startIcon={<PlayArrowIcon />} onClick={() => void start()} disabled={busy || !selected || aiStatus.data?.configured === false}>
          {busy ? 'Starting…' : 'Start class review'}
        </Button>
      </Stack>
      {aiStatus.data?.configured === false && <Alert severity="info" sx={{ mb: 2 }}>{aiStatus.data.message}</Alert>}
      {error && <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>{error}</Alert>}
      <QueryState isLoading={runs.isLoading} error={runs.error ?? options.error} />
      {runs.data?.length === 0 && <Alert severity="info">No runs yet. Choose a class and subject, then start a review.</Alert>}
      {runs.data && runs.data.length > 0 && (
        <TableContainer component={Paper}>
          <Table size="small" aria-label="AI runs">
            <TableHead>
              <TableRow>
                <TableCell>Workflow</TableCell>
                <TableCell>For</TableCell>
                <TableCell>Status</TableCell>
                <TableCell>Steps</TableCell>
                <TableCell>Started</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {runs.data.map((r) => (
                <TableRow key={r.id} hover>
                  <TableCell>{workflowLabel[r.workflow]}</TableCell>
                  <TableCell>
                    {[r.studentName, r.className, r.subjectName].filter(Boolean).join(' · ')}
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.termLabel}</Typography>
                  </TableCell>
                  <TableCell><Chip size="small" color={runChip[r.status].color} label={runChip[r.status].label} /></TableCell>
                  <TableCell>{r.stepsFinished} of {r.stepCount}</TableCell>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>
                    {formatDate(r.createdAt)}
                    {r.requestedBy && <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{r.requestedBy}</Typography>}
                  </TableCell>
                  <TableCell align="right"><Button component={RouterLink} to={`/orchestration/${r.id}`} size="small" variant="outlined">Open</Button></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </>
  )
}

export function OrchestrationRunPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const run = useQuery({
    queryKey: ['orchestration-run', id],
    queryFn: () => api<OrchestrationRun>(`/api/v1/ai/orchestration/runs/${id}`),
    refetchInterval: (q) => (isActive(q.state.data?.info.status) ? 2000 : false),
  })
  const data = run.data

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate('/orchestration')} sx={{ mb: 1 }}>All runs</Button>
      <QueryState isLoading={run.isLoading} error={run.error} />
      {data && (
        <>
          <PageHeader
            title={workflowLabel[data.info.workflow]}
            subtitle={[data.info.studentName, data.info.className, data.info.subjectName, data.info.termLabel, data.info.requestedBy && `started by ${data.info.requestedBy}`,
              data.info.finishedAt && `took ${seconds(data.info.startedAt, data.info.finishedAt)}`].filter(Boolean).join(' · ')}
            action={<Chip color={runChip[data.info.status].color} label={runChip[data.info.status].label} />}
          />
          {isActive(data.info.status) && (
            <Box sx={{ mb: 2 }}>
              <LinearProgress aria-label="Run in progress" />
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>You can leave this page. The run carries on, and this page updates by itself.</Typography>
            </Box>
          )}
          <Stack spacing={1.5}>
            {data.steps.map((step, i) => <StepCard key={step.key} step={step} number={i + 1} run={data} />)}
          </Stack>
        </>
      )}
    </>
  )
}

const resultLink: Record<NonNullable<OrchestrationStep['resultKind']>, { to: (id: string) => string; label: string }> = {
  recommendation: { to: (id) => `/ai-reviews/${id}`, label: 'Review the plan' },
  'learning-path': { to: (id) => `/learning-paths/${id}`, label: 'Review the learning path' },
  'parent-report': { to: (id) => `/ai-reviews/parent-reports/${id}`, label: 'Review the report' },
}

function StepCard({ step, number, run }: { step: OrchestrationStep; number: number; run: OrchestrationRun }) {
  const agent = agents[step.key] ?? { name: step.key, does: '' }
  const time = seconds(step.startedAt, step.finishedAt)
  const details = [
    step.waitsFor.length > 0 && `after ${step.waitsFor.map((k) => agents[k]?.name ?? k).join(' and ')}`,
    time,
    step.model && `answered by ${modelName(step.model)}`,
    step.fallbackFromModel && `backup used, ${step.fallbackFromModel} was busy`,
    step.attempts !== null && step.attempts > 1 && `${step.attempts} attempts`,
    step.inputTokens !== null && `${step.inputTokens + (step.outputTokens ?? 0)} tokens`,
  ].filter(Boolean)
  const output = step.output as (AnalysisReport & AssessmentAdvice) | null

  return (
    <Card variant="outlined">
      <CardContent>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
          <Box>
            <Typography variant="h6">{number}. {agent.name}</Typography>
            <Typography variant="body2" color="text.secondary">{agent.does}</Typography>
            {details.length > 0 && <Typography variant="caption" color="text.secondary">{details.join(' · ')}</Typography>}
          </Box>
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexShrink: 0 }}>
            <Chip size="small" color={stepChip[step.status].color} label={stepChip[step.status].label} />
            {step.resultKind && step.resultId && (
              <Button component={RouterLink} to={resultLink[step.resultKind].to(step.resultId)} size="small" variant="contained">{resultLink[step.resultKind].label}</Button>
            )}
          </Stack>
        </Stack>
        {step.message && <Alert severity={step.status === 'Failed' ? 'error' : step.status === 'Partial' ? 'warning' : 'info'} sx={{ mt: 1.5 }}>{step.message}</Alert>}
        {output && (
          <Box sx={{ mt: 1.5 }}>
            <Typography variant="body1">{withNames(output.summary, run)}</Typography>
            {output.points?.map((p) => (
              <Box key={p.topic + p.evidence} sx={{ mt: 1.5 }}>
                <Typography variant="subtitle2">{p.topic}</Typography>
                <Typography variant="body2">{withNames(p.observation, run)}</Typography>
                <Typography variant="body2" color="text.secondary">{withNames(p.evidence, run)}</Typography>
                <Typography variant="body2"><strong>Next:</strong> {withNames(p.nextStep, run)}</Typography>
              </Box>
            ))}
            {step.key === 'assessment-intelligence' && <Suggestions advice={output} run={run} check={step.evidence as AssessmentCheck} />}
            <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}><strong>What this cannot tell:</strong> {output.limitations}</Typography>
          </Box>
        )}
        {step.evidence !== null && (
          <Accordion disableGutters elevation={0} sx={{ mt: 1.5, bgcolor: 'transparent', '&::before': { display: 'none' } }}>
            <AccordionSummary expandIcon={<ExpandMoreIcon />} sx={{ px: 0 }}><Typography variant="subtitle2">Figures calculated by the software</Typography></AccordionSummary>
            <AccordionDetails sx={{ px: 0 }}><Evidence step={step} run={run} /></AccordionDetails>
          </Accordion>
        )}
      </CardContent>
    </Card>
  )
}

/** The agents only see codes such as S-104 (students) and A1 (assessments). Names and titles are put in here, on our own page. */
function withNames(text: string, run: OrchestrationRun) {
  const check = run.steps.find((s) => s.key === 'assessment-intelligence')?.evidence as AssessmentCheck | null | undefined
  return text
    .replace(/\bS-\d+\b/g, (code) => run.students.find((s) => s.code === code)?.name ?? code)
    .replace(/\bA\d+\b(?!-)/g, (code) => check?.assessments.find((a) => a.assessment === code)?.title ?? code)
}

function Suggestions({ advice, check, run }: { advice: AssessmentAdvice; check: AssessmentCheck; run: OrchestrationRun }) {
  const queryClient = useQueryClient()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const titleOf = (section: string) => {
    const assessment = check.assessments.find((a) => a.sections.some((s) => s.section === section))
    return assessment ? `${assessment.title}, part ${assessment.sections.findIndex((s) => s.section === section) + 1}` : section
  }

  async function apply(section: string, topic: string) {
    setBusy(true)
    setError(null)
    try {
      await api(`/api/v1/ai/orchestration/runs/${run.info.id}/topic-suggestions`, 'POST', { section, topic })
      await queryClient.invalidateQueries({ queryKey: ['orchestration-run', run.info.id] })
      await queryClient.invalidateQueries({ queryKey: ['class-insights'] })
      await queryClient.invalidateQueries({ queryKey: ['questions'] })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Something went wrong.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Stack spacing={1} sx={{ mt: 1.5 }}>
      {advice.suggestions.length === 0 && <Typography variant="body2">No topic could be suggested with good reason. Set the topics by hand under Scores.</Typography>}
      {advice.suggestions.map((s) => (
        <Stack key={s.section} direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
          <Typography variant="body2"><strong>{titleOf(s.section)}: {s.topic}.</strong> {s.reason}</Typography>
          {run.mappedSections.includes(s.section)
            ? <Chip size="small" color="success" label="Topic set" />
            : <Button size="small" variant="outlined" disabled={busy} onClick={() => void apply(s.section, s.topic)}>Accept topic</Button>}
        </Stack>
      ))}
      {error && <Alert severity="error" onClose={() => setError(null)}>{error}</Alert>}
    </Stack>
  )
}

function FiguresTable({ label, head, rows }: { label: string; head: string[]; rows: ReactNode[][] }) {
  return (
    <TableContainer>
      <Table size="small" aria-label={label}>
        <TableHead><TableRow>{head.map((h, i) => <TableCell key={h} align={i === 0 ? 'left' : 'right'}>{h}</TableCell>)}</TableRow></TableHead>
        <TableBody>
          {rows.map((cells, r) => <TableRow key={r}>{cells.map((c, i) => <TableCell key={i} align={i === 0 ? 'left' : 'right'}>{c}</TableCell>)}</TableRow>)}
        </TableBody>
      </Table>
    </TableContainer>
  )
}

const pct = (value: number) => `${formatScore(value)}%`

function Evidence({ step, run }: { step: OrchestrationStep; run: OrchestrationRun }) {
  switch (step.key) {
    case 'assessment-intelligence': {
      const e = step.evidence as AssessmentCheck
      return (
        <>
          <FiguresTable label="Assessment structure" head={['Assessment', 'Parts', 'Parts with a topic']}
            rows={e.assessments.map((a) => [a.title, a.sections.length, a.sections.filter((s) => s.topic).length])} />
          <Box component="ul" sx={{ mb: 0, pl: 2.5 }}>
            {e.issues.map((i) => <li key={i}><Typography variant="body2">{i}</Typography></li>)}
            {e.issues.length === 0 && <li><Typography variant="body2">No problems found.</Typography></li>}
          </Box>
        </>
      )
    }
    case 'performance-analysis': {
      const e = step.evidence as ClassPerformance
      return (
        <FiguresTable label="Topic figures" head={['Topic', 'Average', 'Median', 'Lowest', 'Highest', 'Below threshold']}
          rows={e.topicsWeakestFirst.map((t) => [t.topic, pct(t.averagePercent), pct(t.medianPercent), pct(t.lowestPercent), pct(t.highestPercent), `${t.studentsBelowThreshold} of ${t.studentsWithData}`])} />
      )
    }
    case 'learning-gap-detection': {
      const e = step.evidence as GapDetection
      return (
        <Stack spacing={1.5}>
          {e.gaps.map((g) => (
            <Box key={g.topic}>
              <Typography variant="subtitle2">{g.topic} · {g.spread} · {g.evidenceStrength} evidence · class average {pct(g.classAveragePercent)}</Typography>
              <Typography variant="body2">{g.students.map((s) => `${withNames(s.student, run)} ${pct(s.percent)}`).join(', ')}</Typography>
            </Box>
          ))}
        </Stack>
      )
    }
    case 'progress-monitoring': {
      const e = step.evidence as ProgressEvidence
      return (
        <>
          <FiguresTable label="Measured change" head={['Support group', 'Reassessed', 'Median change', 'Improved', 'Same', 'Declined']}
            rows={e.groups.map((g) => [`${g.group}: ${g.topic}`, `${g.reassessed} of ${g.students}`, signedPoints(g.medianChangePoints), g.improved, g.aboutTheSame, g.declined])} />
          <Box component="ul" sx={{ mb: 0, pl: 2.5 }}>{e.caveats.map((c) => <li key={c}><Typography variant="body2">{c}</Typography></li>)}</Box>
        </>
      )
    }
    default:
      return null
  }
}
