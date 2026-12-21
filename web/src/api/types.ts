export type SchoolRole = 'SchoolAdmin' | 'Teacher' | 'Parent'
export type PermissionScope = 'School' | 'Assigned' | 'Linked'
export type Gender = 'Female' | 'Male'
export type TermName = 'First' | 'Second' | 'Third'

export type Me = {
  userId: string
  email: string
  fullName: string
  school: { id: string; name: string } | null
  role: SchoolRole | null
  permissions: Record<string, PermissionScope>
}

export type Paged<T> = { items: T[]; page: number; pageSize: number; totalCount: number }

export type Term = {
  id: string
  academicSessionId: string
  name: TermName
  startDate: string | null
  endDate: string | null
  isCurrent: boolean
}

export type AcademicSession = {
  id: string
  name: string
  startDate: string
  endDate: string
  isCurrent: boolean
  terms: Term[]
}

export type SchoolClass = { id: string; name: string; level: string }
export type Subject = { id: string; name: string; code: string }

export type Student = {
  id: string
  admissionNumber: string
  firstName: string
  lastName: string
  gender: Gender
  dateOfBirth: string | null
  pseudonymCode: string
  currentClass: { id: string; name: string } | null
}

export type SchoolUser = { id: string; email: string; fullName: string; role: SchoolRole; isLockedOut: boolean }

export type TeacherAssignment = {
  id: string
  teacherUserId: string
  teacherName: string
  schoolClassId: string
  className: string
  subjectId: string
  subjectName: string
  academicSessionId: string
  sessionName: string
}

export type ParentLink = {
  id: string
  parentUserId: string
  parentName: string
  parentEmail: string
  studentId: string
  studentName: string
  admissionNumber: string
}

export type Period = { id: string; name: string; startDate: string | null; endDate: string | null }

export type DashboardSummary = {
  currentSession: Period | null
  currentTerm: Period | null
  termProgress: { daysElapsed: number; totalDays: number; percent: number } | null
  counts: {
    students: number
    classes: number
    subjects: number
    teachers: number | null
    parents: number | null
    teacherAssignments: number | null
  }
  studentsPerClass: { schoolClassId: string; className: string; students: number }[]
  assignmentsPerSubject: { subjectId: string; subjectName: string; assignments: number }[]
  recentStudents: { id: string; firstName: string; lastName: string; admissionNumber: string; className: string | null }[]
  setup: {
    hasCurrentSession: boolean
    termsInCurrentSession: number
    classes: number
    subjects: number
    studentsEnrolledPercent: number
    assignmentCoveragePercent: number
    parentLinkPercent: number
  } | null
}
