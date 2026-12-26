import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Alert, Box, Card, CardContent, MenuItem, Stack, TextField, Typography } from '@mui/material'
import { CartesianGrid, Line, LineChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../api/client'
import type { StudentProgress } from '../api/types'
import { colors } from '../theme/theme'
import { formatDate } from './format'
import { useChartIntro } from './motion'
import { formatScore } from './Pickers'

/** One student's marks over every term and session. Without a studentId it is the signed-in student's own. */
export function ProgressCard({ studentId, title }: { studentId?: string; title?: string }) {
  const progress = useQuery({
    queryKey: ['student-progress', studentId ?? 'me'],
    queryFn: () => api<StudentProgress>(studentId ? `/api/v1/students/${studentId}/progress` : '/api/v1/my-learning/progress'),
  })
  const intro = useChartIntro(Boolean(progress.data))
  const [chosen, setChosen] = useState('')
  const subjects = progress.data?.subjects ?? []
  const count = (s: StudentProgress['subjects'][number]) => s.terms.reduce((n, t) => n + t.points.length, 0)
  const subject = subjects.find((s) => s.subjectId === chosen) ?? [...subjects].sort((a, b) => b.repeated.length - a.repeated.length || count(b) - count(a))[0]
  if (progress.error) return <Alert severity="error" sx={{ mb: 3 }}>The progress chart could not be loaded.</Alert>
  if (!progress.data || !subject) return null
  const mine = !studentId
  const points = subject.terms.flatMap((t) => t.points.map((p) => ({ ...p, term: t.termLabel }))).map((p, i) => ({
    index: i, term: p.term, percent: p.percent, date: formatDate(p.date) ?? '',
    label: p.kind === 'Diagnostic' && p.topics.length > 0 ? `${p.title} (${p.topics.join(', ')} only)` : p.title,
  }))
  return (
    <Card sx={{ mb: 3 }}><CardContent>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ justifyContent: 'space-between', mb: 2 }}>
        <Box>
          <Typography variant="h6" component="h2">{title ?? 'Progress over time'}</Typography>
          <Typography variant="body2" color="text.secondary">Marks in each test over every term, as a percentage. Tests differ in difficulty, so look at the general direction.</Typography>
        </Box>
        <TextField select size="small" label="Subject" value={subject.subjectId} onChange={(e) => setChosen(e.target.value)} sx={{ minWidth: 180 }}>
          {subjects.map((s) => <MenuItem key={s.subjectId} value={s.subjectId}>{s.subjectName}</MenuItem>)}
        </TextField>
      </Stack>
      {subject.repeated.length > 0 && (
        <Alert severity={mine ? 'info' : 'warning'} sx={{ mb: 2 }}>
          {mine ? 'More practice will help you here: ' : `Weak more than once (under ${progress.data.threshold}%), and still weak in the latest test: `}
          {subject.repeated.map((r) => `${r.topic} (${r.percents.map((p) => `${formatScore(p)}%`).join(', then ')})`).join('; ')}.
        </Alert>
      )}
      <Box sx={{ height: 220 }} aria-hidden>
        <ResponsiveContainer width="100%" height="100%">
          <LineChart data={points} margin={{ top: 8, right: 24, left: -16, bottom: 0 }}>
            <CartesianGrid stroke={colors.border} vertical={false} />
            <XAxis dataKey="index" tickFormatter={(i: number) => points[i]?.date ?? ''} stroke={colors.textMuted} fontSize={12} />
            <YAxis domain={[0, 100]} unit="%" stroke={colors.textMuted} fontSize={12} />
            {points.map((p, i) => i > 0 && p.term !== points[i - 1].term && <ReferenceLine key={p.index} x={p.index} stroke={colors.textMuted} strokeDasharray="4 4" />)}
            <Tooltip
              labelFormatter={(i) => `${points[Number(i)]?.label ?? ''}, ${points[Number(i)]?.term ?? ''}`} formatter={(v) => [`${formatScore(Number(v))}%`, mine ? 'Your mark' : 'Mark']}
              contentStyle={{ background: colors.popover, border: `1px solid ${colors.border}`, borderRadius: 12 }}
            />
            <Line dataKey="percent" stroke={colors.violetText} strokeWidth={3} dot={{ r: 5, fill: colors.violetText }} isAnimationActive={intro} animationDuration={600} />
          </LineChart>
        </ResponsiveContainer>
      </Box>
      {subject.terms.map((t) => (
        <Box key={t.termLabel} sx={{ mt: 1 }}>
          <Typography variant="subtitle2">{t.termLabel} · {t.className}</Typography>
          <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
            {points.filter((p) => p.term === t.termLabel).map((p) => <li key={p.index}><Typography variant="body2">{p.date ? `${p.date}: ` : ''}{p.label}, {formatScore(p.percent)}%</Typography></li>)}
          </Box>
        </Box>
      ))}
    </CardContent></Card>
  )
}
