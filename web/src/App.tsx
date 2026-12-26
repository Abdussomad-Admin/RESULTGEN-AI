import type { ReactElement } from 'react'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router'
import { Box, CircularProgress } from '@mui/material'
import type { PermissionScope } from './api/types'
import { useAuth } from './auth/AuthContext'
import { AppShell } from './components/AppShell'
import * as AssignmentsAndLinks from './pages/AssignmentsAndLinksPages'
import { ClassesPage, SubjectsPage } from './pages/SimpleListPages'
import { ActivityLogPage } from './pages/ActivityLogPage'
import { InvitePage } from './pages/InvitePage'
import { PlatformPage } from './pages/PlatformPage'
import { NotificationsPage } from './pages/NotificationsPage'
import { ScanReviewPage } from './pages/results/ScanReviewPage'
import { ReleasedResultPage } from './pages/results/ReleasedResults'
import { DashboardPage } from './pages/DashboardPage'
import { LoginPage } from './pages/LoginPage'
import { PeoplePage } from './pages/PeoplePage'
import { SessionsPage } from './pages/SessionsPage'
import { StudentsPage } from './pages/StudentsPage'
import { AssessmentsPage } from './pages/results/AssessmentsPage'
import { MyChildrenResultsPage, ResultsPage } from './pages/results/ResultsPages'
import { QuestionsPage } from './pages/results/QuestionsPage'
import { ScoreEntryPage } from './pages/results/ScoreEntryPage'
import { GradingPage, TopicsPage } from './pages/results/SetupPages'
import { InsightsPage, StudentInsightPage } from './pages/insights/InsightsPages'
import { RecommendationReviewPage } from './pages/insights/AiReviewPages'
import { AllAiReviewsPage, MyChildrenPage, ParentReportReviewPage } from './pages/insights/ParentReportPages'
import { LearningPathReviewPage, LearningPathsPage, MyLearningPathsPage } from './pages/orchestration/LearningPathPages'
import { OrchestrationPage, OrchestrationRunPage } from './pages/orchestration/OrchestrationPages'
import { MyLearningPage } from './pages/student/MyLearningPage'
import { InterventionDetailPage, InterventionsPage } from './pages/interventions/InterventionPages'

/**
 * Shows the page only if the user has the permission (and, when given, one of the scopes);
 * otherwise goes to the dashboard. The API checks again on every request.
 */
function Guard({ permission, scopes, children }: { permission: string; scopes?: PermissionScope[]; children: ReactElement }) {
  const { me, can } = useAuth()
  const scope = me?.permissions[permission]
  const allowed = can(permission) && (!scopes || (scope !== undefined && scopes.includes(scope)))
  return allowed ? children : <Navigate to="/" replace />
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
        <Route path="/invite" element={<InvitePage />} />
        {me ? (
          <Route element={<AppShell />}>
            <Route index element={me.isPlatformOwner && !me.school ? <PlatformPage /> : me.role === 'Student' ? <MyLearningPage /> : <DashboardPage />} />
            <Route path="scans/:id" element={<Guard permission="scores.import"><ScanReviewPage /></Guard>} />
            <Route path="notifications" element={<NotificationsPage />} />
            <Route path="released/:assessmentId/:studentId" element={<ReleasedResultPage />} />
            <Route path="sessions" element={<Guard permission="school.manage"><SessionsPage /></Guard>} />
            <Route path="classes" element={<Guard permission="school.manage"><ClassesPage /></Guard>} />
            <Route path="subjects" element={<Guard permission="school.manage"><SubjectsPage /></Guard>} />
            <Route path="students" element={<Guard permission="students.view"><StudentsPage /></Guard>} />
            <Route path="people" element={<Guard permission="teachers.manage"><PeoplePage /></Guard>} />
            <Route path="teacher-assignments" element={<Guard permission="teachers.manage"><AssignmentsAndLinks.TeacherAssignmentsPage /></Guard>} />
            <Route path="parent-links" element={<Guard permission="students.manage"><AssignmentsAndLinks.ParentLinksPage /></Guard>} />
            <Route path="activity" element={<Guard permission="audit.view"><ActivityLogPage /></Guard>} />
            <Route path="topics" element={<Guard permission="school.manage"><TopicsPage /></Guard>} />
            <Route path="grading" element={<Guard permission="school.manage"><GradingPage /></Guard>} />
            <Route path="assessments" element={<Guard permission="scores.enter"><AssessmentsPage /></Guard>} />
            <Route path="assessments/:id" element={<Guard permission="scores.enter"><ScoreEntryPage /></Guard>} />
            <Route path="assessments/:id/questions" element={<Guard permission="scores.enter"><QuestionsPage /></Guard>} />
            <Route path="results" element={<Guard permission="results.view" scopes={['School', 'Assigned']}><ResultsPage /></Guard>} />
            <Route path="my-results" element={<Guard permission="results.view" scopes={['Linked']}><MyChildrenResultsPage /></Guard>} />
            <Route path="insights" element={<Guard permission="insights.view" scopes={['School', 'Assigned']}><InsightsPage /></Guard>} />
            <Route path="insights/students/:termId/:studentId" element={<Guard permission="insights.view" scopes={['School', 'Assigned']}><StudentInsightPage /></Guard>} />
            <Route path="ai-reviews" element={<Guard permission="ai.review"><AllAiReviewsPage /></Guard>} />
            <Route path="ai-reviews/parent-reports/:id" element={<Guard permission="ai.review"><ParentReportReviewPage /></Guard>} />
            <Route path="interventions" element={<Guard permission="interventions.manage"><InterventionsPage /></Guard>} />
            <Route path="interventions/:id" element={<Guard permission="interventions.manage"><InterventionDetailPage /></Guard>} />
            <Route path="orchestration" element={<Guard permission="ai.review"><OrchestrationPage /></Guard>} />
            <Route path="orchestration/:id" element={<Guard permission="ai.review"><OrchestrationRunPage /></Guard>} />
            <Route path="learning-paths" element={<Guard permission="ai.review"><LearningPathsPage /></Guard>} />
            <Route path="learning-paths/:id" element={<Guard permission="ai.review"><LearningPathReviewPage /></Guard>} />
            <Route path="my-learning-paths" element={<Guard permission="results.view" scopes={['Linked']}><MyLearningPathsPage /></Guard>} />
            <Route path="my-children" element={<Guard permission="results.view" scopes={['Linked']}><MyChildrenPage /></Guard>} />
            <Route path="ai-reviews/:id" element={<Guard permission="ai.review"><RecommendationReviewPage /></Guard>} />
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
