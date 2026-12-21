import { useMemo, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useParams } from 'react-router'
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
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
import { DataGrid, type GridColDef, type GridPreProcessEditCellProps } from '@mui/x-data-grid'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import DownloadIcon from '@mui/icons-material/DownloadOutlined'
import UploadIcon from '@mui/icons-material/UploadFileOutlined'
import { ApiError, api, upload } from '../../api/client'
import type { ImportResult, ScoreGrid } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { formatScore } from '../../components/Pickers'

type Row = { id: string; admissionNumber: string; name: string } & Record<string, string | number | null>

/** The same check as the API (GradingRules.ValidateScore). Returns a message, or null when fine. */
function scoreProblem(value: unknown, max: number): string | null {
  if (value === null || value === undefined || value === '') return null
  const n = Number(value)
  if (Number.isNaN(n)) return 'Not a number'
  if (n < 0) return 'Cannot be negative'
  if (n > max) return `Above the maximum of ${formatScore(max)}`
  if (Math.round(n * 100) !== n * 100) return 'At most 2 decimal places'
  return null
}

export function ScoreEntryPage() {
  const { id = '' } = useParams()
  const { can } = useAuth()
  const queryClient = useQueryClient()
  const grid = useQuery({ queryKey: ['scores', id], queryFn: () => api<ScoreGrid>(`/api/v1/assessments/${id}/scores`) })
  const [changes, setChanges] = useState<Record<string, number | null>>({})
  const [edited, setEdited] = useState<Record<string, Row>>({})
  const [saving, setSaving] = useState(false)
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null)
  const [importOpen, setImportOpen] = useState(false)

  const data = grid.data
  const sections = useMemo(() => data?.assessment.sections ?? [], [data])
  const summary = data?.assessment.assessment
  const readOnly = !data || summary?.status === 'Locked' || data.resultsPublished

  const rows: Row[] = useMemo(
    () =>
      (data?.students ?? []).map((s) => {
        const row: Row = { id: s.studentId, admissionNumber: s.admissionNumber, name: s.name }
        sections.forEach((section, i) => (row[section.id] = s.scores[i]))
        return edited[s.studentId] ?? row
      }),
    [data, sections, edited],
  )

  const columns: GridColDef<Row>[] = useMemo(
    () => [
      { field: 'admissionNumber', headerName: 'Admission no.', width: 140 },
      { field: 'name', headerName: 'Student', flex: 1, minWidth: 180 },
      ...sections.map<GridColDef<Row>>((section) => ({
        field: section.id,
        headerName: `${section.label} /${formatScore(section.maxScore)}`,
        type: 'number',
        width: 150,
        editable: !readOnly,
        preProcessEditCellProps: (params: GridPreProcessEditCellProps) => ({
          ...params.props,
          error: scoreProblem(params.props.value, section.maxScore) !== null,
        }),
        valueFormatter: (value: number | null) => (value === null || value === undefined ? '' : formatScore(value)),
      })),
      {
        field: '__total',
        headerName: `Total /${formatScore(summary?.maxScore ?? 0)}`,
        width: 120,
        type: 'number',
        sortable: true,
        valueGetter: (_value, row) => {
          const values = sections.map((s) => row[s.id])
          return values.length > 0 && values.every((v) => v !== null && v !== undefined && v !== '')
            ? values.reduce<number>((t, v) => t + Number(v), 0)
            : null
        },
        valueFormatter: (value: number | null) => (value === null ? 'Incomplete' : formatScore(value)),
      },
    ],
    [sections, summary?.maxScore, readOnly],
  )

  function processRowUpdate(newRow: Row, oldRow: Row) {
    const next = { ...changes }
    for (const section of sections) {
      const before = oldRow[section.id] ?? null
      let after = newRow[section.id]
      after = after === '' || after === undefined ? null : after
      const problem = scoreProblem(after, section.maxScore)
      if (problem) throw new Error(`${newRow.name}, ${section.label}: ${problem}`)
      if (after !== before) next[`${newRow.id}|${section.id}`] = after === null ? null : Number(after)
    }
    setChanges(next)
    setEdited({ ...edited, [newRow.id]: newRow })
    return newRow
  }

  async function save() {
    setSaving(true)
    setMessage(null)
    try {
      const scores = Object.entries(changes).map(([key, score]) => {
        const [studentId, sectionId] = key.split('|')
        return { studentId, sectionId, score }
      })
      await api(`/api/v1/assessments/${id}/scores`, 'PUT', { scores })
      setChanges({})
      setEdited({})
      await queryClient.invalidateQueries({ queryKey: ['scores', id] })
      await queryClient.invalidateQueries({ queryKey: ['assessments'] })
      setMessage({ severity: 'success', text: `Saved ${scores.length} change${scores.length === 1 ? '' : 's'}.` })
    } catch (e) {
      setMessage({ severity: 'error', text: e instanceof ApiError ? (Object.values(e.fieldErrors())[0] ?? e.message) : 'Could not save.' })
    } finally {
      setSaving(false)
    }
  }

  const pending = Object.keys(changes).length

  return (
    <>
      <Button component={RouterLink} to="/assessments" startIcon={<ArrowBackIcon />} sx={{ mb: 1 }}>
        All assessments
      </Button>
      <PageHeader
        title={summary ? `${summary.className} · ${summary.subjectName}` : 'Scores'}
        subtitle={summary ? `${summary.title} · ${summary.termName} · marked out of ${formatScore(summary.maxScore)}` : undefined}
        action={
          <Stack direction="row" spacing={1}>
            {can('scores.import') && !readOnly && (
              <Button variant="outlined" startIcon={<UploadIcon />} onClick={() => setImportOpen(true)}>
                Import CSV
              </Button>
            )}
            <Button variant="contained" disabled={pending === 0 || saving} onClick={() => void save()}>
              {pending === 0 ? 'No changes' : `Save ${pending} change${pending === 1 ? '' : 's'}`}
            </Button>
          </Stack>
        }
      />
      <QueryState isLoading={grid.isLoading} error={grid.error} />
      {data?.resultsPublished && (
        <Alert severity="info" sx={{ mb: 2 }}>Results for this class and term are published, so scores are read-only. An admin can unpublish them on the Results page.</Alert>
      )}
      {summary?.status === 'Locked' && !data?.resultsPublished && (
        <Alert severity="info" sx={{ mb: 2 }}>This assessment is locked. An admin can unlock it on the Assessments page.</Alert>
      )}
      {message && <Alert severity={message.severity} onClose={() => setMessage(null)} sx={{ mb: 2 }}>{message.text}</Alert>}
      {data && (
        <>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
            Double-click or press Enter on a cell to type a score, then Enter to confirm. Leave a cell empty for absent; 0 is a real score.
          </Typography>
          <Paper sx={{ height: 620 }}>
            <DataGrid
              rows={rows}
              columns={columns}
              processRowUpdate={processRowUpdate}
              onProcessRowUpdateError={(e: Error) => setMessage({ severity: 'error', text: e.message })}
              disableRowSelectionOnClick
              density="compact"
              hideFooter={rows.length <= 100}
              aria-label="Scores"
              sx={{ border: 0, '& .MuiDataGrid-cell--editing .Mui-error': { color: 'error.main' } }}
            />
          </Paper>
        </>
      )}
      {importOpen && (
        <ImportDialog assessmentId={id} onClose={() => setImportOpen(false)} onImported={async (text) => {
          setImportOpen(false)
          setChanges({})
          setEdited({})
          await queryClient.invalidateQueries({ queryKey: ['scores', id] })
          await queryClient.invalidateQueries({ queryKey: ['assessments'] })
          setMessage({ severity: 'success', text })
        }} />
      )}
    </>
  )
}

