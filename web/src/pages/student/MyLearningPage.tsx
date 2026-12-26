import { useEffect, useState } from 'react'
import { useLocation, useSearchParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  Box,
  Card,
  CardContent,
  Checkbox,
  Chip,
  FormControlLabel,
  LinearProgress,
  MenuItem,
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
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../../api/client'
import type { MyLearning, MyPath, MySubjectTopics } from '../../api/types'
import { formatDate, greeting } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { formatScore } from '../../components/Pickers'
import { QueryState } from '../../components/QueryState'
import { ReleasedResultsCard } from '../results/ReleasedResults'
import { colors } from '../../theme/theme'

const key = ['my-learning']

function TopicBars({ topics, color }: { topics: { label: string; percent: number }[]; color: string }) {
  return (
    <Stack spacing={1.5}>
      {topics.map((t) => (
        <Box key={t.label}>
          <Stack direction="row" sx={{ justifyContent: 'space-between' }}>
            <Typography variant="body2">{t.label}</Typography>
            <Typography variant="body2" color="text.secondary">{formatScore(t.percent)}%</Typography>
          </Stack>
          <LinearProgress
            variant="determinate" value={t.percent} aria-label={`${t.label}: ${formatScore(t.percent)}%`}
            sx={{ height: 8, borderRadius: 4, bgcolor: 'rgba(255,255,255,0.08)', '& .MuiLinearProgress-bar': { bgcolor: color, borderRadius: 4 } }}
          />
        </Box>
      ))}
    </Stack>
  )
}

function Topics({ subjects, term }: { subjects: MySubjectTopics[]; term: string }) {
  const all = subjects.flatMap((s) => s.topics.map((t) => ({ label: `${s.subjectName}: ${t.topic}`, percent: t.percent, level: t.level })))
  const strong = all.filter((t) => t.level === 'Strength').sort((a, b) => b.percent - a.percent).slice(0, 5)
  const next = all.filter((t) => t.level === 'Gap').sort((a, b) => a.percent - b.percent).slice(0, 5)
  return (
    <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: '1fr 1fr' }, mb: 3 }}>
      <Card><CardContent>
        <Typography variant="h6" component="h2">What you do well</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>Your strongest topics in {term}.</Typography>
        {strong.length > 0 ? <TopicBars topics={strong} color={colors.teal} /> : <Typography variant="body2">Your strong topics will show here as you keep learning. Every bit of practice counts.</Typography>}
      </CardContent></Card>
      <Card><CardContent>
        <Typography variant="h6" component="h2">What to work on next</Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>More practice here will help you most. You can improve all of these.</Typography>
        {next.length > 0 ? <TopicBars topics={next} color={colors.amber} /> : <Typography variant="body2">Nothing stands out right now. Well done, keep going!</Typography>}
      </CardContent></Card>
    </Box>
  )
}

function Progress({ subjects }: { subjects: MySubjectTopics[] }) {
  const withData = subjects.filter((s) => s.progress.length > 0)
  const [chosen, setChosen] = useState('')
  const subject = withData.find((s) => s.subjectId === chosen) ?? withData.reduce<MySubjectTopics | undefined>((a, b) => (a && a.progress.length >= b.progress.length ? a : b), undefined)
  if (!subject) return null
  const points = subject.progress.map((p, i) => ({
    index: i,
    label: p.kind === 'Diagnostic' && p.topics.length > 0 ? `${p.title} (${p.topics.join(', ')} only)` : p.title,
    date: formatDate(p.date) ?? '',
    percent: p.percent,
  }))
  return (
    <Card sx={{ mb: 3 }}><CardContent>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ justifyContent: 'space-between', mb: 2 }}>
        <Box>
          <Typography variant="h6" component="h2">Your progress over time</Typography>
          <Typography variant="body2" color="text.secondary">Your own marks in each test, as a percentage. Tests differ in difficulty, so look at the general direction.</Typography>
        </Box>
        <TextField select size="small" label="Subject" value={subject.subjectId} onChange={(e) => setChosen(e.target.value)} sx={{ minWidth: 180 }}>
          {withData.map((s) => <MenuItem key={s.subjectId} value={s.subjectId}>{s.subjectName}</MenuItem>)}
        </TextField>
      </Stack>
      <Box sx={{ height: 220 }} aria-hidden>
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={points} margin={{ top: 8, right: 24, left: -16, bottom: 0 }}>
            <CartesianGrid stroke={colors.border} vertical={false} />
            <XAxis dataKey="index" tickFormatter={(i: number) => points[i]?.date ?? ''} stroke="#94A3B8" fontSize={12} />
            <YAxis domain={[0, 100]} unit="%" stroke="#94A3B8" fontSize={12} />
            <Tooltip
              labelFormatter={(i) => points[Number(i)]?.label ?? ''} formatter={(v) => [`${formatScore(Number(v))}%`, 'Your mark']}
              contentStyle={{ background: '#111a33', border: `1px solid ${colors.border}`, borderRadius: 12 }}
            />
            <Line dataKey="percent" stroke={colors.primary} strokeWidth={3} dot={{ r: 5, fill: colors.primary }} isAnimationActive={false} />
          </LineChart>
        </ResponsiveContainer>
      </Box>
      <Box component="ul" sx={{ m: 0, mt: 1, pl: 2.5 }}>
        {points.map((p) => <li key={p.index}><Typography variant="body2">{p.date ? `${p.date}: ` : ''}{p.label}, {formatScore(p.percent)}%</Typography></li>)}
      </Box>
    </CardContent></Card>
  )
}

