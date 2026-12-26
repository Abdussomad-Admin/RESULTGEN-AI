import { useState, type ReactNode } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import {
  Avatar,
  Chip,
  Box,
  Drawer,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Typography,
} from '@mui/material'
import MenuIcon from '@mui/icons-material/Menu'
import DashboardIcon from '@mui/icons-material/SpaceDashboardOutlined'
import EventIcon from '@mui/icons-material/EventOutlined'
import ClassIcon from '@mui/icons-material/ClassOutlined'
import MenuBookIcon from '@mui/icons-material/MenuBookOutlined'
import SchoolIcon from '@mui/icons-material/SchoolOutlined'
import PeopleIcon from '@mui/icons-material/PeopleAltOutlined'
import AssignmentIndIcon from '@mui/icons-material/AssignmentIndOutlined'
import FamilyRestroomIcon from '@mui/icons-material/FamilyRestroomOutlined'
import LogoutIcon from '@mui/icons-material/LogoutOutlined'
import EditNoteIcon from '@mui/icons-material/EditNoteOutlined'
import ResultsIcon from '@mui/icons-material/AssessmentOutlined'
import TopicIcon from '@mui/icons-material/TopicOutlined'
import GradingIcon from '@mui/icons-material/GradingOutlined'
import type { PermissionScope } from '../api/types'
import InsightsIcon from '@mui/icons-material/InsightsOutlined'
import RateReviewIcon from '@mui/icons-material/RateReviewOutlined'
import VolunteerIcon from '@mui/icons-material/VolunteerActivismOutlined'
import BellIcon from '@mui/icons-material/NotificationsOutlined'
import HistoryIcon from '@mui/icons-material/HistoryOutlined'
import KeyIcon from '@mui/icons-material/KeyOutlined'
import HubIcon from '@mui/icons-material/HubOutlined'
import RouteIcon from '@mui/icons-material/RouteOutlined'
import ChildIcon from '@mui/icons-material/ChildCareOutlined'
import { api } from '../api/client'
import type { DashboardSummary } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { colors } from '../theme/theme'
import { formatDate, initials } from './format'
import { ChangePasswordDialog } from './ChangePasswordDialog'
import { NotificationBell, useUnreadCount } from './NotificationBell'
import { useRecommendations } from '../pages/insights/AiReviewPages'
import { useParentReports } from '../pages/insights/ParentReportPages'
import { risingChildren } from './motion'
import { Backdrop } from './Backdrop'
import { Logo } from './Logo'
import { GlassPanel } from './GlassPanel'

const sidebarWidth = 272

type MenuItem = { to: string; label: string; icon: ReactNode; count?: 'reviews' | 'unread'; permission?: string; scopes?: PermissionScope[] }

/** Menu entries are shown only when the user's role has the permission (the API checks again). */
const menu: MenuItem[] = [
  { to: '/', label: 'Dashboard', icon: <DashboardIcon /> },
  { to: '/notifications', label: 'Notifications', icon: <BellIcon />, count: 'unread' },
  { to: '/students', label: 'Students', icon: <SchoolIcon />, permission: 'students.view' },
  { to: '/assessments', label: 'Upload results', icon: <EditNoteIcon />, permission: 'scores.enter' },
  { to: '/results', label: 'Results', icon: <ResultsIcon />, permission: 'results.view', scopes: ['School', 'Assigned'] },
  { to: '/my-children', label: 'My children', icon: <ChildIcon />, permission: 'results.view', scopes: ['Linked'] },
  { to: '/my-results', label: "My children's results", icon: <ResultsIcon />, permission: 'results.view', scopes: ['Linked'] },
  { to: '/insights', label: 'Learning insights', icon: <InsightsIcon />, permission: 'insights.view', scopes: ['School', 'Assigned'] },
  { to: '/my-learning-paths', label: 'Learning paths', icon: <RouteIcon />, permission: 'results.view', scopes: ['Linked'] },
  { to: '/orchestration', label: 'AI orchestration', icon: <HubIcon />, permission: 'ai.review' },
  { to: '/ai-reviews', label: 'AI reviews', icon: <RateReviewIcon />, count: 'reviews', permission: 'ai.review' },
  { to: '/learning-paths', label: 'Learning paths', icon: <RouteIcon />, permission: 'ai.review' },
  { to: '/interventions', label: 'Interventions', icon: <VolunteerIcon />, permission: 'interventions.manage' },
  { to: '/sessions', label: 'Sessions & terms', icon: <EventIcon />, permission: 'school.manage' },
  { to: '/classes', label: 'Classes', icon: <ClassIcon />, permission: 'school.manage' },
  { to: '/subjects', label: 'Subjects', icon: <MenuBookIcon />, permission: 'school.manage' },
  { to: '/topics', label: 'Topics', icon: <TopicIcon />, permission: 'school.manage' },
  { to: '/grading', label: 'Grading', icon: <GradingIcon />, permission: 'school.manage' },
  { to: '/people', label: 'Teachers & parents', icon: <PeopleIcon />, permission: 'teachers.manage' },
  { to: '/teacher-assignments', label: 'Teacher assignments', icon: <AssignmentIndIcon />, permission: 'teachers.manage' },
  { to: '/parent-links', label: 'Parent links', icon: <FamilyRestroomIcon />, permission: 'students.manage' },
  { to: '/activity', label: 'Activity log', icon: <HistoryIcon />, permission: 'audit.view' },
]

