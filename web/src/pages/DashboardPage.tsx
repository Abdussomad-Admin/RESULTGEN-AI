import { useQuery } from '@tanstack/react-query'
import { Card, CardContent, List, ListItem, ListItemText, Stack, Typography } from '@mui/material'
import { api } from '../api/client'
import type { AcademicSession, Paged, Student, TeacherAssignment } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { PageHeader } from '../components/PageHeader'

function StatCard({ label, value }: { label: string; value: string | number | undefined }) {
  return (
    <Card sx={{ flex: '1 1 200px' }}>
      <CardContent>
        <Typography color="text.secondary">{label}</Typography>
        <Typography variant="h4" component="p">
          {value ?? '–'}
        </Typography>
      </CardContent>
    </Card>
  )
}

export function DashboardPage() {
  const { me, can } = useAuth()
  const sessions = useQuery({ queryKey: ['sessions'], queryFn: () => api<AcademicSession[]>('/api/v1/sessions') })
  const students = useQuery({
    queryKey: ['students', 'count'],
    queryFn: () => api<Paged<Student>>('/api/v1/students?pageSize=1'),
    enabled: can('students.view'),
  })
  const assignments = useQuery({
    queryKey: ['me', 'assignments'],
    queryFn: () => api<TeacherAssignment[]>('/api/v1/me/assignments'),
    enabled: me?.role === 'Teacher',
  })

  const current = sessions.data?.find((s) => s.isCurrent)
  const currentTerm = current?.terms.find((t) => t.isCurrent)
  const studentLabel = me?.role === 'Parent' ? 'My children' : me?.role === 'Teacher' ? 'My students' : 'Students'

  return (
    <>
      <PageHeader title={`Welcome, ${me?.fullName ?? ''}`} subtitle={me?.school?.name} />
      <Stack direction="row" sx={{ gap: 2, flexWrap: 'wrap' }}>
        <StatCard label="Current session" value={current?.name} />
        <StatCard label="Current term" value={currentTerm ? `${currentTerm.name} term` : undefined} />
        {can('students.view') && <StatCard label={studentLabel} value={students.data?.totalCount} />}
      </Stack>

      {me?.role === 'Teacher' && (
        <Card sx={{ mt: 3 }}>
          <CardContent>
            <Typography variant="h6" component="h2">
              My classes this session
            </Typography>
            {assignments.data?.length === 0 && <Typography color="text.secondary">No classes assigned yet.</Typography>}
            <List dense>
              {assignments.data?.map((a) => (
                <ListItem key={a.id} disableGutters>
                  <ListItemText primary={`${a.className} · ${a.subjectName}`} />
                </ListItem>
              ))}
            </List>
          </CardContent>
        </Card>
      )}
    </>
  )
}
