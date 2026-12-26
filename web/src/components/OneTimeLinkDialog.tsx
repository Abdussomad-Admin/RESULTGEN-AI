import { useState } from 'react'
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography } from '@mui/material'
import type { InviteCreated } from '../api/types'

/** Shows a one-time link once. The secret sits behind "#", so browsers never send it to a server or write it in a log. */
export function OneTimeLinkDialog({ created, warning, onClose }: { created: InviteCreated; warning: string; onClose: () => void }) {
  const [copied, setCopied] = useState(false)
  const link = `${window.location.origin}/invite#${created.token}`
  return (
    <Dialog open fullWidth maxWidth="sm">
      <DialogTitle>Link for {created.email}</DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <Alert severity="warning">Copy this link now. It is shown only once. {warning}</Alert>
          <TextField label="Link" value={link} multiline slotProps={{ input: { readOnly: true } }} onFocus={(e) => e.target.select()} />
          <Typography variant="body2" color="text.secondary">It works once, until {new Date(created.expiresAt).toLocaleString()}.</Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={() => void navigator.clipboard.writeText(link).then(() => setCopied(true))}>{copied ? 'Copied' : 'Copy link'}</Button>
        <Button variant="contained" onClick={onClose}>Done</Button>
      </DialogActions>
    </Dialog>
  )
}
