import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button, Paper, Table, TableBody, TableCell, TableContainer, TableHead, TableRow, TextField } from '@mui/material'
import AddIcon from '@mui/icons-material/Add'
import { api } from '../api/client'
import type { SchoolClass, Subject } from '../api/types'
import { FormDialog } from '../components/FormDialog'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'
import { useFormMutation } from '../components/useFormMutation'

type Editing<T> = { id: string | null; values: T } | null

export function ClassesPage() {
  const classes = useQuery({ queryKey: ['classes'], queryFn: () => api<SchoolClass[]>('/api/v1/classes') })
  const [editing, setEditing] = useState<Editing<{ name: string; level: string }>>(null)
  const save = useFormMutation(
    () =>
      editing?.id
        ? api(`/api/v1/classes/${editing.id}`, 'PUT', editing.values)
        : api('/api/v1/classes', 'POST', editing?.values),
    [['classes']],
    () => setEditing(null),
  )

  return (
    <>
      <PageHeader
        title="Classes"
        subtitle="Class arms, e.g. JSS 2A at level JSS 2."
        action={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => { save.reset(); setEditing({ id: null, values: { name: '', level: '' } }) }}>
            Add class
          </Button>
        }
      />
      <QueryState isLoading={classes.isLoading} error={classes.error} />
      {classes.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Classes">
            <TableHead>
              <TableRow>
                <TableCell>Name</TableCell>
                <TableCell>Level</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {classes.data.map((c) => (
                <TableRow key={c.id}>
                  <TableCell>{c.name}</TableCell>
                  <TableCell>{c.level}</TableCell>
                  <TableCell align="right">
                    <Button size="small" onClick={() => { save.reset(); setEditing({ id: c.id, values: { name: c.name, level: c.level } }) }}>
                      Edit
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <FormDialog
        open={editing !== null}
        title={editing?.id ? 'Edit class' : 'Add class'}
        busy={save.busy}
        error={save.error}
        onClose={() => setEditing(null)}
        onSubmit={() => save.submit(undefined)}
      >
        <TextField
          label="Name"
          placeholder="JSS 2A"
          value={editing?.values.name ?? ''}
          onChange={(e) => editing && setEditing({ ...editing, values: { ...editing.values, name: e.target.value } })}
          error={Boolean(save.fieldErrors.name)}
          helperText={save.fieldErrors.name}
          required
        />
        <TextField
          label="Level"
          placeholder="JSS 2"
          value={editing?.values.level ?? ''}
          onChange={(e) => editing && setEditing({ ...editing, values: { ...editing.values, level: e.target.value } })}
          error={Boolean(save.fieldErrors.level)}
          helperText={save.fieldErrors.level}
          required
        />
      </FormDialog>
    </>
  )
}

export function SubjectsPage() {
  const subjects = useQuery({ queryKey: ['subjects'], queryFn: () => api<Subject[]>('/api/v1/subjects') })
  const [editing, setEditing] = useState<Editing<{ name: string; code: string }>>(null)
  const save = useFormMutation(
    () =>
      editing?.id
        ? api(`/api/v1/subjects/${editing.id}`, 'PUT', editing.values)
        : api('/api/v1/subjects', 'POST', editing?.values),
    [['subjects']],
    () => setEditing(null),
  )

  return (
    <>
      <PageHeader
        title="Subjects"
        subtitle="Each subject has a short unique code, e.g. MTH."
        action={
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => { save.reset(); setEditing({ id: null, values: { name: '', code: '' } }) }}>
            Add subject
          </Button>
        }
      />
      <QueryState isLoading={subjects.isLoading} error={subjects.error} />
      {subjects.data && (
        <TableContainer component={Paper}>
          <Table aria-label="Subjects">
            <TableHead>
              <TableRow>
                <TableCell>Name</TableCell>
                <TableCell>Code</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {subjects.data.map((s) => (
                <TableRow key={s.id}>
                  <TableCell>{s.name}</TableCell>
                  <TableCell>{s.code}</TableCell>
                  <TableCell align="right">
                    <Button size="small" onClick={() => { save.reset(); setEditing({ id: s.id, values: { name: s.name, code: s.code } }) }}>
                      Edit
                    </Button>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      <FormDialog
        open={editing !== null}
        title={editing?.id ? 'Edit subject' : 'Add subject'}
        busy={save.busy}
        error={save.error}
        onClose={() => setEditing(null)}
        onSubmit={() => save.submit(undefined)}
      >
        <TextField
          label="Name"
          placeholder="Mathematics"
          value={editing?.values.name ?? ''}
          onChange={(e) => editing && setEditing({ ...editing, values: { ...editing.values, name: e.target.value } })}
          error={Boolean(save.fieldErrors.name)}
          helperText={save.fieldErrors.name}
          required
        />
        <TextField
          label="Code"
          placeholder="MTH"
          value={editing?.values.code ?? ''}
          onChange={(e) =>
            editing && setEditing({ ...editing, values: { ...editing.values, code: e.target.value.toUpperCase() } })
          }
          error={Boolean(save.fieldErrors.code)}
          helperText={save.fieldErrors.code ?? '2 to 10 capital letters or digits'}
          required
        />
      </FormDialog>
    </>
  )
}