/** AI drafts waiting for this person. Its own component, so that only people who review AI ask for it. */
function PendingReviewsBadge() {
  const plans = useRecommendations('Pending')
  const reports = useParentReports('Pending')
  return <CountBadge value={(plans.data?.length ?? 0) + (reports.data?.length ?? 0)} label="waiting for review" />
}

function UnreadBadge() {
  return <CountBadge value={useUnreadCount()} label="unread" />
}

function CountBadge({ value, label }: { value: number; label: string }) {
  if (value === 0) return null
  return <Chip size="small" color="primary" label={value > 99 ? '99+' : value} aria-label={`${value} ${label}`} sx={{ height: 22, minWidth: 26 }} />
}

const roleLabels: Record<string, string> = { SchoolAdmin: 'School admin', Teacher: 'Teacher', Parent: 'Parent', Student: 'Student' }

function SidebarContent({ onNavigate }: { onNavigate?: () => void }) {
  const { me, can, logout } = useAuth()
  const summary = useQuery({
    queryKey: ['dashboard'],
    queryFn: () => api<DashboardSummary>('/api/v1/dashboard/summary'),
    enabled: Boolean(me?.school) && me?.role !== 'Student',
  })
  const [changingPassword, setChangingPassword] = useState(false)
  const term = summary.data?.currentTerm
  const session = summary.data?.currentSession
  const schoolName = me?.school?.name ?? 'ResultGen AI'

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', height: '100%', gap: 2 }}>
      <Box sx={{ px: 1, pt: 0.5 }}><Logo size={22} /></Box>
      <Box
        sx={{
          display: 'flex',
          alignItems: 'center',
          gap: 1.5,
          p: 1.5,
          borderRadius: '18px',
          bgcolor: colors.inset,
          border: `1px solid ${colors.border}`,
        }}
      >
        <Avatar variant="rounded" sx={{ bgcolor: colors.primary, color: '#fff', fontWeight: 700, borderRadius: '12px' }}>
          {initials(schoolName)}
        </Avatar>
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
          <Typography sx={{ fontWeight: 650 }} noWrap>
            {schoolName}
          </Typography>
          <Typography variant="body2" color="text.secondary" noWrap>
            {me?.role ? roleLabels[me.role] : 'Platform owner'} · {me?.fullName}
          </Typography>
        </Box>
        <Box sx={{ display: { xs: 'none', md: 'block' } }}><NotificationBell /></Box>
      </Box>

      <Box component="nav" aria-label="Main menu" sx={{ flexGrow: 1, overflowY: 'auto', mx: -1 }}>
        <List disablePadding>
          {menu
            .filter((item) => {
              if (item.count === 'unread') return Boolean(me?.school)
              if (!item.permission) return true // the start page
              const scope = me?.permissions[item.permission]
              return can(item.permission) && (!item.scopes || (scope !== undefined && item.scopes.includes(scope)))
            })
            .map((item) => (
              <ListItemButton key={item.to} component={NavLink} to={item.to} end={item.to === '/'} onClick={onNavigate}>
                <ListItemIcon>{item.icon}</ListItemIcon>
                <ListItemText primary={item.to === '/' && !me?.school ? 'Schools' : item.label} />
                {item.count === 'reviews' && <PendingReviewsBadge />}
                {item.count === 'unread' && <UnreadBadge />}
              </ListItemButton>
            ))}
        </List>
      </Box>

      {term && (
        <Box sx={{ p: 2, borderRadius: '18px', bgcolor: 'rgba(124,92,255,0.16)', border: `1px solid rgba(124,92,255,0.4)` }}>
          <Typography variant="body2" color="text.secondary">
            Current term
          </Typography>
          <Typography sx={{ fontWeight: 650 }}>
            {term.name} · {session?.name}
          </Typography>
          {term.endDate && (
            <Typography variant="body2" color="text.secondary">
              Ends {formatDate(term.endDate)}
            </Typography>
          )}
        </Box>
      )}

      <Box sx={{ mx: -1 }}>
        <ListItemButton onClick={() => setChangingPassword(true)}>
          <ListItemIcon>
            <KeyIcon />
          </ListItemIcon>
          <ListItemText primary="Change password" />
        </ListItemButton>
        {changingPassword && <ChangePasswordDialog onClose={() => setChangingPassword(false)} />}
        <ListItemButton onClick={() => void logout()}>
          <ListItemIcon>
            <LogoutIcon />
          </ListItemIcon>
          <ListItemText primary="Sign out" />
        </ListItemButton>
      </Box>
    </Box>
  )
}

