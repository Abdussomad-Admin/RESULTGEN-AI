import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'
import { Alert, Badge, Box, Button, IconButton, List, ListItemButton, ListItemText, Popover, Stack, Typography } from '@mui/material'
import BellIcon from '@mui/icons-material/NotificationsOutlined'
import { api } from '../api/client'
import type { AppNotification, Paged } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { colors } from '../theme/theme'

export function useNotificationActions() {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['notifications'] })
  const readAll = useMutation({ mutationFn: () => api('/api/v1/notifications/read-all', 'POST'), onSuccess: refresh })
  const open = (n: AppNotification) => {
    // Going to the result matters more than the "read" mark, so it does not wait for it.
    if (!n.isRead) void api(`/api/v1/notifications/${n.id}/read`, 'POST').then(refresh, () => undefined)
    // The page may already be loaded with older data.
    void queryClient.invalidateQueries({ predicate: (q) => q.queryKey[0] !== 'notifications' })
    void navigate(n.link)
  }
  return { open, readAll }
}

export function NotificationList({ items, onOpen }: { items: AppNotification[]; onOpen: (n: AppNotification) => void }) {
  if (items.length === 0) return <Typography color="text.secondary" sx={{ p: 2 }}>Nothing yet. New results and reports are announced here.</Typography>
  return (
    <List disablePadding>
      {items.map((n) => (
        <ListItemButton key={n.id} onClick={() => onOpen(n)} sx={{ borderRadius: '12px', alignItems: 'flex-start', gap: 1.5 }}>
          <Box aria-hidden sx={{ width: 10, height: 10, mt: 1, borderRadius: '50%', flexShrink: 0, bgcolor: n.isRead ? 'transparent' : colors.violetText }} />
          <ListItemText
            primary={<Typography sx={{ fontWeight: n.isRead ? 400 : 700 }}>{n.title}{!n.isRead && <Box component="span" sx={{ position: 'absolute', width: '1px', height: '1px', overflow: 'hidden', clipPath: 'inset(50%)' }}> (new)</Box>}</Typography>}
            secondary={`${n.message} ${new Date(n.createdAt).toLocaleString(undefined, { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })}`}
          />
        </ListItemButton>
      ))}
    </List>
  )
}

/** Asked again every 45 seconds while the tab is visible. The menu and the bell share one request. */
export function useUnreadCount() {
  const { me } = useAuth()
  const count = useQuery({
    queryKey: ['notifications', 'count'], queryFn: () => api<{ count: number }>('/api/v1/notifications/unread-count'),
    enabled: Boolean(me?.school), refetchInterval: 45_000,
  })
  return count.data?.count ?? 0
}

/** The list loads only when opened. */
export function NotificationBell() {
  const { me } = useAuth()
  const navigate = useNavigate()
  const [anchor, setAnchor] = useState<HTMLElement | null>(null)
  const { open, readAll } = useNotificationActions()
  const unread = useUnreadCount()
  const latest = useQuery({
    queryKey: ['notifications', 'latest'], queryFn: () => api<Paged<AppNotification>>('/api/v1/notifications?pageSize=8'), enabled: anchor !== null, staleTime: 0,
  })
  if (!me?.school) return null
  return (
    <>
      <IconButton aria-label={unread > 0 ? `Notifications, ${unread} unread` : 'Notifications'} onClick={(e) => setAnchor(e.currentTarget)}>
        <Badge badgeContent={unread} color="error" max={99}><BellIcon /></Badge>
      </IconButton>
      <Popover open={anchor !== null} anchorEl={anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        slotProps={{ paper: { sx: { width: 380, maxWidth: 'calc(100vw - 32px)', p: 1.5 } } }}>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', px: 1, mb: 1 }}>
          <Typography variant="h6" component="h2">Notifications</Typography>
          <Button size="small" disabled={unread === 0 || readAll.isPending} onClick={() => readAll.mutate()}>Mark all as read</Button>
        </Stack>
        {latest.error && <Alert severity="error">Could not load the notifications.</Alert>}
        {latest.data && <NotificationList items={latest.data.items} onOpen={(n) => { setAnchor(null); open(n) }} />}
        <Button fullWidth size="small" sx={{ mt: 1 }} onClick={() => { setAnchor(null); void navigate('/notifications') }}>See all notifications</Button>
      </Popover>
    </>
  )
}
