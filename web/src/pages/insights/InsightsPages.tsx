import { useMemo, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams } from 'react-router'
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Divider,
  Drawer,
  IconButton,
  LinearProgress,
  Link,
  List,
  ListItem,
  ListItemText,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from '@mui/material'
import AutoAwesomeIcon from '@mui/icons-material/AutoAwesomeOutlined'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import CloseIcon from '@mui/icons-material/Close'
import { ApiError, api } from '../../api/client'
import type { AiStatus, ClassInsights, InsightOption, MasteryLevel, StudentInsights, TopicMastery } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { formatDate } from '../../components/format'
import { ProgressCard } from '../../components/ProgressCard'
import { PageHeader } from '../../components/PageHeader'
import { DraftLearningPathButton } from '../orchestration/LearningPathPages'
import { DraftParentReportButton } from './ParentReportPages'
import { runAiJob, type AiJobStatus } from '../../api/aiJobs'
import { QueryState } from '../../components/QueryState'
import { SelectField, formatScore, useTerms } from '../../components/Pickers'
import { colors } from '../../theme/theme'

export const levelColor: Record<MasteryLevel, string> = {
  Gap: colors.coral,
  Developing: colors.amber,
  Strength: colors.teal,
  NoData: 'rgba(255,255,255,0.12)',
}

export const levelLabel: Record<MasteryLevel, string> = {
  Gap: 'Gap',
  Developing: 'Developing',
  Strength: 'Strength',
  NoData: 'No data',
}

function percent(value: number | null | undefined) {
  return value === null || value === undefined ? '—' : `${formatScore(value)}%`
}

function Legend({ threshold }: { threshold: number }) {
  const items: [MasteryLevel, string][] = [
    ['Gap', `below ${threshold}%`],
    ['Developing', `${threshold}% to 69.9%`],
    ['Strength', '70% or more'],
    ['NoData', 'no topic scores'],
  ]
  return (
    <Stack direction="row" spacing={2} sx={{ flexWrap: 'wrap', rowGap: 1 }} aria-label="Colour key">
      {items.map(([level, text]) => (
        <Stack key={level} direction="row" spacing={0.75} sx={{ alignItems: 'center' }}>
          <Box sx={{ width: 12, height: 12, borderRadius: '3px', bgcolor: levelColor[level] }} />
          <Typography variant="body2" color="text.secondary">
            <strong>{levelLabel[level]}</strong> {text}
          </Typography>
        </Stack>
      ))}
      <Typography variant="body2" color="text.secondary">* limited evidence: one assessment with fewer than 5 questions on the topic</Typography>
    </Stack>
  )
}

