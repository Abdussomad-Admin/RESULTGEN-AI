import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link as RouterLink, useNavigate, useParams } from 'react-router'
import {
  Alert, Box, Button, Checkbox, CircularProgress, FormControlLabel, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableContainer,
  TableHead, TableRow, TextField, Tooltip, Typography,
} from '@mui/material'
import ArrowBackIcon from '@mui/icons-material/ArrowBack'
import { ApiError, api } from '../../api/client'
import type { Scan } from '../../api/types'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'

const messageOf = (e: unknown) => (e instanceof ApiError ? Object.values(e.fieldErrors()).join(' ') || e.message : 'Something went wrong.')

/** The sheet beside what the AI read. Nothing is saved until the teacher approves it. */
export function ScanReviewPage() {
  const { id = '' } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const scan = useQuery({
    queryKey: ['scan', id], queryFn: () => api<Scan>(`/api/v1/scans/${id}`),
    refetchInterval: (q) => (q.state.data?.status === 'Reading' && !q.state.data.problem ? 2500 : false),
  })
  const data = scan.data
  const retry = useMutation({ mutationFn: () => api<Scan>(`/api/v1/scans/${id}/retry`, 'POST'), onSuccess: (s) => queryClient.setQueryData(['scan', id], s) })
  const discard = useMutation({ mutationFn: () => api(`/api/v1/scans/${id}/discard`, 'POST'), onSuccess: () => void navigate(`/assessments/${data?.assessmentId}`) })
  const back = data ? `/assessments/${data.assessmentId}` : '/assessments'

  return (
    <>
      <Button component={RouterLink} to={back} startIcon={<ArrowBackIcon />} sx={{ mb: 1 }}>Back to the scores</Button>
      <PageHeader title="Check the scanned sheet" subtitle={data ? `${data.assessmentName} · ${data.fileName}` : undefined}
        action={data && (data.status === 'NeedsReview' || data.problem) ? <Button color="warning" disabled={discard.isPending} onClick={() => discard.mutate()}>Discard this sheet</Button> : undefined} />
      <QueryState isLoading={scan.isLoading} error={scan.error} />
      {(retry.error ?? discard.error) && <Alert severity="error" sx={{ mb: 2 }}>{messageOf(retry.error ?? discard.error)}</Alert>}
      {data?.status === 'Reading' && (data.problem
        ? <Alert severity="error" action={<Button size="small" disabled={retry.isPending} onClick={() => retry.mutate()}>Try again</Button>}>{data.problem}</Alert>
        : <Alert severity="info" icon={<CircularProgress size={20} />}>The AI is reading the sheet. This can take up to two minutes. You can leave this page: the bell tells you when it is ready.</Alert>)}
      {(data?.status === 'Imported' || data?.status === 'Discarded') && (
        <Alert severity="info">{data.status === 'Imported' ? 'These marks have been imported.' : 'This sheet was discarded.'} The picture and the reading have been deleted.</Alert>
      )}
      {data?.status === 'NeedsReview' && (
        <Stack direction={{ xs: 'column', lg: 'row' }} spacing={2} sx={{ alignItems: 'flex-start' }}>
          <Paper sx={{ p: 1, width: { xs: '100%', lg: '40%' }, flexShrink: 0, position: { lg: 'sticky' }, top: 16, maxHeight: { xs: '45vh', lg: '88vh' }, overflow: 'auto' }}>
            {data.contentType === 'application/pdf'
              ? <Button href={`/api/v1/scans/${id}/file`} target="_blank" rel="noopener">Open the PDF in a new tab</Button>
              : <a href={`/api/v1/scans/${id}/file`} target="_blank" rel="noopener"><Box component="img" src={`/api/v1/scans/${id}/file`} alt="The uploaded score sheet" sx={{ width: '100%', display: 'block' }} /></a>}
          </Paper>
          <Review key={id} scan={data} onSaved={async () => {
            await Promise.all([['scores', data.assessmentId], ['assessments'], ['dashboard'], ['scan', id]].map((queryKey) => queryClient.invalidateQueries({ queryKey })))
            void navigate(back)
          }} />
        </Stack>
      )}
    </>
  )
}

type Row = { include: boolean; studentId: string; marks: string[] }

