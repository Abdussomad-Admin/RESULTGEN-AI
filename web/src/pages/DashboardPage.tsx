import { useState, type ReactNode } from 'react'
import { Link as RouterLink, useNavigate } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import {
  Alert,
  Box,
  Button,
  ButtonBase,
  Chip,
  IconButton,
  LinearProgress,
  Link,
  Menu,
  MenuItem,
  Skeleton,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material'
import SchoolIcon from '@mui/icons-material/SchoolOutlined'
import ClassIcon from '@mui/icons-material/ClassOutlined'
import MenuBookIcon from '@mui/icons-material/MenuBookOutlined'
import CoPresentIcon from '@mui/icons-material/CoPresentOutlined'
import FamilyRestroomIcon from '@mui/icons-material/FamilyRestroomOutlined'
import AssignmentIndIcon from '@mui/icons-material/AssignmentIndOutlined'
import AddIcon from '@mui/icons-material/Add'
import MoreHorizIcon from '@mui/icons-material/MoreHoriz'
import ChevronRightIcon from '@mui/icons-material/ChevronRight'
import { Bar, BarChart, CartesianGrid, Cell, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../api/client'
import type { AppNotification, DashboardSummary, LearningDashboard, Paged } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { formatDate, greeting, initials } from '../components/format'
import { Gauge } from '../components/Gauge'
import { InsetCard } from '../components/GlassPanel'
import { rise, risingChildren, useChartIntro, useCountUp } from '../components/motion'
import { NotificationList, useNotificationActions } from '../components/NotificationBell'
import { colors } from '../theme/theme'
import { UploadResultsCard } from './results/UploadResultsCard'
import { ReleasedResultsCard } from './results/ReleasedResults'
import { useRecommendations } from './insights/AiReviewPages'
import { ChildCardView, useMyChildren, useParentReports } from './insights/ParentReportPages'
import { ChangeLine } from './interventions/InterventionPages'
import { formatScore } from '../components/Pickers'

const tilePalette = [colors.violetText, colors.blue, colors.teal, colors.amber, colors.coral, '#67E8F9']

const sideMotion = risingChildren({ from: 3 }) as object

type Tile = { key: string; label: string; value: number; sub: string; icon: ReactNode; to?: string }

function CardTitle({ title, count, action }: { title: string; count?: number; action?: ReactNode }) {
  return (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 2, flexWrap: 'wrap', rowGap: 1 }}>
      <Typography variant="h6" component="h2">
        {title}
      </Typography>
      {count !== undefined && <Chip size="small" label={count} sx={{ bgcolor: colors.track }} />}
      <Box sx={{ flexGrow: 1 }} />
      {action}
    </Stack>
  )
}

function StatCard({ tile, color, order }: { tile: Tile; color: string; order: number }) {
  const navigate = useNavigate()
  const shown = useCountUp(tile.value)
  return (
    <ButtonBase
      onClick={() => tile.to && navigate(tile.to)}
      disabled={!tile.to}
      aria-label={`${tile.label}: ${tile.value} ${tile.sub}`}
      sx={{
        ...rise(order), justifyContent: 'flex-start', gap: { xs: 1, sm: 1.5 }, textAlign: 'left', p: { xs: 1.25, sm: 1.75 }, borderRadius: '20px', bgcolor: colors.inset, border: `1px solid ${colors.border}`,
        transition: 'background-color 150ms, border-color 150ms', '&:hover': { bgcolor: colors.surfaceStrong, borderColor: `${color}88` },
      }}
    >
      <Box sx={{ width: { xs: 36, sm: 44 }, height: { xs: 36, sm: 44 }, flexShrink: 0, borderRadius: '14px', display: 'grid', placeItems: 'center', bgcolor: `${color}26`, color }}>{tile.icon}</Box>
      <Box sx={{ minWidth: 0 }}>
        <Typography variant="body2" color="text.secondary" sx={{ lineHeight: 1.25 }}>{tile.label}</Typography>
        <Typography variant="h5" component="p" sx={{ fontWeight: 800, lineHeight: 1.2 }}>{shown}</Typography>
        <Typography variant="caption" color="text.secondary" component="p" sx={{ lineHeight: 1.25 }}>{tile.sub}</Typography>
      </Box>
    </ButtonBase>
  )
}