/** Class insights: weakest topics, students needing support, and a students-by-topics heatmap. */
export function InsightsPage() {
  const { can } = useAuth()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { terms, termId, setTermId } = useTerms()
  const options = useQuery({
    queryKey: ['insight-options', termId],
    queryFn: () => api<InsightOption[]>(`/api/v1/insights/options?termId=${termId}`),
    enabled: Boolean(termId),
  })
  const [picked, setPicked] = useState('')
  const optionKey = (o: InsightOption) => `${o.schoolClassId}|${o.subjectId}`
  const selected = useMemo(() => {
    const list = options.data ?? []
    return list.find((o) => optionKey(o) === picked) ?? list.find((o) => o.subjectCode === 'MTH') ?? list[0]
  }, [options.data, picked])

  const insights = useQuery({
    queryKey: ['class-insights', termId, selected?.schoolClassId, selected?.subjectId],
    queryFn: () => api<ClassInsights>(`/api/v1/insights/classes/${termId}/${selected!.schoolClassId}/${selected!.subjectId}`),
    enabled: Boolean(termId && selected),
  })
  const aiStatus = useQuery({ queryKey: ['ai-status'], queryFn: () => api<AiStatus>('/api/v1/ai/status') })
  const [suggesting, setSuggesting] = useState(false)
  const [jobStatus, setJobStatus] = useState<AiJobStatus | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function suggest() {
    if (!insights.data) return
    setSuggesting(true)
    setError(null)
    try {
      const id = await runAiJob('/api/v1/ai/jobs/interventions', {
        termId,
        schoolClassId: insights.data.schoolClassId,
        subjectId: insights.data.subjectId,
      }, setJobStatus)
      await queryClient.invalidateQueries({ queryKey: ['recommendations'] })
      navigate(`/ai-reviews/${id}`)
    } catch (e) {
      setError(e instanceof ApiError || e instanceof Error ? e.message : 'Something went wrong.')
    } finally {
      setSuggesting(false)
      setJobStatus(null)
    }
  }

  const data = insights.data
  const gaps = data?.topicsWeakestFirst.filter((t) => t.studentsBelowThreshold > 0) ?? []

  return (
    <>
      <PageHeader
        title="Learning insights"
        subtitle="Topic mastery from this term's CA, exam and diagnostic checks: marks earned out of marks available per topic. Absences are left out."
        action={
          can('ai.generate') && data?.enoughData ? (
            <Tooltip title={aiStatus.data && !aiStatus.data.configured ? aiStatus.data.message : 'The AI proposes a plan from this evidence. You review it before anything is used.'}>
              <span>
                <Button
                  variant="contained"
                  startIcon={suggesting ? <CircularProgress size={18} color="inherit" /> : <AutoAwesomeIcon />}
                  onClick={suggest}
                  disabled={suggesting || gaps.length === 0 || aiStatus.data?.configured === false}
                >
                  {suggesting ? (jobStatus === 'Queued' ? 'Waiting in the queue…' : 'Generating… (up to a minute)') : 'Suggest interventions'}
                </Button>
              </span>
            </Tooltip>
          ) : undefined
        }
      />
      <Stack direction="row" spacing={2} sx={{ mb: 2, flexWrap: 'wrap', rowGap: 1.5, alignItems: 'center' }}>
        <SelectField label="Term" value={termId} onChange={setTermId} options={terms.map((t) => ({ id: t.id, label: t.label }))} minWidth={240} />
        <SelectField
          label="Class and subject"
          value={selected ? optionKey(selected) : ''}
          onChange={setPicked}
          options={(options.data ?? []).map((o) => ({ id: optionKey(o), label: `${o.className} · ${o.subjectName}` }))}
          minWidth={280}
        />
        {aiStatus.data && !aiStatus.data.configured && can('ai.generate') && (
          <Chip variant="outlined" color="warning" label="AI is not configured" />
        )}
      </Stack>
      {error && <Alert severity="error" onClose={() => setError(null)} sx={{ mb: 2 }}>{error}</Alert>}
      <QueryState isLoading={options.isLoading || insights.isLoading} error={options.error ?? insights.error} />
      {options.data?.length === 0 && <Alert severity="info">You have no classes for this term.</Alert>}
      {data && !data.enoughData && <Alert severity="info">{data.message}</Alert>}
      {data?.enoughData && (
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1 }}>
            <Chip label={`${data.className} · ${data.subjectName}`} color="primary" />
            <Chip variant="outlined" label={`${data.assessmentCount} assessments`} />
            <Chip variant="outlined" label={`${data.students.length} students`} />
            <Chip variant="outlined" label={`Gap threshold ${data.threshold}%`} />
          </Stack>

          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))', xl: 'repeat(4, minmax(0, 1fr))' } }}>
            {data.topicsWeakestFirst.map((topic, index) => (
              <Card key={topic.topicId} variant="outlined">
                <CardContent>
                  <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'baseline' }}>
                    <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
                      {index === 0 && topic.averageMastery !== null ? 'Weakest: ' : ''}
                      {topic.name}
                    </Typography>
                    <Typography variant="h6">{percent(topic.averageMastery)}</Typography>
                  </Stack>
                  <LinearProgress
                    variant="determinate"
                    value={topic.averageMastery ?? 0}
                    aria-label={`${topic.name} class average ${percent(topic.averageMastery)}`}
                    sx={{ my: 1, height: 8, borderRadius: 4, '& .MuiLinearProgress-bar': { bgcolor: topic.averageMastery !== null && topic.averageMastery < data.threshold ? colors.coral : topic.averageMastery !== null && topic.averageMastery >= 70 ? colors.teal : colors.amber } }}
                  />
                  <Typography variant="body2" color="text.secondary">
                    Class average · {topic.studentsBelowThreshold} of {topic.studentsWithData} below {data.threshold}%
                  </Typography>
                  {topic.needingSupport.length > 0 && (
                    <>
                      <Typography variant="overline" color="text.secondary" sx={{ display: 'block', mt: 1 }}>Needs support</Typography>
                      <Stack spacing={0.25}>
                        {topic.needingSupport.map((s) => (
                          <Link key={s.studentId} component={RouterLink} to={`/insights/students/${termId}/${s.studentId}`} underline="hover" variant="body2">
                            {s.name} · {percent(s.percent)}{s.limitedEvidence ? '*' : ''}
                          </Link>
                        ))}
                      </Stack>
                    </>
                  )}
                </CardContent>
              </Card>
            ))}
          </Box>

          <Box>
            <Typography variant="h6" sx={{ mb: 1 }}>Students by topic</Typography>
            <Legend threshold={data.threshold} />
          </Box>
          <TableContainer component={Paper} sx={{ maxHeight: 640 }}>
            <Table size="small" stickyHeader aria-label={`${data.className} ${data.subjectName} topic mastery by student`}>
              <TableHead>
                <TableRow>
                  <TableCell>Student</TableCell>
                  {data.topicsInOrder.map((t) => (
                    <TableCell key={t.topicId} align="center">{t.name}</TableCell>
                  ))}
                </TableRow>
              </TableHead>
              <TableBody>
                {data.students.map((s) => (
                  <TableRow key={s.studentId} hover>
                    <TableCell>
                      <Link component={RouterLink} to={`/insights/students/${termId}/${s.studentId}`} underline="hover">{s.name}</Link>
                      <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>{s.admissionNumber}</Typography>
                    </TableCell>
                    {data.topicsInOrder.map((t) => {
                      const cell = s.topics.find((c) => c.topicId === t.topicId)!
                      return (
                        <TableCell key={t.topicId} align="center" sx={{ p: 0.5 }}>
                          <Box
                            title={`${t.name}: ${levelLabel[cell.level]}${cell.percent !== null ? `, ${percent(cell.percent)} from ${cell.assessmentCount} assessment(s)` : ''}`}
                            sx={{
                              borderRadius: 1.5,
                              py: 0.75,
                              fontWeight: 600,
                              bgcolor: cell.level === 'NoData' ? levelColor.NoData : `${levelColor[cell.level]}33`,
                              border: `1px solid ${levelColor[cell.level]}`,
                              color: 'text.primary',
                            }}
                          >
                            {percent(cell.percent)}{cell.limitedEvidence ? '*' : ''}
                          </Box>
                        </TableCell>
                      )
                    })}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        </Stack>
      )}
    </>
  )
}

