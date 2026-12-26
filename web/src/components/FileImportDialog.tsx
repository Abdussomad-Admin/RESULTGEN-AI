import { useState, type ReactNode } from 'react'
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Paper, Stack,
  Table, TableBody, TableCell, TableContainer, TableHead, TableRow, Typography,
} from '@mui/material'
import DownloadIcon from '@mui/icons-material/DownloadOutlined'
import UploadIcon from '@mui/icons-material/UploadFileOutlined'
import { ApiError, upload } from '../api/client'

type ImportRow = { rowNumber: number; errors: string[] }
type ImportBody<R extends ImportRow> = { preview: { fileErrors: string[]; rows: R[]; errorCount: number; isValid: boolean }; saved: boolean }

type Props<R extends ImportRow, T extends ImportBody<R>> = {
  title: string
  help: string
  /** Has /template, /preview and /commit below it. */
  baseUrl: string
  headers: (result: T) => string[]
  cells: (row: R) => ReactNode[]
  done: (result: T) => string
  onClose: () => void
  onImported: (message: string) => void
}

const messageOf = (e: unknown, fallback: string) => (e instanceof ApiError ? (Object.values(e.fieldErrors())[0] ?? e.message) : fallback)

/** Download a template, choose the filled file, see every row checked, then import all rows or none. */
export function FileImportDialog<R extends ImportRow, T extends ImportBody<R>>({ title, help, baseUrl, headers, cells, done, onClose, onImported }: Props<R, T>) {
  const [file, setFile] = useState<File | null>(null)
  const [result, setResult] = useState<T | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function preview(selected: File) {
    setFile(selected)
    setResult(null)
    setError(null)
    setBusy(true)
    try {
      setResult((await upload<T>(`${baseUrl}/preview`, selected)).body)
    } catch (e) {
      setError(messageOf(e, 'Could not read the file.'))
    } finally {
      setBusy(false)
    }
  }

  async function commit() {
    if (!file) return
    setBusy(true)
    setError(null)
    try {
      const { body } = await upload<T>(`${baseUrl}/commit`, file, [422])
      if (body.saved) return onImported(done(body))
      setResult(body)
      setError('The file has errors, so nothing was saved.')
    } catch (e) {
      setError(messageOf(e, 'Could not import the file.'))
    } finally {
      setBusy(false)
    }
  }

  const p = result?.preview
  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" color="text.secondary">
            {help} You'll see every row checked before anything is saved, and nothing is saved unless the whole file is correct.
          </Typography>
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1, alignItems: 'center' }}>
            <Button variant="outlined" startIcon={<DownloadIcon />} href={`${baseUrl}/template?format=Xlsx`}>Excel template</Button>
            <Button variant="text" href={`${baseUrl}/template?format=Csv`}>CSV template</Button>
            <Button variant="contained" component="label" startIcon={<UploadIcon />} disabled={busy}>
              {file ? 'Choose another file' : 'Choose file'}
              <input
                hidden
                type="file"
                accept=".xlsx,.csv"
                onChange={(e) => {
                  const selected = e.target.files?.[0]
                  e.target.value = '' // so the same file can be chosen again after it is corrected
                  if (selected) void preview(selected)
                }}
              />
            </Button>
            {file && <Chip label={file.name} />}
          </Stack>
          {error && <Alert severity="error">{error}</Alert>}
          {p && p.fileErrors.length > 0 && <Alert severity="error">{p.fileErrors.map((e) => <div key={e}>{e}</div>)}</Alert>}
          {p && result && p.rows.length > 0 && (
            <>
              <Alert severity={p.isValid ? 'success' : 'warning'}>
                {p.isValid
                  ? `${p.rows.length} row${p.rows.length === 1 ? '' : 's'} checked, no errors. Ready to import.`
                  : `${p.errorCount} error${p.errorCount === 1 ? '' : 's'} found. Fix the file and choose it again; nothing has been saved.`}
              </Alert>
              <TableContainer component={Paper} sx={{ maxHeight: 360 }}>
                <Table size="small" stickyHeader aria-label="Import preview">
                  <TableHead>
                    <TableRow>
                      <TableCell>Row</TableCell>
                      {headers(result).map((h, i) => <TableCell key={i}>{h}</TableCell>)}
                      <TableCell>Problems</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {p.rows.map((r) => (
                      <TableRow key={r.rowNumber} sx={r.errors.length ? { bgcolor: 'rgba(255,107,107,0.12)' } : undefined}>
                        <TableCell>{r.rowNumber}</TableCell>
                        {cells(r).map((c, i) => <TableCell key={i}>{c}</TableCell>)}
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
          Import {p?.rows.length ?? 0} row{p?.rows.length === 1 ? '' : 's'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