function StatRow({ tiles }: { tiles: Tile[] }) {
  return (
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', sm: 'repeat(auto-fit, minmax(150px, 1fr))' }, gap: 1.5, mt: 3 }}>
      {tiles.map((tile, i) => <StatCard key={tile.key} tile={tile} color={tilePalette[i % tilePalette.length]} order={i} />)}
    </Box>
  )
}

function StudentsPerClassCard({ data }: { data: DashboardSummary['studentsPerClass'] }) {
  const [mode, setMode] = useState<'count' | 'share'>('count')
  const intro = useChartIntro()
  const total = data.reduce((sum, c) => sum + c.students, 0)
  const rows = data.map((c) => ({
    name: c.className,
    value: mode === 'count' ? c.students : total === 0 ? 0 : Math.round((100 * c.students) / total),
  }))

  return (
    <InsetCard>
      <CardTitle
        title="Students per class"
        action={
          <ToggleButtonGroup
            size="small"
            exclusive
            value={mode}
            onChange={(_, value) => value && setMode(value)}
            aria-label="Show students as"
            sx={{ '& .MuiToggleButton-root': { borderRadius: 999, px: 1.5, py: 0.25, textTransform: 'none' } }}
          >
            <ToggleButton value="count">Count</ToggleButton>
            <ToggleButton value="share">Share %</ToggleButton>
          </ToggleButtonGroup>
        }
      />
      {rows.length === 0 ? (
        <Typography color="text.secondary">No enrolments in the current session yet.</Typography>
      ) : (
        <Box sx={{ height: 220 }}>
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={rows} margin={{ top: 8, right: 8, left: -16, bottom: 0 }}>
              <CartesianGrid vertical={false} stroke="rgba(255,255,255,0.06)" />
              <XAxis dataKey="name" tick={{ fill: colors.textMuted, fontSize: 12 }} axisLine={false} tickLine={false} />
              <YAxis allowDecimals={false} tick={{ fill: colors.textMuted, fontSize: 12 }} axisLine={false} tickLine={false} />
              <Tooltip
                cursor={{ fill: 'rgba(255,255,255,0.04)' }}
                contentStyle={{ background: colors.popover, border: `1px solid ${colors.border}`, borderRadius: 12, color: colors.text }}
                formatter={(value) => [mode === 'count' ? `${value} students` : `${value}%`, '']}
              />
              <Bar dataKey="value" radius={[10, 10, 4, 4]} maxBarSize={56} isAnimationActive={intro} animationDuration={600}>
                {rows.map((row, i) => (
                  <Cell key={row.name} fill={i % 2 === 0 ? '#9A82FF' : colors.teal} />
                ))}
              </Bar>
            </BarChart>
          </ResponsiveContainer>
        </Box>
      )}
    </InsetCard>
  )
}

function AssignmentsPerSubjectCard({ data, classes }: { data: DashboardSummary['assignmentsPerSubject']; classes: number }) {
  const max = Math.max(1, classes, ...data.map((d) => d.assignments))
  return (
    <InsetCard>
      <CardTitle title="Teacher assignments by subject" />
      {data.length === 0 ? (
        <Typography color="text.secondary">No subjects yet.</Typography>
      ) : (
        <Stack spacing={1.75}>
          {data.map((d, i) => (
            <Box key={d.subjectId}>
              <Stack direction="row" sx={{ justifyContent: 'space-between', mb: 0.5 }}>
                <Typography variant="body2">{d.subjectName}</Typography>
                <Typography variant="body2" sx={{ fontWeight: 650 }}>
                  {d.assignments}
                </Typography>
              </Stack>
              <LinearProgress
                variant="determinate"
                value={(100 * d.assignments) / max}
                aria-label={`${d.subjectName}: ${d.assignments} assignments`}
                sx={{ '& .MuiLinearProgress-bar': { bgcolor: tilePalette[i % tilePalette.length] } }}
              />
            </Box>
          ))}
        </Stack>
      )}
    </InsetCard>
  )
}

