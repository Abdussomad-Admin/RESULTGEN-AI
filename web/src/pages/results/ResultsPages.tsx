import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from '@mui/material'
import PdfIcon from '@mui/icons-material/PictureAsPdfOutlined'
import PublishIcon from '@mui/icons-material/PublishOutlined'
import { api } from '../../api/client'
import type { Broadsheet, ChildResults, ResultSheetSummary } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'
import { formatDate } from '../../components/format'
import { ProgressCard } from '../../components/ProgressCard'
import { PageHeader } from '../../components/PageHeader'
import { QueryState } from '../../components/QueryState'
import { ReleasedResultsCard } from './ReleasedResults'
import { SelectField, formatScore, ordinal, useTerms } from '../../components/Pickers'

function reportCardUrl(termId: string, studentId: string) {
  return `/api/v1/report-cards/${termId}/${studentId}.pdf`
}

export function ResultsPage() {
  const { can } = useAuth()
  const queryClient = useQueryClient()
  const { terms, termId, setTermId } = useTerms()
  const sheets = useQuery({
    queryKey: ['result-sheets', termId],
    queryFn: () => api<ResultSheetSummary[]>(`/api/v1/results?termId=${termId}`),
    enabled: Boolean(termId),
  })
  const [classId, setClassId] = useState('')
  useEffect(() => {
    if (sheets.data?.length && !sheets.data.some((s) => s.schoolClassId === classId)) setClassId(sheets.data[0].schoolClassId)
  }, [sheets.data, classId])

  const broadsheet = useQuery({
    queryKey: ['broadsheet', termId, classId],
    queryFn: () => api<Broadsheet>(`/api/v1/results/${termId}/${classId}`),
    enabled: Boolean(termId && classId),
  })
  const [view, setView] = useState<'totals' | 'detail'>('totals')
  const [confirm, setConfirm] = useState<'publish' | 'unpublish' | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function changeStatus(action: 'publish' | 'unpublish') {
    setBusy(true)
    setError(null)
    try {
      await api(`/api/v1/results/${termId}/${classId}/${action}`, 'POST')
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['broadsheet', termId, classId] }),
        queryClient.invalidateQueries({ queryKey: ['result-sheets', termId] }),
        queryClient.invalidateQueries({ queryKey: ['scores'] }),
      ])
      setConfirm(null)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Something went wrong.')
      setConfirm(null)
    } finally {
      setBusy(false)
    }
  }

  const b = broadsheet.data
  const incomplete = b?.students.filter((s) => s.subjectsIncomplete > 0).length ?? 0

  return (
    <>
      <PageHeader
        title="Results"
        subtitle="Draft results are calculated live from the scores. Publishing freezes them for parents and report cards."
        action={
          b && can('results.publish') ? (
            b.status === 'Draft' ? (
              <Button variant="contained" startIcon={<PublishIcon />} onClick={() => setConfirm('publish')} disabled={b.students.length === 0}>
                Publish {b.className}
              </Button>
            ) : (
              <Button variant="outlined" color="warning" onClick={() => setConfirm('unpublish')}>Unpublish</Button>
            )
          ) : undefined
        }
      />
      <Stack direction="row" spacing={2} sx={{ mb: 2, alignItems: 'center', flexWrap: 'wrap', rowGap: 1.5 }}>
        <SelectField label="Term" value={termId} onChange={setTermId} options={terms.map((t) => ({ id: t.id, label: t.label }))} minWidth={240} />
        <Stack direction="row" spacing={1} role="tablist" aria-label="Classes">
          {(sheets.data ?? []).map((s) => (
            <Chip
              key={s.schoolClassId}
              role="tab"
              aria-selected={s.schoolClassId === classId}
              label={`${s.className} · ${s.status}`}
              color={s.status === 'Published' ? 'success' : 'default'}
              variant={s.schoolClassId === classId ? 'filled' : 'outlined'}
              onClick={() => setClassId(s.schoolClassId)}
            />
          ))}
        </Stack>
        <Box sx={{ flex: 1 }} />
        <ToggleButtonGroup size="small" exclusive value={view} onChange={(_, v) => v && setView(v)} aria-label="Columns">
          <ToggleButton value="totals">Totals</ToggleButton>
          <ToggleButton value="detail">CA and Exam</ToggleButton>
        </ToggleButtonGroup>
      </Stack>
      {error && <Alert severity="error" onClose={() => setError(null)} sx={{ mb: 2 }}>{error}</Alert>}
      <QueryState isLoading={sheets.isLoading || broadsheet.isLoading} error={sheets.error ?? broadsheet.error} />
      {sheets.data?.length === 0 && <Alert severity="info">You have no classes for this term.</Alert>}
      {b && (
        <>
          <Stack direction="row" spacing={1} sx={{ mb: 1.5, flexWrap: 'wrap', rowGap: 1 }}>
            <Chip label={b.status === 'Published' ? `Published ${b.publishedAt ? formatDate(b.publishedAt) : ''}` : 'Draft (live)'}
              color={b.status === 'Published' ? 'success' : 'warning'} />
            <Chip variant="outlined" label={`${b.classSize} students · ${b.rankedCount} ranked`} />
            <Chip variant="outlined" label={`${b.subjects.length} subjects`} />
            {incomplete > 0 && <Chip variant="outlined" color="warning" label={`${incomplete} with an incomplete subject`} />}
          </Stack>
          <TableContainer component={Paper} sx={{ maxHeight: 640 }}>
            <Table size="small" stickyHeader aria-label={`${b.className} broadsheet`}>
              <TableHead>
                <TableRow>
                  <TableCell>Pos.</TableCell>
                  <TableCell>Student</TableCell>
                  {b.subjects.map((s) => (
                    <TableCell key={s.id} align="center" colSpan={view === 'detail' ? b.components.length + 1 : 1}>
                      <Tooltip title={s.name}><span>{s.code}</span></Tooltip>
                    </TableCell>
                  ))}
                  <TableCell align="right">Total</TableCell>
                  <TableCell align="right">Average</TableCell>
                  <TableCell align="center">Report</TableCell>
                </TableRow>
                {view === 'detail' && (
                  <TableRow>
                    <TableCell sx={{ top: 37 }} />
                    <TableCell sx={{ top: 37 }} />
                    {b.subjects.flatMap((s) => [
                      ...b.components.map((c) => <TableCell key={`${s.id}-${c.code}`} align="right" sx={{ top: 37 }}>{c.code}</TableCell>),
                      <TableCell key={`${s.id}-t`} align="right" sx={{ top: 37 }}>Tot.</TableCell>,
                    ])}
                    <TableCell sx={{ top: 37 }} colSpan={3} />
                  </TableRow>
                )}
              </TableHead>
              <TableBody>
                {b.students.map((row) => (
                  <TableRow key={row.studentId} hover>
                    <TableCell sx={{ fontWeight: 700 }}>{row.position ? ordinal(row.position) : '—'}</TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                      <div>{row.name}</div>
                      <Typography variant="caption" color="text.secondary">{row.admissionNumber}</Typography>
                    </TableCell>
                    {row.subjects.flatMap((s) => {
                      const cells = view === 'detail'
                        ? s.componentScores.map((score, i) => (
                            <TableCell key={`${s.subjectId}-${i}`} align="right" sx={{ color: score === null ? 'warning.main' : undefined }}>
                              {formatScore(score)}
                            </TableCell>
                          ))
                        : []
                      return [
                        ...cells,
                        <TableCell key={s.subjectId} align="center" sx={{ whiteSpace: 'nowrap' }}>
                          {s.isIncomplete ? (
                            <Tooltip title="A score is missing, so this subject is not graded or averaged."><Chip size="small" color="warning" label="Inc." /></Tooltip>
                          ) : (
                            <>
                              {formatScore(s.total)} <Typography component="span" variant="body2" sx={{ fontWeight: 700, color: s.grade === 'F' ? 'error.light' : 'secondary.main' }}>{s.grade}</Typography>
                            </>
                          )}
                        </TableCell>,
                      ]
                    })}
                    <TableCell align="right">{formatScore(row.grandTotal)}</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700 }}>{formatScore(row.average)}</TableCell>
                    <TableCell align="center">
                      <Tooltip title={b.status === 'Draft' ? 'Download draft report card (watermarked)' : 'Download report card'}>
                        <Button size="small" href={reportCardUrl(b.termId, row.studentId)} aria-label={`Report card for ${row.name}`}>
                          <PdfIcon fontSize="small" />
                        </Button>
                      </Tooltip>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
            Grading key: {b.gradingKey.map((g) => `${g.grade} from ${formatScore(g.minScore)} (${g.remark})`).join(' · ')}.
            Positions use competition ranking (1, 2, 2, 4) by average; incomplete subjects are left out of the average.
          </Typography>
        </>
      )}
      <Dialog open={confirm !== null} onClose={busy ? undefined : () => setConfirm(null)}>
        <DialogTitle>{confirm === 'publish' ? `Publish ${b?.className} results?` : `Unpublish ${b?.className} results?`}</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {confirm === 'publish'
              ? `Parents will see these results and can download report cards. The results are frozen: later score or grading changes will not alter them until you unpublish.${incomplete ? ` ${incomplete} student(s) have an incomplete subject, which will show as Incomplete.` : ''}`
              : 'Parents will no longer see these results, and scores can be changed again. This is recorded in the audit log. Publish again when the changes are done.'}
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirm(null)} disabled={busy}>Cancel</Button>
          <Button variant="contained" color={confirm === 'publish' ? 'primary' : 'warning'} disabled={busy}
            onClick={() => confirm && void changeStatus(confirm)}>
            {confirm === 'publish' ? 'Publish' : 'Unpublish'}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  )
}

