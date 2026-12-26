import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Button, Paper, TablePagination } from '@mui/material'
import { api } from '../api/client'
import type { AppNotification, Paged } from '../api/types'
import { NotificationList, useNotificationActions } from '../components/NotificationBell'
import { PageHeader } from '../components/PageHeader'
import { QueryState } from '../components/QueryState'

export function NotificationsPage() {
  const [page, setPage] = useState(0)
  const { open, readAll } = useNotificationActions()
  const list = useQuery({
    queryKey: ['notifications', 'page', page], queryFn: () => api<Paged<AppNotification>>(`/api/v1/notifications?page=${page + 1}&pageSize=25`), placeholderData: keepPreviousData,
  })
  return (
    <>
      <PageHeader title="Notifications" subtitle="Open one to go straight to it."
        action={<Button variant="outlined" disabled={readAll.isPending || !list.data?.items.some((n) => !n.isRead)} onClick={() => readAll.mutate()}>Mark all as read</Button>} />
      <QueryState isLoading={list.isLoading} error={list.error} />
      {list.data && (
        <Paper sx={{ p: 1 }}>
          <NotificationList items={list.data.items} onOpen={open} />
          {list.data.totalCount > 25 && <TablePagination component="div" count={list.data.totalCount} page={page} rowsPerPage={25} rowsPerPageOptions={[25]} onPageChange={(_, p) => setPage(p)} />}
        </Paper>
      )}
    </>
  )
}