function RecentStudentsCard({ data, total, canManage }: { data: DashboardSummary['recentStudents']; total: number; canManage: boolean }) {
  const navigate = useNavigate()
  const [menu, setMenu] = useState<{ anchor: HTMLElement; id: string } | null>(null)
  return (
    <InsetCard>
      <CardTitle
        title="Recently added students"
        count={total}
        action={
          <Stack direction="row" spacing={1}>
            <Button variant="outlined" size="small" component={RouterLink} to="/students">
              View all
            </Button>
            {canManage && (
              <Button variant="contained" size="small" startIcon={<AddIcon />} component={RouterLink} to="/students?add=1">
                Add student
              </Button>
            )}
          </Stack>
        }
      />
      {data.length === 0 && <Typography color="text.secondary">No students yet.</Typography>}
      <Stack divider={<Box sx={{ borderTop: `1px solid ${colors.border}` }} />}>
        {data.map((s, i) => (
          <Stack key={s.id} direction="row" spacing={2} sx={{ alignItems: 'center', py: 1.25 }}>
            <Box
              aria-hidden
              sx={{
                width: 40,
                height: 40,
                borderRadius: '12px',
                display: 'grid',
                placeItems: 'center',
                fontWeight: 700,
                fontSize: 14,
                bgcolor: `${tilePalette[i % tilePalette.length]}33`,
                color: tilePalette[i % tilePalette.length],
              }}
            >
              {initials(`${s.firstName} ${s.lastName}`)}
            </Box>
            <Box sx={{ flexGrow: 1, minWidth: 0 }}>
              <Typography sx={{ fontWeight: 600 }} noWrap>
                {s.firstName} {s.lastName}
              </Typography>
              <Typography variant="body2" color="text.secondary" noWrap>
                {s.admissionNumber}
              </Typography>
            </Box>
            <Chip size="small" label={s.className ?? 'Not enrolled'} variant="outlined" />
            <IconButton aria-label={`More for ${s.firstName} ${s.lastName}`} onClick={(e) => setMenu({ anchor: e.currentTarget, id: s.id })}>
              <MoreHorizIcon />
            </IconButton>
          </Stack>
        ))}
      </Stack>
      <Menu anchorEl={menu?.anchor} open={menu !== null} onClose={() => setMenu(null)}>
        <MenuItem onClick={() => { setMenu(null); navigate('/students') }}>Open students list</MenuItem>
      </Menu>
    </InsetCard>
  )
}

function TermProgressCard({ summary, canManage }: { summary: DashboardSummary; canManage: boolean }) {
  const term = summary.currentTerm
  const progress = summary.termProgress
  const legend = [
    { label: 'Classes', value: summary.counts.classes, color: colors.violetText },
    { label: 'Subjects', value: summary.counts.subjects, color: colors.teal },
    ...(summary.counts.teacherAssignments !== null
      ? [{ label: 'Teacher assignments', value: summary.counts.teacherAssignments, color: colors.amber }]
      : []),
  ]
  return (
    <InsetCard>
      <CardTitle title="Term progress" />
      {term && progress ? (
        <>
          <Gauge percent={progress.percent} label={`${term.name} progress`} />
          <Typography color="text.secondary" sx={{ textAlign: 'center', mt: 1 }}>
            Day {progress.daysElapsed} of {progress.totalDays} · {progress.percent}% there
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ textAlign: 'center' }}>
            {term.name}: {formatDate(term.startDate)} to {formatDate(term.endDate)}
          </Typography>
        </>
      ) : (
        <Typography color="text.secondary">
          {term ? 'Add start and end dates to the current term to see progress.' : 'No current term is set.'}
        </Typography>
      )}
      <Stack spacing={1} sx={{ my: 2.5 }}>
        {legend.map((item) => (
          <Stack key={item.label} direction="row" spacing={1.5} sx={{ alignItems: 'center' }}>
            <Box aria-hidden sx={{ width: 10, height: 10, borderRadius: '50%', bgcolor: item.color }} />
            <Typography sx={{ flexGrow: 1 }}>{item.label}</Typography>
            <Typography sx={{ fontWeight: 650 }}>{item.value}</Typography>
          </Stack>
        ))}
      </Stack>
      {canManage && (
        <Button fullWidth variant="contained" size="large" component={RouterLink} to="/sessions">
          Manage terms
        </Button>
      )}
    </InsetCard>
  )
}