function Review({ scan, onSaved }: { scan: Scan; onSaved: () => Promise<void> }) {
  const [rows, setRows] = useState<Row[]>(() => scan.rows.map((r) => ({
    include: r.studentId !== null, studentId: r.studentId ?? '', marks: r.cells.map((c) => (c.score === null ? '' : String(c.score))),
  })))
  const [compared, setCompared] = useState(false)
  const change = (i: number, next: Partial<Row>) => setRows(rows.map((r, n) => (n === i ? { ...r, ...next } : r)))
  const problem = (text: string, max: number) => {
    if (text.trim() === '') return null
    return /^\d+(\.\d{1,2})?$/.test(text.trim()) && Number(text) <= max ? null : `Type a number from 0 to ${max}.`
  }
  const included = rows.filter((r) => r.include)
  const twice = new Set(included.map((r) => r.studentId)).size !== included.length
  const invalid = included.some((r) => !r.studentId || r.marks.some((m, c) => problem(m, scan.columns[c].maxScore)))
  const count = included.reduce((n, r) => n + r.marks.filter((m) => m.trim() !== '').length, 0)
  const flagged = scan.rows.filter((r) => r.issue || r.cells.some((c) => c.issue)).length
  const save = useMutation({
    mutationFn: () => api(`/api/v1/scans/${scan.id}/approve`, 'POST', {
      scores: included.flatMap((r) => r.marks.map((m, c) => ({ studentId: r.studentId, sectionId: scan.columns[c].sectionId, score: m.trim() === '' ? null : Number(m) })).filter((s) => s.score !== null)),
    }),
    onSuccess: onSaved,
  })

  return (
    <Box sx={{ flex: 1, minWidth: 0, width: '100%' }}>
      <Alert severity={flagged > 0 ? 'warning' : 'info'} sx={{ mb: 2 }}>
        {flagged > 0 ? `${flagged} of ${scan.rows.length} rows need a closer look (orange). ` : ''}The AI can also be wrong where nothing is marked, so compare every row with the sheet. Nothing has been saved yet.
      </Alert>
      <TableContainer component={Paper}>
        <Table size="small" aria-label="Marks read from the sheet">
          <TableHead>
            <TableRow>
              <TableCell>Import</TableCell><TableCell>Read from the sheet</TableCell><TableCell>Student</TableCell>
              {scan.columns.map((c) => <TableCell key={c.sectionId}>{c.header}</TableCell>)}
            </TableRow>
          </TableHead>
          <TableBody>
            {scan.rows.map((r, i) => (
              <TableRow key={r.rowNumber} sx={{ opacity: rows[i].include ? 1 : 0.55 }}>
                <TableCell><Checkbox checked={rows[i].include} onChange={(e) => change(i, { include: e.target.checked })} slotProps={{ input: { 'aria-label': `Import row ${r.rowNumber}` } }} /></TableCell>
                <TableCell>{r.readName || 'No name'}<Typography variant="caption" component="div" color="text.secondary">{r.readAdmissionNumber || 'No admission number'}</Typography></TableCell>
                <TableCell sx={{ minWidth: 210 }}>
                  <TextField select fullWidth size="small" value={rows[i].studentId} onChange={(e) => change(i, { studentId: e.target.value, include: true })}
                    slotProps={{ htmlInput: { 'aria-label': `Student for row ${r.rowNumber}` } }}>
                    {scan.students.map((s) => <MenuItem key={s.studentId} value={s.studentId}>{s.name} ({s.admissionNumber})</MenuItem>)}
                  </TextField>
                  {r.issue && <Typography variant="caption" color="warning.main" component="div">{r.issue}</Typography>}
                </TableCell>
                {r.cells.map((c, n) => {
                  const wrong = problem(rows[i].marks[n], scan.columns[n].maxScore)
                  const untouched = rows[i].marks[n] === (c.score === null ? '' : String(c.score))
                  return (
                    <TableCell key={scan.columns[n].sectionId}>
                      <Tooltip title={wrong ?? (untouched ? c.issue : null) ?? ''}>
                        <TextField size="small" value={rows[i].marks[n]} error={Boolean(wrong)} color={c.issue && untouched ? 'warning' : undefined} focused={c.issue && untouched && !wrong ? true : undefined}
                          onChange={(e) => change(i, { marks: rows[i].marks.map((m, k) => (k === n ? e.target.value : m)) })}
                          slotProps={{ htmlInput: { inputMode: 'decimal', 'aria-label': `${scan.columns[n].header}, row ${r.rowNumber}${c.issue && untouched ? `. ${c.issue}` : ''}`, style: { width: 48 } } }} />
                      </Tooltip>
                    </TableCell>
                  )
                })}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </TableContainer>
      <Stack spacing={1} sx={{ mt: 2, alignItems: 'flex-start' }}>
        {twice && <Alert severity="error">One student is chosen on two rows.</Alert>}
        {save.error && <Alert severity="error">{messageOf(save.error)}</Alert>}
        <FormControlLabel control={<Checkbox checked={compared} onChange={(e) => setCompared(e.target.checked)} />} label="I compared every row with the sheet." />
        <Button variant="contained" disabled={!compared || invalid || twice || count === 0 || save.isPending} onClick={() => save.mutate()}>Approve and import {count} marks</Button>
        <Typography variant="body2" color="text.secondary">Empty cells are left out and do not clear saved marks. The picture is deleted after the import.</Typography>
      </Stack>
    </Box>
  )
}
