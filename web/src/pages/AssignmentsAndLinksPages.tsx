import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Autocomplete,
  Button,
  MenuItem,
  Paper,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import { api } from '../api/client'
import type { AcademicSession, Paged, ParentLink, SchoolClass, SchoolUser, Student, Subject, TeacherAssignment } from '../api/types'
import { FormDialog } from '../components/FormDialog'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { useFormMutation } from '../components/useFormMutation'

export function TeacherAssignmentsPage() {
  const queryClient = useQueryClient()
  const sessions = useQuery({ queryKey: ['sessions'], queryFn: () => api<AcademicSession[]>('/api/v1/sessions') })
  const currentSession = sessions.data?.find((s) => s.isCurrent)
  const assignments = useQuery({
    queryKey: ['teacher-assignments', currentSession?.id],
    queryFn: () => api<TeacherAssignment[]>(`/api/v1/teacher-assignments?academicSessionId=${currentSession!.id}`),
    enabled: Boolean(currentSession),
  })
  const teachers = useQuery({ queryKey: ['users', 'Teacher'], queryFn: () => api<SchoolUser[]>('/api/v1/users?role=Teacher') })
  const classes = useQuery({ queryKey: ['classes'], queryFn: () => api<SchoolClass[]>('/api/v1/classes') })
  const subjects = useQuery({ queryKey: ['subjects'], queryFn: () => api<Subject[]>('/api/v1/subjects') })

  const [form, setForm] = useState<{ teacherUserId: string; schoolClassId: string; subjectId: string } | null>(null)
  const create = useFormMutation(
    () => api('/api/v1/teacher-assignments', 'POST', { ...form, academicSessionId: currentSession?.id }),
    [['teacher-assignments']],
    () => setForm(null),
  )
  const remove = useMutation({
    mutationFn: (id: string) => api(`/api/v1/teacher-assignments/${id}`, 'DELETE'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['teacher-assignments'] }),
  })

  return (
    <>
      <PageHeader
        title="Teacher assignments"
        subtitle={`Who teaches which subject to which class in ${currentSession?.name ?? 'the current session'}.`}
        action={
          <Button
            variant="contained"
            startIcon={<AddIcon />}
            disabled={!currentSession}
            onClick={() => { create.reset(); setForm({ teacherUserId: '', schoolClassId: '', subjectId: '' }) }}
          >
            Assign teacher
          </Button>
        }
      />
      <QueryState isLoading={assignments.isLoading} error={assignments.error ?? remove.error} />
      {assignments.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Teacher assignments">
            <TableHead>
              <TableRow>
                <TableCell>Class</TableCell>
                <TableCell>Subject</TableCell>
                <TableCell>Teacher</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {assignments.data.map((a) => (
                <TableRow key={a.id}>
                  <TableCell>{a.className}</TableCell>
                  <TableCell>{a.subjectName}</TableCell>
                  <TableCell>{a.teacherName}</TableCell>
                  <TableCell align="right">
                    <Button size="small" color="error" onClick={() => remove.mutate(a.id)} disabled={remove.isPending}>
                      Remove
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
              {assignments.data.length === 0 && (
                <TableRow>
                  <TableCell colSpan={4}>No assignments yet.</TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <FormDialog
        open={form !== null}
        title="Assign teacher"
        busy={create.busy}
        error={create.error}
        onClose={() => setForm(null)}
        onSubmit={() => create.submit(undefined)}
      >
        {form && (
          <>
            <TextField select label="Teacher" value={form.teacherUserId} onChange={(e) => setForm({ ...form, teacherUserId: e.target.value })} required>
              {teachers.data?.map((t) => (
                <MenuItem key={t.id} value={t.id}>
                  {t.fullName}
                </MenuItem>
              ))}
            </TextField>
            <TextField select label="Class" value={form.schoolClassId} onChange={(e) => setForm({ ...form, schoolClassId: e.target.value })} required>
              {classes.data?.map((c) => (
                <MenuItem key={c.id} value={c.id}>
                  {c.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField select label="Subject" value={form.subjectId} onChange={(e) => setForm({ ...form, subjectId: e.target.value })} required>
              {subjects.data?.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {s.name}
                </MenuItem>
              ))}
            </TextField>
          </>
        )}
      </FormDialog>
    </>
  )
}

export function ParentLinksPage() {
  const queryClient = useQueryClient()
  const links = useQuery({ queryKey: ['parent-links'], queryFn: () => api<ParentLink[]>('/api/v1/parent-links') })
  const parents = useQuery({ queryKey: ['users', 'Parent'], queryFn: () => api<SchoolUser[]>('/api/v1/users?role=Parent') })
  const [studentSearch, setStudentSearch] = useState('')
  const studentOptions = useQuery({
    queryKey: ['students', 'lookup', studentSearch],
    queryFn: () => api<Paged<Student>>(`/api/v1/students?pageSize=20&search=${encodeURIComponent(studentSearch)}`),
  })

  const [form, setForm] = useState<{ parentUserId: string; student: Student | null } | null>(null)
  const create = useFormMutation(
    () => api('/api/v1/parent-links', 'POST', { parentUserId: form?.parentUserId, studentId: form?.student?.id }),
    [['parent-links']],
    () => setForm(null),
  )
  const remove = useMutation({
    mutationFn: (id: string) => api(`/api/v1/parent-links/${id}`, 'DELETE'),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['parent-links'] }),
  })

  return (
    <>
      <PageHeader
        title="Parent links"
        subtitle="A parent sees only the children linked here."
        action={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => { create.reset(); setForm({ parentUserId: '', student: null }) }}>
            Link parent
          </Button>
        }
      />
      <QueryState isLoading={links.isLoading} error={links.error ?? remove.error} />
      {links.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Parent links">
            <TableHead>
              <TableRow>
                <TableCell>Parent</TableCell>
                <TableCell>Email</TableCell>
                <TableCell>Student</TableCell>
                <TableCell>Admission no.</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {links.data.map((l) => (
                <TableRow key={l.id}>
                  <TableCell>{l.parentName}</TableCell>
                  <TableCell>{l.parentEmail}</TableCell>
                  <TableCell>{l.studentName}</TableCell>
                  <TableCell>{l.admissionNumber}</TableCell>
                  <TableCell align="right">
                    <Button size="small" color="error" onClick={() => remove.mutate(l.id)} disabled={remove.isPending}>
                      Unlink
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
              {links.data.length === 0 && (
                <TableRow>
                  <TableCell colSpan={5}>No parent links yet.</TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <FormDialog
        open={form !== null}
        title="Link parent to student"
        busy={create.busy}
        error={create.error}
        onClose={() => setForm(null)}
        onSubmit={() => create.submit(undefined)}
      >
        {form && (
          <>
            <TextField select label="Parent" value={form.parentUserId} onChange={(e) => setForm({ ...form, parentUserId: e.target.value })} required>
              {parents.data?.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.fullName} ({p.email})
                </MenuItem>
              ))}
            </TextField>
            <Autocomplete
              options={studentOptions.data?.items ?? []}
              value={form.student}
              onChange={(_, student) => setForm({ ...form, student })}
              onInputChange={(_, text) => setStudentSearch(text)}
              filterOptions={(options) => options}
              getOptionLabel={(s) => `${s.firstName} ${s.lastName} (${s.admissionNumber})`}
              isOptionEqualToValue={(a, b) => a.id === b.id}
              loading={studentOptions.isFetching}
              renderInput={(params) => <TextField {...params} label="Student" required />}
            />
          </>
        )}
      </FormDialog>
    </>
  )
}
