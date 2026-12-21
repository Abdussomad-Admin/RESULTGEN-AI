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

// ---- Day 3: assessments, grading and results ----

export type Topic = { id: string; subjectId: string; name: string; order: number; inUse: boolean }

export type AssessmentComponent = { id: string; code: string; name: string; maxScore: number; order: number; inUse: boolean }

export type GradeBand = { minScore: number; grade: string; remark: string }

export type GradingScheme = { id: string; name: string; type: string; isDefault: boolean; bands: GradeBand[] }

export type AssessmentKind = 'TermComponent' | 'Diagnostic'
export type AssessmentStatus = 'Open' | 'Locked'

export type AssessmentSummary = {
  id: string
  termId: string
  termName: string
  schoolClassId: string
  className: string
  subjectId: string
  subjectName: string
  componentId: string | null
  componentCode: string | null
  kind: AssessmentKind
  title: string
  date: string | null
  maxScore: number
  status: AssessmentStatus
  sectionCount: number
  scoreCount: number
}

export type Section = { id: string; topicId: string | null; label: string; maxScore: number; order: number }

export type AssessmentDetail = { assessment: AssessmentSummary; sections: Section[] }

export type GridStudent = { studentId: string; admissionNumber: string; name: string; scores: (number | null)[] }

export type ScoreGrid = { assessment: AssessmentDetail; students: GridStudent[]; resultsPublished: boolean }

export type CsvRow = {
  rowNumber: number
  admissionNumber: string
  studentId: string | null
  studentName: string | null
  scores: (number | null)[]
  errors: string[]
}

export type ImportResult = {
  sectionHeaders: string[]
  preview: { columns: string[]; fileErrors: string[]; rows: CsvRow[]; errorCount: number; isValid: boolean }
  saved: boolean
  scoresSaved: number
  scoresCleared: number
}

export type ResultSheetStatus = 'Draft' | 'Published'

export type SubjectResult = {
  subjectId: string
  componentScores: (number | null)[]
  total: number | null
  grade: string | null
  remark: string | null
  isIncomplete: boolean
  position: number | null
  rankedCount: number
}

export type BroadsheetRow = {
  studentId: string
  admissionNumber: string
  name: string
  subjects: SubjectResult[]
  subjectsCompleted: number
  subjectsIncomplete: number
  grandTotal: number
  average: number | null
  position: number | null
}

export type Broadsheet = {
  termId: string
  sessionName: string
  termName: string
  schoolClassId: string
  className: string
  status: ResultSheetStatus
  publishedAt: string | null
  components: { code: string; name: string; maxScore: number }[]
  subjects: { id: string; name: string; code: string }[]
  gradingKey: GradeBand[]
  classSize: number
  rankedCount: number
  students: BroadsheetRow[]
}

export type ResultSheetSummary = { schoolClassId: string; className: string; status: ResultSheetStatus; publishedAt: string | null }

export type ChildResults = {
  studentId: string
  admissionNumber: string
  name: string
  results: {
    termId: string
    sessionName: string
    termName: string
    schoolClassId: string
    className: string
    publishedAt: string | null
    average: number | null
    position: number | null
    rankedCount: number
  }[]
}