/** One student's topic mastery across the subjects the user may see, with the evidence behind each figure. */
export function StudentInsightPage() {
  const { termId = '', studentId = '' } = useParams()
  const navigate = useNavigate()
  const insights = useQuery({
    queryKey: ['student-insights', termId, studentId],
    queryFn: () => api<StudentInsights>(`/api/v1/insights/students/${termId}/${studentId}`),
  })
  const [open, setOpen] = useState<{ subject: string; topic: TopicMastery } | null>(null)
  const { can } = useAuth()
  const data = insights.data

  return (
    <>
      <Button startIcon={<ArrowBackIcon />} onClick={() => navigate(-1)} sx={{ mb: 1 }}>Back</Button>
      <PageHeader
        title={data ? data.name : 'Student insight'}
        subtitle={data ? `${data.admissionNumber} · ${data.className} · ${data.termLabel}. Select a topic to see the evidence.` : undefined}
        action={data && can('ai.generate') ? <DraftParentReportButton termId={termId} studentId={studentId} /> : undefined}
      />
      <QueryState isLoading={insights.isLoading} error={insights.error} />
      {data && (
        <Stack spacing={2}>
          <Legend threshold={data.threshold} />
          <ProgressCard studentId={studentId} />
          {data.subjects.length === 0 && <Alert severity="info">No subjects with assessments this term.</Alert>}
          <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', lg: 'repeat(2, minmax(0, 1fr))' } }}>
            {data.subjects.map((subject) => (
              <Card key={subject.subjectId} variant="outlined">
                <CardContent>
                  <Typography variant="h6" sx={{ mb: 1 }}>{subject.subjectName}</Typography>
                  {!subject.enoughData && <Alert severity="info">{subject.message}</Alert>}
                  <Stack spacing={1.25}>
                    {subject.topics.map((topic) => (
                      <Box
                        key={topic.topicId}
                        component="button"
                        type="button"
                        onClick={() => setOpen({ subject: subject.subjectName, topic })}
                        disabled={topic.level === 'NoData'}
                        aria-label={`${topic.name}: ${levelLabel[topic.level]} ${percent(topic.percent)}. Show evidence`}
                        sx={{ all: 'unset', cursor: topic.level === 'NoData' ? 'default' : 'pointer', display: 'block', borderRadius: 1, p: 0.5, '&:hover, &:focus-visible': { bgcolor: 'action.hover' } }}
                      >
                        <Stack direction="row" sx={{ justifyContent: 'space-between' }}>
                          <Typography variant="body2" sx={{ fontWeight: 600 }}>{topic.name}</Typography>
                          <Typography variant="body2">
                            {percent(topic.percent)}{topic.limitedEvidence ? '*' : ''} · {levelLabel[topic.level]}
                          </Typography>
                        </Stack>
                        <Box sx={{ position: 'relative', mt: 0.5 }}>
                          <LinearProgress
                            variant="determinate"
                            value={topic.percent ?? 0}
                            sx={{ height: 10, borderRadius: 5, '& .MuiLinearProgress-bar': { bgcolor: levelColor[topic.level] } }}
                          />
                          <Box title={`Gap threshold ${data.threshold}%`} sx={{ position: 'absolute', top: -3, bottom: -3, left: `${data.threshold}%`, width: 2, bgcolor: 'text.secondary' }} />
                        </Box>
                      </Box>
                    ))}
                  </Stack>
                  {can('ai.generate') && subject.topics.some((t) => t.level === 'Gap') && (
                    <DraftLearningPathButton termId={termId} studentId={studentId} subjectId={subject.subjectId} />
                  )}
                </CardContent>
              </Card>
            ))}
          </Box>
        </Stack>
      )}
      <Drawer anchor="right" open={open !== null} onClose={() => setOpen(null)} slotProps={{ paper: { sx: { width: { xs: '100%', sm: 420 }, p: 3, bgcolor: colors.popover } } }}>
        {open && (
          <>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
              <Typography variant="h6">{open.subject}: {open.topic.name}</Typography>
              <IconButton onClick={() => setOpen(null)} aria-label="Close evidence"><CloseIcon /></IconButton>
            </Stack>
            <Typography variant="h4" sx={{ mt: 1 }}>{percent(open.topic.percent)}</Typography>
            <Typography color="text.secondary">
              {formatScore(open.topic.earned)} of {formatScore(open.topic.available)} marks from {open.topic.assessmentCount} assessment(s){open.topic.questionCount > 0 ? `, ${open.topic.questionCount} question(s)` : ''} · {levelLabel[open.topic.level]}
            </Typography>
            <Typography color="text.secondary">Confidence in this figure: {open.topic.confidence.toLowerCase()}</Typography>
            {open.topic.limitedEvidence && (
              <Alert severity="warning" sx={{ mt: 2 }}>Limited evidence: this figure rests on one assessment with few or no separate questions. A short check would confirm it.</Alert>
            )}
            <Divider sx={{ my: 2 }} />
            <Typography variant="overline" color="text.secondary">Evidence</Typography>
            <List dense>
              {open.topic.evidence.map((e, i) => (
                <ListItem key={`${e.assessmentId}-${i}`} disableGutters>
                  <ListItemText
                    primary={`${e.assessmentTitle}: ${formatScore(e.score)} / ${formatScore(e.maxScore)}`}
                    secondary={`${e.kind === 'Diagnostic' ? 'Diagnostic check' : 'Term assessment'}${e.questionCount ? ` · ${e.questionCount} question(s)` : ''}${e.date ? ` · ${formatDate(e.date)}` : ''}`}
                  />
                </ListItem>
              ))}
            </List>
          </>
        )}
      </Drawer>
    </>
  )
}
