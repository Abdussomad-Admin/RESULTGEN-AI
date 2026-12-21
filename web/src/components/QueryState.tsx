import { Alert, CircularProgress, Stack } from '@mui/material'

/** Loading spinner or error message for a query; renders nothing once data is ready. */
export function QueryState({ isLoading, error }: { isLoading: boolean; error: unknown }) {
  if (isLoading) {
    return (
      <Stack sx={{ py: 4, alignItems: "center" }}>
        <CircularProgress aria-label="Loading" />
      </Stack>
    )
  }
  if (error) {
    return <Alert severity="error">{error instanceof Error ? error.message : 'Something went wrong.'}</Alert>
  }
  return null
}
