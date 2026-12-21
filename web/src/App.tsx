import type { ReactElement } from 'react'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router'
import { Box, CircularProgress } from '@mui/material'
import { useAuth } from './auth/AuthContext'
import { AppShell } from './components/AppShell'
import * as AssignmentsAndLinks from './pages/AssignmentsAndLinksPages'
import { ClassesPage, SubjectsPage } from './pages/SimpleListPages'
import { DashboardPage } from './pages/DashboardPage'
import { LoginPage } from './pages/LoginPage'
import { PeoplePage } from './pages/PeoplePage'
import { SessionsPage } from './pages/SessionsPage'
import { StudentsPage } from './pages/StudentsPage'

/** Shows the page only if the user has the permission; otherwise goes to the dashboard. */
function Guard({ permission, children }: { permission: string; children: ReactElement }) {
  const { can } = useAuth()
  return can(permission) ? children : <Navigate to="/" replace />
}

function App() {
  const { me, isLoading } = useAuth()

  if (isLoading) {
    return (
      <Box sx={{ display: 'grid', placeItems: 'center', minHeight: '100vh' }}>
        <CircularProgress aria-label="Loading" />
      </Box>
    )
  }

  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        {me ? (
          <Route element={<AppShell />}>
            <Route index element={<DashboardPage />} />
            <Route path="sessions" element={<Guard permission="school.manage"><SessionsPage /></Guard>} />
            <Route path="classes" element={<Guard permission="school.manage"><ClassesPage /></Guard>} />
            <Route path="subjects" element={<Guard permission="school.manage"><SubjectsPage /></Guard>} />
            <Route path="students" element={<Guard permission="students.view"><StudentsPage /></Guard>} />
            <Route path="people" element={<Guard permission="teachers.manage"><PeoplePage /></Guard>} />
            <Route path="teacher-assignments" element={<Guard permission="teachers.manage"><AssignmentsAndLinks.TeacherAssignmentsPage /></Guard>} />
            <Route path="parent-links" element={<Guard permission="students.manage"><AssignmentsAndLinks.ParentLinksPage /></Guard>} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        ) : (
          <Route path="*" element={<Navigate to="/login" replace />} />
        )}
      </Routes>
    </BrowserRouter>
  )
}

export default App
