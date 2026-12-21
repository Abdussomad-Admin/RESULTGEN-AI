import { useState, type ReactNode } from 'react'
import { NavLink, Outlet } from 'react-router'
import {
  AppBar,
  Box,
  Button,
  Divider,
  Drawer,
  IconButton,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Toolbar,
  Typography,
} from '@mui/material'
import MenuIcon from '@mui/icons-material/Menu'
import DashboardIcon from '@mui/icons-material/Dashboard'
import EventIcon from '@mui/icons-material/Event'
import ClassIcon from '@mui/icons-material/Class'
import MenuBookIcon from '@mui/icons-material/MenuBook'
import SchoolIcon from '@mui/icons-material/School'
import PeopleIcon from '@mui/icons-material/People'
import AssignmentIndIcon from '@mui/icons-material/AssignmentInd'
import FamilyRestroomIcon from '@mui/icons-material/FamilyRestroom'
import { useAuth } from '../auth/AuthContext'

const drawerWidth = 248

type MenuItem = { to: string; label: string; icon: ReactNode; permission?: string }

/** Menu entries are shown only when the user's role has the permission (the API checks again). */
const menu: MenuItem[] = [
  { to: '/', label: 'Dashboard', icon: <DashboardIcon /> },
  { to: '/sessions', label: 'Sessions & terms', icon: <EventIcon />, permission: 'school.manage' },
  { to: '/classes', label: 'Classes', icon: <ClassIcon />, permission: 'school.manage' },
  { to: '/subjects', label: 'Subjects', icon: <MenuBookIcon />, permission: 'school.manage' },
  { to: '/students', label: 'Students', icon: <SchoolIcon />, permission: 'students.view' },
  { to: '/people', label: 'Teachers & parents', icon: <PeopleIcon />, permission: 'teachers.manage' },
  { to: '/teacher-assignments', label: 'Teacher assignments', icon: <AssignmentIndIcon />, permission: 'teachers.manage' },
  { to: '/parent-links', label: 'Parent links', icon: <FamilyRestroomIcon />, permission: 'students.manage' },
]

const roleLabels: Record<string, string> = { SchoolAdmin: 'School admin', Teacher: 'Teacher', Parent: 'Parent' }

export function AppShell() {
  const { me, can, logout } = useAuth()
  const [mobileOpen, setMobileOpen] = useState(false)

  const nav = (
    <Box component="nav" aria-label="Main menu">
      <Toolbar />
      <List>
        {menu
          .filter((item) => !item.permission || can(item.permission))
          .map((item) => (
            <ListItemButton
              key={item.to}
              component={NavLink}
              to={item.to}
              end={item.to === '/'}
              onClick={() => setMobileOpen(false)}
              sx={{ '&.active': { bgcolor: 'action.selected', fontWeight: 600 } }}
            >
              <ListItemIcon>{item.icon}</ListItemIcon>
              <ListItemText primary={item.label} />
            </ListItemButton>
          ))}
      </List>
    </Box>
  )

  return (
    <Box sx={{ display: 'flex', minHeight: '100vh' }}>
      <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
        <Toolbar>
          <IconButton
            color="inherit"
            edge="start"
            aria-label="Open menu"
            onClick={() => setMobileOpen(true)}
            sx={{ mr: 1, display: { md: 'none' } }}
          >
            <MenuIcon />
          </IconButton>
          <Typography variant="h6" component="div" sx={{ flexGrow: 1 }}>
            ResultGen AI
            {me?.school && (
              <Typography component="span" sx={{ ml: 1.5, opacity: 0.85, fontSize: '0.95rem' }}>
                {me.school.name}
              </Typography>
            )}
          </Typography>
          <Typography sx={{ mr: 2, display: { xs: 'none', sm: 'block' } }}>
            {me?.fullName}
            {me?.role && ` · ${roleLabels[me.role]}`}
          </Typography>
          <Button color="inherit" onClick={() => void logout()}>
            Sign out
          </Button>
        </Toolbar>
      </AppBar>

      <Drawer
        variant="temporary"
        open={mobileOpen}
        onClose={() => setMobileOpen(false)}
        sx={{ display: { xs: 'block', md: 'none' }, '& .MuiDrawer-paper': { width: drawerWidth } }}
      >
        {nav}
      </Drawer>
      <Drawer
        variant="permanent"
        sx={{
          display: { xs: 'none', md: 'block' },
          width: drawerWidth,
          flexShrink: 0,
          '& .MuiDrawer-paper': { width: drawerWidth, boxSizing: 'border-box' },
        }}
        open
      >
        {nav}
        <Divider />
      </Drawer>

      <Box component="main" sx={{ flexGrow: 1, p: { xs: 2, md: 4 }, minWidth: 0 }}>
        <Toolbar />
        <Outlet />
      </Box>
    </Box>
  )
}