function SetupChecklistCard({ setup }: { setup: NonNullable<DashboardSummary['setup']> }) {
  const rows = [
    { label: 'Current session and terms', value: setup.hasCurrentSession ? Math.round((100 * Math.min(setup.termsInCurrentSession, 3)) / 3) : 0, detail: `${setup.termsInCurrentSession} of 3 terms`, to: '/sessions' },
    { label: 'Classes', value: setup.classes > 0 ? 100 : 0, detail: `${setup.classes} set up`, to: '/classes' },
    { label: 'Subjects', value: setup.subjects > 0 ? 100 : 0, detail: `${setup.subjects} set up`, to: '/subjects' },
    { label: 'Students enrolled', value: setup.studentsEnrolledPercent, detail: `${setup.studentsEnrolledPercent}%`, to: '/students' },
    { label: 'Class subjects with a teacher', value: setup.assignmentCoveragePercent, detail: `${setup.assignmentCoveragePercent}%`, to: '/teacher-assignments' },
    { label: 'Students with a parent linked', value: setup.parentLinkPercent, detail: `${setup.parentLinkPercent}%`, to: '/parent-links' },
  ]
  return (
    <InsetCard>
      <CardTitle title="Setup checklist" />
      <Stack spacing={2}>
        {rows.map((row) => {
          const done = row.value >= 100
          return (
            <Box key={row.label}>
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', mb: 0.75 }}>
                <Typography variant="body2" sx={{ flexGrow: 1 }}>
                  {row.label}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {row.detail}
                </Typography>
                <Chip
                  size="small"
                  clickable
                  component={RouterLink}
                  to={row.to}
                  label={done ? 'Open' : 'Fix'}
                  color={done ? 'default' : 'warning'}
                  variant={done ? 'outlined' : 'filled'}
                />
              </Stack>
              <LinearProgress
                variant="determinate"
                value={row.value}
                color={done ? 'success' : 'warning'}
                aria-label={`${row.label}: ${row.detail}`}
              />
            </Box>
          )
        })}
      </Stack>
      <Link component={RouterLink} to="/sessions" underline="hover" sx={{ display: 'inline-flex', alignItems: 'center', mt: 2 }}>
        Show all setup <ChevronRightIcon fontSize="small" />
      </Link>
    </InsetCard>
  )
}

/** AI suggestions waiting for a person (FR-6.4). Shown to roles with ai.review. */
function PendingAiReviewsCard() {
  const pending = useRecommendations('Pending')
  const reports = useParentReports('Pending')
  const items = pending.data ?? []
  const reportItems = reports.data ?? []
  return (
    <InsetCard>
      <CardTitle title="Pending AI reviews" count={pending.data && reports.data ? items.length + reportItems.length : undefined} />
      {pending.isLoading && <Skeleton variant="rounded" height={60} />}
      {pending.data && reports.data && items.length + reportItems.length === 0 && (
        <Typography variant="body2" color="text.secondary">
          Nothing to review. Open Learning insights and choose "Suggest interventions" for a class.
        </Typography>
      )}
      <Stack spacing={1.25}>
        {items.slice(0, 4).map((r) => (
          <Box key={r.id} component={RouterLink} to={`/ai-reviews/${r.id}`}
            sx={{ display: 'block', textDecoration: 'none', color: 'inherit', p: 1.25, borderRadius: 2, bgcolor: colors.field, '&:hover': { bgcolor: colors.surfaceStrong } }}>
            <Typography variant="subtitle2">{r.className} · {r.subjectName}</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden' }}>
              {r.summary}
            </Typography>
          </Box>
        ))}
        {reportItems.slice(0, 3).map((r) => (
          <Box key={r.id} component={RouterLink} to={`/ai-reviews/parent-reports/${r.id}`}
            sx={{ display: 'block', textDecoration: 'none', color: 'inherit', p: 1.25, borderRadius: 2, bgcolor: colors.field, '&:hover': { bgcolor: colors.surfaceStrong } }}>
            <Typography variant="subtitle2">Parent report · {r.studentName}</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden' }}>
              {r.headline}
            </Typography>
          </Box>
        ))}
      </Stack>
      <Link component={RouterLink} to="/ai-reviews" underline="hover" sx={{ display: 'inline-flex', alignItems: 'center', mt: 2 }}>
        All AI reviews <ChevronRightIcon fontSize="small" />
      </Link>
    </InsetCard>
  )
}

