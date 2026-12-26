import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router'
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  Button,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TextField,
  Typography,
} from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import UploadIcon from '@mui/icons-material/UploadFileOutlined'
import { api, query } from '../api/client'
import type { InviteCreated, AcademicSession, Gender, Paged, SchoolClass, Student, StudentImportResult, StudentImportRow } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { FileImportDialog } from '../components/FileImportDialog'
import { FormDialog } from '../components/FormDialog'
import { OneTimeLinkDialog } from '../components/OneTimeLinkDialog'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { useFormMutation } from '../components/useFormMutation'

type StudentForm = {
  admissionNumber: string
  firstName: string
  lastName: string
  gender: Gender
  dateOfBirth: string
  schoolClassId: string
}

const emptyForm: StudentForm = { admissionNumber: '', firstName: '', lastName: '', gender: 'Female', dateOfBirth: '', schoolClassId: '' }

function useDebounced<T>(value: T, ms: number): T {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), ms)
    return () => clearTimeout(timer)
  }, [value, ms])
  return debounced
}

export function StudentsPage() {
  const { can, me } = useAuth()
  const canManage = can('students.manage')
  const [search, setSearch] = useState('')
  const [classId, setClassId] = useState('')
  const [page, setPage] = useState(0)
  const [pageSize, setPageSize] = useState(25)
  const debouncedSearch = useDebounced(search, 300)

  const classes = useQuery({ queryKey: ['classes'], queryFn: () => api<SchoolClass[]>('/api/v1/classes') })
  const sessions = useQuery({ queryKey: ['sessions'], queryFn: () => api<AcademicSession[]>('/api/v1/sessions') })
  const currentSession = sessions.data?.find((s) => s.isCurrent)

  const students = useQuery({
    queryKey: ['students', debouncedSearch, classId, page, pageSize],
    queryFn: () =>
      api<Paged<Student>>(
        `/api/v1/students${query({ search: debouncedSearch, schoolClassId: classId, page: page + 1, pageSize })}`,
      ),
    placeholderData: keepPreviousData,
  })

  // "/students?add=1" (from the dashboard) opens the add dialog straight away.
  const [searchParams, setSearchParams] = useSearchParams()
  const [adding, setAdding] = useState<StudentForm | null>(() =>
    searchParams.get('add') === '1' && canManage ? emptyForm : null,
  )
  useEffect(() => {
    if (searchParams.has('add')) setSearchParams({}, { replace: true })
  }, [searchParams, setSearchParams])
  const create = useFormMutation(
    () =>
      api('/api/v1/students', 'POST', {
        ...adding,
        dateOfBirth: adding?.dateOfBirth || null,
        schoolClassId: adding?.schoolClassId || null,
      }),
    [['students'], ['dashboard']],
    () => setAdding(null),
  )

  const [enrolling, setEnrolling] = useState<{ student: Student; schoolClassId: string } | null>(null)
  const enroll = useFormMutation(
    () =>
      api('/api/v1/enrollments', 'POST', {
        studentId: enrolling?.student.id,
        schoolClassId: enrolling?.schoolClassId,
        academicSessionId: currentSession?.id,
      }),
    [['students']],
    () => setEnrolling(null),
  )

  const [login, setLogin] = useState<{ student: Student; email: string; password: string } | null>(null)
  const saveLogin = useFormMutation(
    () => api(`/api/v1/students/${login?.student.id}/login`, 'POST', { email: login?.email, password: login?.password }),
    [['students']],
    () => setLogin(null),
  )
  const [removing, setRemoving] = useState<Student | null>(null)
  const [created, setCreated] = useState<InviteCreated | null>(null)
  const reset = useFormMutation((id: string) => api<InviteCreated>(`/api/v1/students/${id}/login/password-link`, 'POST'), [], setCreated)
  const removeLogin = useFormMutation(() => api(`/api/v1/students/${removing?.id}/login`, 'DELETE'), [['students']], () => setRemoving(null))

  const queryClient = useQueryClient()
  const [importing, setImporting] = useState(false)
  const [imported, setImported] = useState<string | null>(null)

  const title = me?.role === 'Parent' ? 'My children' : me?.role === 'Teacher' ? 'My students' : 'Students'

  return (
    <>
      <PageHeader
        title={title}
        subtitle={me?.role === 'Teacher' ? 'Students in the classes you teach this session.' : undefined}
        action={
          canManage && (
            <Stack direction="row" spacing={1}>
              <Button variant="outlined" startIcon={<UploadIcon />} onClick={() => setImporting(true)}>Import list</Button>
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => { create.reset(); setAdding(emptyForm) }}>
                Add student
              </Button>
            </Stack>
          )
        }
      />

      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ mb: 2 }}>
        <TextField
          label="Search by name or admission number"
          value={search}
          onChange={(e) => { setSearch(e.target.value); setPage(0) }}
          sx={{ flexGrow: 1 }}
        />
        <TextField
          select
          label="Class"
          value={classId}
          onChange={(e) => { setClassId(e.target.value); setPage(0) }}
          sx={{ minWidth: 180 }}
        >
          <MenuItem value="">All classes</MenuItem>
          {classes.data?.map((c) => (
            <MenuItem key={c.id} value={c.id}>
              {c.name}
            </MenuItem>
          ))}
        </TextField>
      </Stack>

      {imported && <Alert severity="success" sx={{ mb: 2 }} onClose={() => setImported(null)}>{imported}</Alert>}
      <QueryState isLoading={students.isLoading} error={students.error} />
      {students.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Students">
            <TableHead>
              <TableRow>
                <TableCell>Admission no.</TableCell>
                <TableCell>Name</TableCell>
                <TableCell>Gender</TableCell>
                <TableCell>Class ({currentSession?.name ?? 'current session'})</TableCell>
                <TableCell>AI code</TableCell>
                {canManage && <TableCell align="right">Actions</TableCell>}
              </TableRow>
            </TableHead>
            <TableBody>
              {students.data.items.map((s) => (
                <TableRow key={s.id}>
                  <TableCell>{s.admissionNumber}</TableCell>
                  <TableCell>
                    {s.lastName}, {s.firstName}
                  </TableCell>
                  <TableCell>{s.gender}</TableCell>
                  <TableCell>{s.currentClass?.name ?? 'Not enrolled'}</TableCell>
                  <TableCell>{s.pseudonymCode}</TableCell>
                  {canManage && (
                    <TableCell align="right">
                      <Button
                        size="small"
                        disabled={!currentSession}
                        onClick={() => { enroll.reset(); setEnrolling({ student: s, schoolClassId: s.currentClass?.id ?? '' }) }}
                      >
                        {s.currentClass ? 'Change class' : 'Enrol'}
                      </Button>
                      {s.hasLogin ? (
                        <>
                          <Button size="small" disabled={reset.busy} aria-label={`Password link for ${s.firstName} ${s.lastName}`} onClick={() => reset.submit(s.id)}>Password link</Button>
                          <Button size="small" color="warning" onClick={() => { removeLogin.reset(); setRemoving(s) }}>Remove login</Button>
                        </>
                      ) : (
                        <Button size="small" onClick={() => { saveLogin.reset(); setLogin({ student: s, email: '', password: '' }) }}>Create login</Button>
                      )}
                    </TableCell>
                  )}
                </TableRow>
              ))}
              {students.data.items.length === 0 && (
                <TableRow>
                  <TableCell colSpan={6}>No students found.</TableCell>
                </TableRow>
              )}
            </TableBody>
          </Table>
          <TablePagination
            component="div"
            count={students.data.totalCount}
            page={page}
            rowsPerPage={pageSize}
            rowsPerPageOptions={[10, 25, 50, 100]}
            onPageChange={(_, p) => setPage(p)}
            onRowsPerPageChange={(e) => { setPageSize(Number(e.target.value)); setPage(0) }}
          />
        </TableContainer>
      )}

      {reset.error && <Alert severity="error" sx={{ mt: 2 }}>{reset.error}</Alert>}
      {created && <OneTimeLinkDialog created={created} warning="Send it only to this student: whoever opens it can set the password. Older links for them stop working." onClose={() => setCreated(null)} />}
      {importing && (
        <FileImportDialog<StudentImportRow, StudentImportResult>
          title="Import a student list"
          help="Download the template, add one student per row, save it and choose it here. Gender is Female or Male. Date of birth and class can be empty; a class must already exist."
          baseUrl="/api/v1/students/import"
          headers={() => ['Admission no.', 'Name', 'Gender', 'Date of birth', 'Class']}
          cells={(r) => [r.admissionNumber, `${r.lastName}, ${r.firstName}`, r.gender ?? '', r.dateOfBirth ?? '', r.className ?? 'Not enrolled']}
          done={(r) => `Added ${r.studentsAdded} student${r.studentsAdded === 1 ? '' : 's'}.`}
          onClose={() => setImporting(false)}
          onImported={(message) => {
            setImporting(false)
            setImported(message)
            void queryClient.invalidateQueries({ queryKey: ['students'] })
            void queryClient.invalidateQueries({ queryKey: ['dashboard'] })
          }}
        />
      )}

      <FormDialog
        open={adding !== null}
        title="Add student"
        busy={create.busy}
        error={create.error}
        onClose={() => setAdding(null)}
        onSubmit={() => create.submit(undefined)}
      >
        {adding && (
          <>
            <TextField
              label="Admission number"
              value={adding.admissionNumber}
              onChange={(e) => setAdding({ ...adding, admissionNumber: e.target.value })}
              error={Boolean(create.fieldErrors.admissionNumber)}
              helperText={create.fieldErrors.admissionNumber}
              required
            />
            <TextField
              label="First name"
              value={adding.firstName}
              onChange={(e) => setAdding({ ...adding, firstName: e.target.value })}
              error={Boolean(create.fieldErrors.firstName)}
              helperText={create.fieldErrors.firstName}
              required
            />
            <TextField
              label="Last name"
              value={adding.lastName}
              onChange={(e) => setAdding({ ...adding, lastName: e.target.value })}
              error={Boolean(create.fieldErrors.lastName)}
              helperText={create.fieldErrors.lastName}
              required
            />
            <TextField select label="Gender" value={adding.gender} onChange={(e) => setAdding({ ...adding, gender: e.target.value as Gender })}>
              <MenuItem value="Female">Female</MenuItem>
              <MenuItem value="Male">Male</MenuItem>
            </TextField>
            <TextField
              label="Date of birth"
              type="date"
              value={adding.dateOfBirth}
              onChange={(e) => setAdding({ ...adding, dateOfBirth: e.target.value })}
              error={Boolean(create.fieldErrors.dateOfBirth)}
              helperText={create.fieldErrors.dateOfBirth}
              slotProps={{ inputLabel: { shrink: true } }}
            />
            <TextField
              select
              label="Enrol in class (current session)"
              value={adding.schoolClassId}
              onChange={(e) => setAdding({ ...adding, schoolClassId: e.target.value })}
            >
              <MenuItem value="">Not now</MenuItem>
              {classes.data?.map((c) => (
                <MenuItem key={c.id} value={c.id}>
                  {c.name}
                </MenuItem>
              ))}
            </TextField>
          </>
        )}
      </FormDialog>

      <FormDialog
        open={login !== null}
        title={`Login for ${login?.student.firstName ?? ''} ${login?.student.lastName ?? ''}`}
        submitLabel="Create login"
        busy={saveLogin.busy}
        error={saveLogin.error}
        onClose={() => setLogin(null)}
        onSubmit={() => saveLogin.submit(undefined)}
      >
        {login && (
          <>
            <Typography variant="body2">The student will see only their own published results, topics and approved learning paths. Share the first password with them in person.</Typography>
            <TextField
              label="Email" type="email" value={login.email} required
              onChange={(e) => setLogin({ ...login, email: e.target.value })}
              error={Boolean(saveLogin.fieldErrors.email)} helperText={saveLogin.fieldErrors.email}
            />
            <TextField
              label="First password" type="password" autoComplete="new-password" value={login.password} required
              onChange={(e) => setLogin({ ...login, password: e.target.value })}
              error={Boolean(saveLogin.fieldErrors.password)}
              helperText={saveLogin.fieldErrors.password ?? 'At least 10 characters, with upper and lower case, a digit and a symbol.'}
            />
          </>
        )}
      </FormDialog>

      <FormDialog
        open={removing !== null}
        title={`Remove the login of ${removing?.firstName ?? ''} ${removing?.lastName ?? ''}?`}
        submitLabel="Remove login"
        busy={removeLogin.busy}
        error={removeLogin.error}
        onClose={() => setRemoving(null)}
        onSubmit={() => removeLogin.submit(undefined)}
      >
        <Typography variant="body2">They can no longer sign in. The student record, scores and results stay, and you can create a new login later.</Typography>
      </FormDialog>

      <FormDialog
        open={enrolling !== null}
        title={`Class for ${enrolling?.student.firstName ?? ''} ${enrolling?.student.lastName ?? ''} in ${currentSession?.name ?? ''}`}
        busy={enroll.busy}
        error={enroll.error}
        onClose={() => setEnrolling(null)}
        onSubmit={() => enroll.submit(undefined)}
      >
        {enrolling && (
          <TextField
            select
            label="Class"
            value={enrolling.schoolClassId}
            onChange={(e) => setEnrolling({ ...enrolling, schoolClassId: e.target.value })}
            required
          >
            {classes.data?.map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </TextField>
        )}
      </FormDialog>
    </>
  )
}
