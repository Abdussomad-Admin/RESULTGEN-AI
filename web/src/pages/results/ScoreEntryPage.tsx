import { useMemo, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams, useSearchParams } from 'react-router'
import { Alert, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Paper, Stack, Typography } from '@mui/material'
import { DataGrid, type GridColDef, type GridPreProcessEditCellProps } from '@mui/x-data-grid'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import UploadIcon from '@mui/icons-material/UploadFileOutlined'
import { ApiError, api, upload } from '../../api/client'
import type { CsvRow, ImportResult, Scan, ScoreGrid } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { FileImportDialog } from '../../components/FileImportDialog'
import { colors } from '../../theme/theme'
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
  const [search] = useSearchParams()
  const [importOpen, setImportOpen] = useState(search.has('upload'))
  const navigate = useNavigate()
  const [scanOpen, setScanOpen] = useState(false)
  const [confirm, setConfirm] = useState<'release' | 'takeBack' | null>(null)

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
        description: section.topicName ? `Topic: ${section.topicName}` : data?.byQuestion ? 'No topic yet' : undefined,
        width: data?.byQuestion ? 90 : 150,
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
    [sections, summary?.maxScore, readOnly, data?.byQuestion],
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

  async function scanSheet(file: File) {
    setSaving(true)
    setMessage(null)
    try {
      void navigate(`/scans/${(await upload<Scan>(`/api/v1/assessments/${id}/scans`, file)).body.id}`)
    } catch (e) {
      setMessage({ severity: 'error', text: e instanceof ApiError ? (Object.values(e.fieldErrors())[0] ?? e.message) : 'Could not upload the file.' })
      setSaving(false)
      setScanOpen(false)
    }
  }

  const pending = Object.keys(changes).length
  const released = Boolean(summary?.releasedAt)

  async function setReleased(release: boolean) {
    setSaving(true)
    setMessage(null)
    try {
      await api(`/api/v1/assessments/${id}/release`, release ? 'POST' : 'DELETE')
      await queryClient.invalidateQueries({ queryKey: ['scores', id] })
      await queryClient.invalidateQueries({ queryKey: ['assessments'] })
      setMessage({ severity: 'success', text: release ? 'Released. Students who have a mark, and their linked parents, have been notified. Nobody is told twice.' : 'Taken back. Students and parents can no longer see these marks.' })
    } catch (e) {
      setMessage({ severity: 'error', text: e instanceof Error ? e.message : 'That did not work.' })
    } finally {
      setSaving(false)
      setConfirm(null)
    }
  }

  return (
    <>
      <Button component={RouterLink} to="/assessments" startIcon={<ArrowBackIcon />} sx={{ mb: 1 }}>
        All tests
      </Button>
      <PageHeader
        title={summary ? `${summary.className} · ${summary.subjectName}` : 'Scores'}
        subtitle={summary ? `${summary.title} · ${summary.termName} · marked out of ${formatScore(summary.maxScore)}` : undefined}
        action={
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1, alignItems: 'center' }}>
            {released && <Chip color="success" variant="outlined" label="Released" />}
            {data && <Button component={RouterLink} to={`/assessments/${id}/questions`}>{data.byQuestion ? 'Questions and topics' : 'Mark by question'}</Button>}
            {can('scores.import') && !readOnly && (
              <Button variant="outlined" startIcon={<UploadIcon />} onClick={() => setImportOpen(true)}>
                Upload Excel/CSV
              </Button>
            )}
            {can('scores.import') && data && !readOnly && <Button variant="outlined" onClick={() => setScanOpen(true)}>Scan a printed sheet</Button>}
            {data && released && (
              <Button variant="outlined" color="success" disabled={pending > 0 || saving} onClick={() => void setReleased(true)}>
                Notify newly added students
              </Button>
            )}
            {data && (
              <Button variant="outlined" color={released ? 'inherit' : 'success'} disabled={pending > 0 || saving || (!released && summary?.scoreCount === 0)} onClick={() => setConfirm(released ? 'takeBack' : 'release')}>
                {released ? 'Take back' : 'Release to students and parents'}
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
        <Alert severity="info" sx={{ mb: 2 }}>This assessment is locked. An admin can unlock it under Upload results.</Alert>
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
              sx={{ border: 0, '--DataGrid-rowBorderColor': colors.border, '--DataGrid-t-color-border-base': colors.border, '--DataGrid-t-header-background-base': colors.popover, '& .MuiDataGrid-cell--editing .Mui-error': { color: 'error.main' } }}
            />
          </Paper>
        </>
      )}
      <Dialog open={scanOpen} onClose={() => setScanOpen(false)}>
        <DialogTitle>Scan a printed sheet</DialogTitle>
        <DialogContent>
          <Stack spacing={2}>
            <Typography>Take a sharp, straight photo of the whole table, or choose a one-page PDF. AI reads the marks, and you check them beside the picture before anything is saved. It is for printed sheets, not handwriting.</Typography>
            <Alert severity="warning">The picture, with the names on it, is sent to Google's AI service. Use fictional data only, until your school has approved this.</Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setScanOpen(false)}>Cancel</Button>
          <Button variant="contained" component="label" disabled={saving}>
            {saving ? 'Uploading' : 'Choose photo or PDF'}
            <input hidden type="file" accept="image/png,image/jpeg,application/pdf" onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) void scanSheet(f) }} />
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={confirm !== null} onClose={() => setConfirm(null)}>
        <DialogTitle>{confirm === 'takeBack' ? 'Take these marks back?' : 'Release these marks?'}</DialogTitle>
        <DialogContent>
          <Typography>
            {confirm === 'takeBack'
              ? 'Students and parents will no longer see this test, and its notifications are removed.'
              : 'Each student sees only their own marks, and parents only their own children. They get a notification now. The term result is not published by this.'}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirm(null)}>Cancel</Button>
          <Button variant="contained" disabled={saving} onClick={() => void setReleased(confirm === 'release')}>{confirm === 'takeBack' ? 'Take back' : 'Release'}</Button>
        </DialogActions>
      </Dialog>
      {importOpen && !readOnly && (
        <FileImportDialog<CsvRow, ImportResult>
          title="Upload scores from a file"
          help="Download the template: it lists the class and any saved scores. Fill it in with Excel, save it and choose it here. An empty cell means absent."
          baseUrl={`/api/v1/assessments/${id}/import`}
          headers={(r) => ['Student', ...r.sectionHeaders]}
          cells={(r) => [
            <><div>{r.studentName ?? '—'}</div><Typography variant="caption" color="text.secondary">{r.admissionNumber}</Typography></>,
            ...r.scores.map((score) => (score === null ? '' : formatScore(score))),
          ]}
          done={(r) => `Imported ${r.preview.rows.length} rows: ${r.scoresSaved} scores saved, ${r.scoresCleared} cleared.`}
          onClose={() => setImportOpen(false)} onImported={async (text) => {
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