function LatestNotificationsCard() {
  const { open } = useNotificationActions()
  const latest = useQuery({ queryKey: ['notifications', 'latest'], queryFn: () => api<Paged<AppNotification>>('/api/v1/notifications?pageSize=8') })
  if (!latest.data) return null
  return (
    <InsetCard>
      <CardTitle title="Notifications" />
      <Box sx={{ mx: -1 }}><NotificationList items={latest.data.items.slice(0, 3)} onOpen={open} /></Box>
      <Link component={RouterLink} to="/notifications" underline="hover" sx={{ display: 'inline-flex', alignItems: 'center', mt: 1 }}>
        All notifications <ChevronRightIcon fontSize="small" />
      </Link>
    </InsetCard>
  )
}

/** Staff: weakest topic per class and subject this term, and active interventions with their measured change. */
function LearningCard() {
  const query = useQuery({ queryKey: ['learning-dashboard'], queryFn: () => api<LearningDashboard>('/api/v1/dashboard/learning') })
  const data = query.data
  return (
    <InsetCard>
      <CardTitle title={data?.schoolWide ? 'School-wide weakest topics' : 'Weakest topics in my classes'} />
      {query.isLoading && <Skeleton variant="rounded" height={80} />}
      {data && data.weakestTopics.length === 0 && <Typography variant="body2" color="text.secondary">No topic data yet this term.</Typography>}
      <Stack spacing={1}>
        {data?.weakestTopics.map((w) => (
          <Box key={`${w.schoolClassId}-${w.subjectId}`} component={RouterLink} to="/insights"
            sx={{ display: 'flex', justifyContent: 'space-between', gap: 1, textDecoration: 'none', color: 'inherit', p: 1, borderRadius: 2, bgcolor: colors.field, '&:hover': { bgcolor: colors.surfaceStrong } }}>
            <Box>
              <Typography variant="subtitle2">{w.topicName}</Typography>
              <Typography variant="caption" color="text.secondary">{w.className} · {w.subjectName} · {w.studentsBelowThreshold} of {w.studentsWithData} below {formatScore(data.threshold)}%</Typography>
            </Box>
            <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>{formatScore(w.averageMastery)}%</Typography>
          </Box>
        ))}
      </Stack>
      <Typography variant="subtitle2" sx={{ mt: 2, mb: 1 }}>Active interventions</Typography>
      {data && data.activeInterventions.length === 0 && <Typography variant="body2" color="text.secondary">None yet.</Typography>}
      <Stack spacing={1}>
        {data?.activeInterventions.map((i) => (
          <Box key={i.id} component={RouterLink} to={`/interventions/${i.id}`}
            sx={{ display: 'block', textDecoration: 'none', color: 'inherit', p: 1, borderRadius: 2, bgcolor: colors.field, '&:hover': { bgcolor: colors.surfaceStrong } }}>
            <Typography variant="subtitle2">{i.title}</Typography>
            <Typography variant="caption" color="text.secondary"><ChangeLine s={i} /></Typography>
          </Box>
        ))}
      </Stack>
    </InsetCard>
  )
}

function MyChildrenCards() {
  const children = useMyChildren()
  return (
    <Stack spacing={2}>
      {children.isLoading && <Skeleton variant="rounded" height={120} />}
      {children.data?.map((c) => <ChildCardView key={c.studentId} child={c} />)}
    </Stack>
  )
}