/** One floating glass panel: the menu on the left, the page in the middle, and, on the dashboards, a column of cards on the right. */
export function AppShell() {
  const [mobileOpen, setMobileOpen] = useState(false)
  const { pathname } = useLocation()
  const isDashboard = pathname === '/'

  return (
    <Box sx={{ minHeight: '100vh', p: { xs: 1, md: 2, xl: 3 } }}>
      <Backdrop dim />
      <GlassPanel sx={{ display: 'flex', alignItems: 'flex-start', p: { xs: 0, md: 0 }, minHeight: { xs: 'calc(100vh - 16px)', md: 'calc(100vh - 32px)', xl: 'calc(100vh - 48px)' } }}>
        <Box
          component="aside"
          sx={{
            display: { xs: 'none', md: 'block' }, width: sidebarWidth, flexShrink: 0, p: 2, position: 'sticky', top: { md: 16, xl: 24 },
            height: { md: 'calc(100vh - 34px)', xl: 'calc(100vh - 50px)' }, borderRight: `1px solid ${colors.border}`,
          }}
        >
          <SidebarContent />
        </Box>

        <Drawer
          variant="temporary"
          open={mobileOpen}
          onClose={() => setMobileOpen(false)}
          sx={{ display: { xs: 'block', md: 'none' }, '& .MuiDrawer-paper': { width: sidebarWidth, p: 2 } }}
        >
          <SidebarContent onNavigate={() => setMobileOpen(false)} />
        </Drawer>

        <Box component="main" sx={{ flexGrow: 1, minWidth: 0, p: { xs: 1.5, sm: 2, md: 3 } }}>
          <Box sx={{ display: { xs: 'flex', md: 'none' }, alignItems: 'center', gap: 1, mb: 2 }}>
            <IconButton aria-label="Open menu" onClick={() => setMobileOpen(true)}>
              <MenuIcon />
            </IconButton>
            <Box sx={{ flexGrow: 1 }}><Logo size={20} /></Box>
            <NotificationBell />
          </Box>
          {isDashboard ? (
            <Outlet />
          ) : (
            // The parts of a page follow one another in. Tables and score grids stay still.
            <Box sx={risingChildren({ skipTables: true })}>
              <Outlet />
            </Box>
          )}
        </Box>
      </GlassPanel>
    </Box>
  )
}