function Path({ path }: { path: MyPath }) {
  const queryClient = useQueryClient()
  const mark = useMutation({
    mutationFn: ({ id, done }: { id: string; done: boolean }) => api(`/api/v1/my-learning/activities/${id}`, 'PUT', { done }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: key }),
  })
  const percent = path.total === 0 ? 0 : Math.round((path.done / path.total) * 100)
  return (
    <Card sx={{ mb: 2 }}><CardContent>
      <Typography variant="h6" component="h3">{path.subjectName}</Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>{path.termLabel} · your next check-up is on {formatDate(path.reassessmentDate)}</Typography>
      <Typography variant="body1" sx={{ mb: 2 }}>{path.summary}</Typography>
      <Typography variant="body2">{path.done} of {path.total} done{path.done === path.total && path.total > 0 ? '. Great work!' : ''}</Typography>
      <LinearProgress variant="determinate" value={percent} aria-label="Learning path progress" sx={{ height: 8, borderRadius: 4, my: 1 }} />
      {mark.error && <Alert severity="error" sx={{ mb: 1 }}>That did not save. Please try again.</Alert>}
      {path.weeks.map((w) => (
        <Box key={w.week} sx={{ mt: 2 }}>
          <Typography variant="subtitle1" sx={{ fontWeight: 650 }}>Week {w.week}: {w.topic}</Typography>
          <Typography variant="body2" sx={{ mb: 0.5 }}><strong>Goal:</strong> {w.objective}</Typography>
          {w.resources.length > 0 && <Typography variant="body2" color="text.secondary">You need: {w.resources.join(', ')}</Typography>}
          <Stack sx={{ my: 0.5 }}>
            {w.items.map((item) => (
              <FormControlLabel
                key={item.id}
                sx={{ alignItems: 'flex-start', mr: 0 }}
                control={<Checkbox size="small" checked={item.done} disabled={mark.isPending} onChange={(e) => mark.mutate({ id: item.id, done: e.target.checked })} />}
                label={<Typography variant="body2" sx={{ pt: 1 }}>{item.kind === 'PracticeQuestion' && <Chip size="small" label="Practice" sx={{ mr: 1 }} />}{item.text}</Typography>}
              />
            ))}
          </Stack>
          <Typography variant="body2"><strong>Target for the week:</strong> {w.target}</Typography>
        </Box>
      ))}
    </CardContent></Card>
  )
}

/** A student's own page. No position, class average or comparison with anyone else. */
export function MyLearningPage() {
  const page = useQuery({ queryKey: key, queryFn: () => api<MyLearning>('/api/v1/my-learning') })
  const data = page.data
  const [search] = useSearchParams()
  const { hash } = useLocation()
  // A notification links to one part of this page.
  const target = search.get('term') ? `term-${search.get('term')}` : hash.slice(1)
  const loaded = Boolean(data)
  useEffect(() => {
    if (loaded && target) document.getElementById(target)?.scrollIntoView({ block: 'start' })
  }, [loaded, target])
  return (
    <>
      <PageHeader title={data ? `${greeting()}, ${data.firstName}` : 'My learning'} subtitle={data?.className ? `${data.className} · This page is only about you and your own learning.` : undefined} />
      <QueryState isLoading={page.isLoading} error={page.error} />
      {data && (
        <>
          <ReleasedResultsCard />
          {data.results.length === 0 && <Alert severity="info" sx={{ mb: 3 }}>Your term results are not published yet. They will appear here when your school publishes them.</Alert>}
          {data.topicsTermLabel && <Topics subjects={data.subjects} term={data.topicsTermLabel} />}
          <Typography id="learning-path" variant="h5" component="h2" sx={{ mb: 1 }}>My learning path</Typography>
          {data.paths.length === 0 && <Alert severity="info" sx={{ mb: 3 }}>No learning path yet. When your teacher approves one, you can follow it here week by week.</Alert>}
          {data.paths.map((p) => <Path key={p.id} path={p} />)}
          <Box sx={{ mt: 3 }}><Progress subjects={data.subjects} /></Box>
          {data.results.map((r) => (
            <Card key={r.termId} id={`term-${r.termId}`} sx={{ mb: 3 }}><CardContent>
              <Typography variant="h6" component="h2">My results: {r.termLabel}</Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>{r.className}{r.average !== null && ` · average ${formatScore(r.average)}`}</Typography>
              <TableContainer>
                <Table size="small" aria-label={`Results for ${r.termLabel}`}>
                  <TableHead><TableRow>
                    <TableCell>Subject</TableCell>
                    {r.components.map((c) => <TableCell key={c.code} align="right">{c.code} /{formatScore(c.maxScore)}</TableCell>)}
                    <TableCell align="right">Total</TableCell><TableCell>Grade</TableCell>
                  </TableRow></TableHead>
                  <TableBody>
                    {r.subjects.map((s) => (
                      <TableRow key={s.subjectName}>
                        <TableCell>{s.subjectName}</TableCell>
                        {s.componentScores.map((x, i) => <TableCell key={r.components[i]?.code ?? i} align="right">{x === null ? '–' : formatScore(x)}</TableCell>)}
                        <TableCell align="right">{s.total === null ? '–' : formatScore(s.total)}</TableCell>
                        <TableCell>{s.isIncomplete ? 'Not complete' : `${s.grade ?? ''} ${s.remark ?? ''}`}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            </CardContent></Card>
          ))}
        </>
      )}
    </>
  )
}