export function DashboardPage() {
  const { me, can } = useAuth()
  const summary = useQuery({ queryKey: ['dashboard'], queryFn: () => api<DashboardSummary>('/api/v1/dashboard/summary') })
  const firstName = (me?.fullName ?? '').split(/\s+/).find((p) => !/^(Mr|Mrs|Ms|Dr)\.?$/i.test(p)) ?? ''
  const today = new Date().toLocaleDateString(undefined, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })
  const data = summary.data
  const isAdmin = me?.role === 'SchoolAdmin'
  const isParent = me?.role === 'Parent'
  const isStaff = (me?.role === 'SchoolAdmin' || me?.role === 'Teacher') && can('insights.view')
  const studentLabel = me?.role === 'Parent' ? 'My children' : me?.role === 'Teacher' ? 'My students' : 'Students'

  const tiles: Tile[] = data
    ? [
        { key: 'students', label: studentLabel, value: data.counts.students, sub: 'this session', icon: <SchoolIcon />, to: can('students.view') ? '/students' : undefined },
        { key: 'classes', label: 'Classes', value: data.counts.classes, sub: 'in school', icon: <ClassIcon />, to: can('school.manage') ? '/classes' : undefined },
        { key: 'subjects', label: 'Subjects', value: data.counts.subjects, sub: 'offered', icon: <MenuBookIcon />, to: can('school.manage') ? '/subjects' : undefined },
        ...(data.counts.teachers !== null ? [{ key: 'teachers', label: 'Teachers', value: data.counts.teachers, sub: 'accounts', icon: <CoPresentIcon />, to: '/people' }] : []),
        ...(data.counts.parents !== null ? [{ key: 'parents', label: 'Parents', value: data.counts.parents, sub: 'accounts', icon: <FamilyRestroomIcon />, to: '/parent-links' }] : []),
        ...(data.counts.teacherAssignments !== null
          ? [{ key: 'assignments', label: isAdmin ? 'Assignments' : 'My subjects', value: data.counts.teacherAssignments, sub: 'class subjects', icon: <AssignmentIndIcon />, to: isAdmin ? '/teacher-assignments' : undefined }]
          : []),
      ]
    : []

  const statusLine = data?.currentSession
    ? `${data.currentSession.name}${data.currentTerm ? ` · ${data.currentTerm.name}` : ''}`
    : 'No current session set'

  return (
    <Box sx={{ display: 'grid', gap: 3, gridTemplateColumns: 'minmax(0, 1fr)', '@media (min-width: 1280px)': { gridTemplateColumns: 'minmax(0, 1fr) 320px' }, alignItems: 'start' }}>
      <Box>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={3} sx={{ justifyContent: 'space-between' }}>
          <Box>
            <Typography variant="h4" component="h1">
              {greeting()}, {firstName}
            </Typography>
            <Typography color="text.secondary" sx={{ mt: 0.5 }}>
              {today}
            </Typography>
            <Typography color="text.secondary">{statusLine}</Typography>
          </Box>
        </Stack>

        {summary.isLoading && <Skeleton variant="rounded" height={320} sx={{ mt: 3 }} />}
        {summary.error && (
          <Alert severity="error" sx={{ mt: 3 }}>
            {summary.error instanceof Error ? summary.error.message : 'Could not load the dashboard.'}
          </Alert>
        )}

        {data && (
          <>
            <StatRow tiles={tiles} />
            {can('scores.enter') ? <UploadResultsCard termId={data.currentTerm?.id ?? null} /> : <Box sx={{ mt: 3 }} />}
            {isParent && <ReleasedResultsCard showStudent />}
            <Box sx={{ ...rise(4), mt: 2, display: 'grid', gap: 2, gridTemplateColumns: { xs: 'minmax(0, 1fr)', md: 'repeat(2, minmax(0, 1fr))' } }}>
              <StudentsPerClassCard data={data.studentsPerClass} />
              {data.counts.teacherAssignments !== null ? (
                <AssignmentsPerSubjectCard data={data.assignmentsPerSubject} classes={data.counts.classes} />
              ) : (
                <InsetCard>
                  <CardTitle title="Reports" />
                  <Typography color="text.secondary">
                    Your child's learning report appears here once a teacher approves it. Published report cards are under My children's results.
                  </Typography>
                </InsetCard>
              )}
            </Box>
            {isParent && <Box sx={{ mt: 2 }}><MyChildrenCards /></Box>}
            {isStaff && <Box sx={{ mt: 2 }}><LearningCard /></Box>}
            <Box sx={{ mt: 2 }}>
              <RecentStudentsCard data={data.recentStudents} total={data.counts.students} canManage={can('students.manage')} />
            </Box>
          </>
        )}
      </Box>

      <Box sx={{ display: 'grid', gap: 2, gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 280px), 1fr))', alignItems: 'start', ...sideMotion }}>
        {data && <TermProgressCard summary={data} canManage={can('school.manage')} />}
        {can('ai.review') && <PendingAiReviewsCard />}
        <LatestNotificationsCard />
        {data?.setup && <SetupChecklistCard setup={data.setup} />}
      </Box>
    </Box>
  )
}
