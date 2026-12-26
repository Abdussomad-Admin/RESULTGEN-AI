import { useQuery } from '@tanstack/react-query'
import { Link as RouterLink, useParams } from 'react-router'
import { Alert, Box, Button, Card, CardContent, LinearProgress, List, ListItemButton, ListItemText, Stack, Typography } from '@mui/material'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import { ApiError, api } from '../../api/client'
import type { ReleasedResult } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { formatDate } from '../../components/format'
import { PageHeader } from '../../components/PageHeader'
import { formatScore } from '../../components/Pickers'
import { QueryState } from '../../components/QueryState'

/** The newest tests a teacher has released, for a student or a parent. Shows nothing when there are none. */
export function ReleasedResultsCard({ showStudent = false }: { showStudent?: boolean }) {
  const released = useQuery({ queryKey: ['released-results'], queryFn: () => api<ReleasedResult[]>('/api/v1/released-results') })
  if (released.error) return <Alert severity="error" sx={{ mb: 3 }}>Could not load the test results.</Alert>
  if (!released.data || released.data.length === 0) return null
  return (
    <Card sx={{ mb: 3 }}><CardContent>
      <Typography variant="h6" component="h2">{showStudent ? 'Test results' : 'My test results'}</Typography>
      <Typography variant="body2" color="text.secondary">Released by the teacher. The full term result comes later.</Typography>
      <List dense>
        {released.data.map((r) => (
          <ListItemButton key={`${r.assessmentId}-${r.studentId}`} component={RouterLink} to={`/released/${r.assessmentId}/${r.studentId}`} sx={{ borderRadius: '12px' }}>
            <ListItemText primary={`${showStudent ? `${r.studentName}: ` : ''}${r.subjectName}, ${r.title}`} secondary={`Released ${formatDate(r.releasedAt)}`} />
            <Typography sx={{ fontWeight: 700, whiteSpace: 'nowrap' }}>{r.total === null ? 'Not complete' : `${formatScore(r.total)} / ${formatScore(r.maxScore)}`}</Typography>
          </ListItemButton>
        ))}
      </List>
    </CardContent></Card>
  )
}

/** One released test: where a notification leads. */
export function ReleasedResultPage() {
  const { assessmentId = '', studentId = '' } = useParams()
  const { me } = useAuth()
  const isStudent = me?.role === 'Student'
  const result = useQuery({
    queryKey: ['released-results', assessmentId, studentId], queryFn: () => api<ReleasedResult>(`/api/v1/released-results/${assessmentId}/${studentId}`),
  })
  const r = result.data
  const gone = result.error instanceof ApiError && result.error.status === 404
  return (
    <>
      <Button component={RouterLink} to={isStudent ? '/' : '/my-results'} startIcon={<ArrowBackIcon />} sx={{ mb: 1 }}>{isStudent ? 'My page' : "My children's results"}</Button>
      <PageHeader title={r ? `${r.subjectName}: ${r.title}` : 'Test result'}
        subtitle={r ? `${isStudent ? '' : `${r.studentName} · `}${r.className} · ${r.termLabel}${r.date ? ` · ${formatDate(r.date)}` : ''}` : undefined} />
      {gone ? <Alert severity="info">This result is not available. The teacher may have taken it back to correct it.</Alert> : <QueryState isLoading={result.isLoading} error={result.error} />}
      {r && (
        <Card sx={{ maxWidth: 640 }}><CardContent>
          <Typography variant="h3" component="p" sx={{ fontWeight: 750 }}>{r.total === null ? 'Not complete' : `${formatScore(r.total)} / ${formatScore(r.maxScore)}`}</Typography>
          <Typography color="text.secondary" sx={{ mb: 3 }}>{r.percent === null ? 'A mark is still missing, so there is no total yet.' : `${formatScore(r.percent)}%`}</Typography>
          <Stack spacing={2}>
            {r.parts.map((p, i) => (
              <Box key={i}>
                <Stack direction="row" sx={{ justifyContent: 'space-between' }}>
                  <Typography>{p.label}</Typography>
                  <Typography color="text.secondary">{p.score === null ? 'No mark' : `${formatScore(p.score)} / ${formatScore(p.maxScore)}`}</Typography>
                </Stack>
                <LinearProgress variant="determinate" value={p.score === null ? 0 : (100 * p.score) / p.maxScore} aria-label={p.label} sx={{ height: 8, borderRadius: 4 }} />
              </Box>
            ))}
          </Stack>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 3 }}>One test shows only a part of what {isStudent ? 'you know' : 'a child knows'}. Ask the teacher if something is not clear.</Typography>
        </CardContent></Card>
      )}
    </>
  )
}