function ImportDialog({ assessmentId, onClose, onImported }: { assessmentId: string; onClose: () => void; onImported: (message: string) => void }) {
  const [file, setFile] = useState<File | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function preview(selected: File) {
    setFile(selected)
    setResult(null)
    setError(null)
    setBusy(true)
    try {
      setResult((await upload<ImportResult>(`/api/v1/assessments/${assessmentId}/import/preview`, selected)).body)
    } catch (e) {
      setError(e instanceof ApiError ? (Object.values(e.fieldErrors())[0] ?? e.message) : 'Could not read the file.')
    } finally {
      setBusy(false)
    }
  }

  async function commit() {
    if (!file) return
    setBusy(true)
    setError(null)
    try {
      const { status, body } = await upload<ImportResult>(`/api/v1/assessments/${assessmentId}/import/commit`, file, [422])
      if (status === 422 || !body.saved) {
        setResult(body)
        setError('The file has errors, so nothing was saved.')
      } else {
        onImported(`Imported ${body.preview.rows.length} rows: ${body.scoresSaved} scores saved, ${body.scoresCleared} cleared.`)
      }
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not import the file.')
    } finally {
      setBusy(false)
    }
  }

  const p = result?.preview
  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>Import scores from a CSV file</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" color="text.secondary">
            1. Download the template (it lists the class and any saved scores). 2. Fill it in, for example in Excel, and save as CSV.
            3. Upload it: you'll see every row checked before anything is saved. Nothing is saved unless the whole file is correct.
          </Typography>
          <Stack direction="row" spacing={1}>
            <Button variant="outlined" startIcon={<DownloadIcon />} href={`/api/v1/assessments/${assessmentId}/import/template`}>
              Download template
            </Button>
            <Button variant="contained" component="label" startIcon={<UploadIcon />} disabled={busy}>
              {file ? 'Choose another file' : 'Choose CSV file'}
              <input hidden type="file" accept=".csv,text/csv" onChange={(e) => e.target.files?.[0] && void preview(e.target.files[0])} />
            </Button>
            {file && <Chip label={file.name} />}
          </Stack>
          {error && <Alert severity="error">{error}</Alert>}
          {p && p.fileErrors.length > 0 && (
            <Alert severity="error">{p.fileErrors.map((e) => <div key={e}>{e}</div>)}</Alert>
          )}
          {p && p.rows.length > 0 && (
            <>
              <Alert severity={p.isValid ? 'success' : 'warning'}>
                {p.isValid
                  ? `${p.rows.length} rows checked, no errors. Ready to import.`
                  : `${p.errorCount} error${p.errorCount === 1 ? '' : 's'} found. Fix the file and upload it again; nothing has been saved.`}
              </Alert>
              <TableContainer component={Paper} sx={{ maxHeight: 360 }}>
                <Table size="small" stickyHeader aria-label="Import preview">
                  <TableHead>
                    <TableRow>
                      <TableCell>Row</TableCell>
                      <TableCell>Student</TableCell>
                      {result.sectionHeaders.map((h) => <TableCell key={h} align="right">{h}</TableCell>)}
                      <TableCell>Problems</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {p.rows.map((r) => (
                      <TableRow key={r.rowNumber} sx={r.errors.length ? { bgcolor: 'rgba(255,107,107,0.12)' } : undefined}>
                        <TableCell>{r.rowNumber}</TableCell>
                        <TableCell>
                          <div>{r.studentName ?? '—'}</div>
                          <Typography variant="caption" color="text.secondary">{r.admissionNumber}</Typography>
                        </TableCell>
                        {r.scores.map((s, i) => <TableCell key={i} align="right">{s === null ? '' : formatScore(s)}</TableCell>)}
                        <TableCell sx={{ color: 'error.light' }}>{r.errors.join(' ')}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Box sx={{ flex: 1 }} />
        <Button onClick={onClose} disabled={busy}>Cancel</Button>
        <Button variant="contained" disabled={!p?.isValid || busy} onClick={() => void commit()}>
          Import {p?.rows.length ?? 0} rows
        </Button>
      </DialogActions>
    </Dialog>
  )
}