/** Parents: each child's published term results and report cards. */
export function MyChildrenResultsPage() {
  const [search] = useSearchParams()
  const children = useQuery({ queryKey: ['my-children-results'], queryFn: () => api<ChildResults[]>('/api/v1/results/my-children') })

  return (
    <>
      <PageHeader title="My children's results" subtitle="Results appear here once the school publishes them." />
      <QueryState isLoading={children.isLoading} error={children.error} />
      <ReleasedResultsCard showStudent />
      <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: { xs: '1fr', md: '1fr 1fr' } }}>
        {children.data?.map((child) => (
          <Card key={child.studentId}>
            <CardContent>
              <Typography variant="h6" component="h2">{child.name}</Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>{child.admissionNumber}</Typography>
              {child.results.length === 0 ? (
                <Alert severity="info">No published results yet.</Alert>
              ) : (
                <Stack spacing={1.5}>
                  {child.results.map((r) => (
                    <Paper key={r.termId} variant="outlined" sx={{ p: 1.5, ...(search.get('term') === r.termId && search.get('student') === child.studentId ? { borderColor: 'primary.main', borderWidth: 2 } : {}), display: 'flex', alignItems: 'center', gap: 2, flexWrap: 'wrap' }}>
                      <Box sx={{ flex: 1, minWidth: 160 }}>
                        <Typography sx={{ fontWeight: 600 }}>{r.sessionName} {r.termName}</Typography>
                        <Typography variant="body2" color="text.secondary">
                          {r.className} · average {formatScore(r.average)} · {r.position ? `${ordinal(r.position)} of ${r.rankedCount}` : 'not ranked'}
                        </Typography>
                      </Box>
                      <Button variant="contained" size="small" startIcon={<PdfIcon />} href={reportCardUrl(r.termId, child.studentId)}>
                        Report card
                      </Button>
                    </Paper>
                  ))}
                </Stack>
              )}
            </CardContent>
          </Card>
        ))}
      </Box>
      <Box sx={{ mt: 3 }}>
        {children.data?.filter((c) => c.results.length > 0).map((c) => <ProgressCard key={c.studentId} studentId={c.studentId} title={`${c.name}: progress over time`} />)}
      </Box>
    </>
  )
}
