import { useQuery } from '@tanstack/react-query'
import { Link as RouterLink } from 'react-router'
import { Alert, Box, Button, Chip, Stack, Typography } from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import UploadIcon from '@mui/icons-material/UploadFileOutlined'
import { api } from '../../api/client'
import type { AssessmentSummary, TeacherAssignment } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { rise } from '../../components/motion'
import { InsetCard } from '../../components/GlassPanel'

const maxGroups = 6

/** The first thing staff see: their classes and subjects, with "Enter scores" and "Upload file" for each test. */
export function UploadResultsCard({ termId }: { termId: string | null }) {
  const { me } = useAuth()
  const isTeacher = me?.role === 'Teacher'
  const assessments = useQuery({ queryKey: ['assessments', termId, '', ''], queryFn: () => api<AssessmentSummary[]>(`/api/v1/assessments?termId=${termId}`), enabled: Boolean(termId) })
  const mine = useQuery({ queryKey: ['my-assignments'], queryFn: () => api<TeacherAssignment[]>('/api/v1/me/assignments'), enabled: isTeacher })

  type Group = { classId: string; subjectId: string; label: string; items: AssessmentSummary[] }
  const groups = new Map<string, Group>()
  const group = (classId: string, subjectId: string, label: string) => {
    const key = `${classId}|${subjectId}`
    if (!groups.has(key)) groups.set(key, { classId, subjectId, label, items: [] })
    return groups.get(key)!
  }
  for (const a of mine.data ?? []) group(a.schoolClassId, a.subjectId, `${a.className} · ${a.subjectName}`)
  for (const a of assessments.data ?? []) group(a.schoolClassId, a.subjectId, `${a.className} · ${a.subjectName}`).items.push(a)
  const all = [...groups.values()]
  const loaded = Boolean(assessments.data) && (!isTeacher || Boolean(mine.data))
  const error = assessments.error ?? mine.error

  return (
    <InsetCard sx={{ ...rise(3), mt: 2 }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { xs: 'flex-start', sm: 'center' }, justifyContent: 'space-between', mb: 1 }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="h6" component="h2">Enter or upload results</Typography>
          <Typography variant="body2" color="text.secondary">Type the marks, or upload an Excel or CSV file. Then release them to students and parents.</Typography>
        </Box>
        <Button variant="contained" sx={{ flexShrink: 0 }} startIcon={<UploadIcon />} component={RouterLink} to="/assessments">Upload results</Button>
      </Stack>
      {!termId && <Alert severity="info">{isTeacher ? 'No current term is set. Ask your school admin.' : 'First add a session and make a term current, under Sessions & terms.'}</Alert>}
      {error && <Alert severity="error">Could not load your tests. Please reload the page.</Alert>}
      {termId && loaded && all.length === 0 && (
        <Alert severity="info" action={isTeacher ? undefined : <Button size="small" component={RouterLink} to="/assessments?new=1">Create assessment</Button>}>
          {isTeacher ? 'You have no class yet. Ask your school admin to assign you to a class and subject.' : 'No test exists yet. Create one, for example "First term CA", then enter or upload its scores.'}
        </Alert>
      )}
      <Stack divider={<Box sx={{ borderTop: '1px solid rgba(255,255,255,0.08)' }} />}>
        {loaded && all.slice(0, maxGroups).map((g) => (
          <Box key={`${g.classId}|${g.subjectId}`} sx={{ py: 1.5 }}>
            <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
              <Typography sx={{ fontWeight: 650 }}>{g.label}</Typography>
              <Button size="small" startIcon={<AddIcon />} component={RouterLink} to={`/assessments?new=1&class=${g.classId}&subject=${g.subjectId}`}>Create assessment</Button>
            </Stack>
            {g.items.length === 0 && <Typography variant="body2" color="text.secondary">No test yet. Create one first, then enter or upload the scores.</Typography>}
            {g.items.map((a) => (
              <Stack key={a.id} direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5, mt: 0.5 }}>
                <Typography variant="body2" sx={{ flex: 1, minWidth: 140 }}>{a.title}</Typography>
                {a.releasedAt ? <Chip size="small" color="success" variant="outlined" label="Released" /> : a.scoreCount === 0 && <Chip size="small" variant="outlined" label="No scores yet" />}
                <Button size="small" component={RouterLink} to={`/assessments/${a.id}`} aria-label={`${a.isReadOnly ? 'View' : 'Enter'} scores: ${g.label}, ${a.title}`}>{a.isReadOnly ? 'View scores' : 'Enter scores'}</Button>
                {!a.isReadOnly && <Button size="small" variant="outlined" component={RouterLink} to={`/assessments/${a.id}?upload=1`} aria-label={`Upload Excel or CSV: ${g.label}, ${a.title}`}>Upload Excel/CSV</Button>}
              </Stack>
            ))}
          </Box>
        ))}
      </Stack>
      {all.length > maxGroups && <Button size="small" component={RouterLink} to="/assessments">See all {all.length} classes and subjects</Button>}
    </InsetCard>
  )
}
