import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Paper, Stack, Table, TableBody, TableCell, TableContainer, TableHead, TablePagination, TableRow, TextField, Typography } from '@mui/material'
import { api, query } from '../api/client'
import type { AuditEntry, AuditOptions, Paged } from '../api/types'
import { PageHeader } from '../components/PageHeader'
import { SelectField } from '../components/Pickers'
import { QueryState } from '../components/QueryState'

/** "AIRecommendation" becomes "AI recommendation", "teacher-assignment.created" becomes "Teacher assignment created". */
function words(text: string) {
  const spaced = text.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2').replace(/[-._]/g, ' ')
  const lower = spaced.split(' ').map((w) => (w.length > 1 && w === w.toUpperCase() ? w : w.toLowerCase())).join(' ').replace(/\bai\b/g, 'AI')
  return lower.charAt(0).toUpperCase() + lower.slice(1)
}

/** Counts and statuses only: ids mean nothing to a reader. */
function detailText(entry: AuditEntry) {
  const parts: string[] = []
  if (entry.changedFields) parts.push(`Changed: ${entry.changedFields.split(', ').map((f) => words(f).toLowerCase()).join(', ')}`)
  try {
    for (const [key, value] of Object.entries((entry.details ? JSON.parse(entry.details) : {}) as Record<string, unknown>)) {
      if (value === null || typeof value === 'object' || /id$/i.test(key)) continue
      parts.push(`${words(key)}: ${typeof value === 'boolean' ? (value ? 'yes' : 'no') : String(value)}`)
    }
  } catch { /* details are optional */ }
  return parts.join(' · ')
}

export function ActivityLogPage() {
  const [entityType, setEntityType] = useState('')
  const [userId, setUserId] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(0)
  const [pageSize, setPageSize] = useState(25)
  const options = useQuery({ queryKey: ['audit-options'], queryFn: () => api<AuditOptions>('/api/v1/audit-logs/options') })
  const log = useQuery({
    queryKey: ['audit', entityType, userId, from, to, page, pageSize],
    queryFn: () => api<Paged<AuditEntry>>(`/api/v1/audit-logs${query({ entityType, userId, from, to, page: page + 1, pageSize })}`),
    placeholderData: keepPreviousData,
  })
  const filter = (set: (v: string) => void) => (v: string) => { set(v); setPage(0) }

  return (
    <>
      <PageHeader title="Activity log" subtitle="Who changed what, and when. It names the fields that changed, but never shows scores or personal details." />
      <Stack direction="row" spacing={2} sx={{ mb: 2, flexWrap: 'wrap', rowGap: 2 }}>
        <SelectField label="Record" value={entityType} onChange={filter(setEntityType)} allLabel="All records" options={(options.data?.entityTypes ?? []).map((t) => ({ id: t, label: words(t) }))} />
        <SelectField label="Person" value={userId} onChange={filter(setUserId)} allLabel="Everyone" options={(options.data?.people ?? []).map((p) => ({ id: p.id, label: p.name }))} />
        <TextField label="From" type="date" size="small" value={from} onChange={(e) => filter(setFrom)(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
        <TextField label="To" type="date" size="small" value={to} onChange={(e) => filter(setTo)(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
      </Stack>
      <QueryState isLoading={log.isLoading} error={log.error ?? options.error} />
      {log.data && (
        <TableContainer component={Paper}>
          <Table size="small" aria-label="Activity log">
            <TableHead><TableRow><TableCell>When</TableCell><TableCell>Who</TableCell><TableCell>What</TableCell><TableCell>Details</TableCell></TableRow></TableHead>
            <TableBody>
              {log.data.items.length === 0 && <TableRow><TableCell colSpan={4}>Nothing matches these filters.</TableCell></TableRow>}
              {log.data.items.map((e) => (
                <TableRow key={e.id}>
                  <TableCell sx={{ whiteSpace: 'nowrap' }}>{new Date(e.occurredAt).toLocaleString()}</TableCell>
                  <TableCell>{e.userName ?? 'System'}</TableCell>
                  <TableCell>{words(e.action)}</TableCell>
                  <TableCell><Typography variant="body2" color="text.secondary">{detailText(e)}</Typography></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <TablePagination component="div" count={log.data.totalCount} page={page} rowsPerPage={pageSize} rowsPerPageOptions={[25, 50, 100]}
            onPageChange={(_, p) => setPage(p)} onRowsPerPageChange={(e) => { setPageSize(Number(e.target.value)); setPage(0) }} />
        </TableContainer>
      )}
    </>
  )
}
