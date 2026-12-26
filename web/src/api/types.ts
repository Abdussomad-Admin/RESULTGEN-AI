export type SchoolRole = 'SchoolAdmin' | 'Teacher' | 'Parent' | 'Student'
export type PermissionScope = 'School' | 'Assigned' | 'Linked' | 'Own'
export type Gender = 'Female' | 'Male'
export type TermName = 'First' | 'Second' | 'Third'

export type Me = {
  userId: string
  email: string
  fullName: string
  school: { id: string; name: string } | null
  role: SchoolRole | null
  permissions: Record<string, PermissionScope>
  isPlatformOwner: boolean
}

export type PlatformSchool = { id: string; name: string; createdAt: string; students: number; staff: number; admins: number; openInviteUntil: string | null }
export type InviteCreated = { schoolId: string; schoolName: string; email: string; token: string; expiresAt: string }
export type InviteInfo = { schoolName: string; fullName: string; email: string; isNewAccount: boolean }

export type AuditEntry = {
  id: string
  occurredAt: string
  userId: string | null
  userName: string | null
  action: string
  entityType: string
  entityId: string | null
  changedFields: string | null
  details: string | null
}
export type AuditOptions = { entityTypes: string[]; people: { id: string; name: string }[] }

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
  hasLogin: boolean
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
  questionCount: number
  releasedAt: string | null
  /** Locked, or part of term results that are already published. */
  isReadOnly: boolean
}

export type AppNotification = { id: string; type: string; title: string; message: string; link: string; createdAt: string; isRead: boolean }

export type StudentProgress = {
  studentId: string
  firstName: string
  threshold: number
  subjects: {
    subjectId: string
    subjectName: string
    terms: { termLabel: string; className: string; points: { title: string; date: string | null; kind: AssessmentKind; percent: number; topics: string[] }[] }[]
    repeated: { topic: string; percents: number[] }[]
  }[]
}

export type Scan = {
  id: string
  assessmentId: string
  assessmentName: string
  fileName: string
  contentType: string
  status: 'Reading' | 'NeedsReview' | 'Imported' | 'Discarded'
  problem: string | null
  columns: { sectionId: string; header: string; maxScore: number }[]
  students: { studentId: string; admissionNumber: string; name: string }[]
  rows: {
    rowNumber: number
    readAdmissionNumber: string
    readName: string
    studentId: string | null
    issue: string | null
    cells: { text: string; score: number | null; confidence: number; issue: string | null }[]
  }[]
}

export type ReleasedResult = {
  assessmentId: string
  studentId: string
  studentName: string
  className: string
  subjectName: string
  title: string
  termLabel: string
  date: string | null
  releasedAt: string
  maxScore: number
  total: number | null
  percent: number | null
  parts: { label: string; maxScore: number; score: number | null }[]
}

export type Section = { id: string; topicId: string | null; label: string; maxScore: number; order: number; topicName: string | null }

export type AssessmentDetail = { assessment: AssessmentSummary; sections: Section[] }

export type GridStudent = { studentId: string; admissionNumber: string; name: string; scores: (number | null)[] }

export type ScoreGrid = { assessment: AssessmentDetail; students: GridStudent[]; resultsPublished: boolean; byQuestion: boolean }

export type QuestionSet = {
  assessment: AssessmentSummary
  hasMarks: boolean
  canEdit: boolean
  whyNot: string | null
  questions: { id: string; number: number; maxMark: number; text: string | null; topicId: string | null; topicName: string | null; source: 'Manual' | 'AcceptedSuggestion' | null }[]
}

export type StudentImportRow = {
  rowNumber: number
  admissionNumber: string
  firstName: string
  lastName: string
  gender: Gender | null
  dateOfBirth: string | null
  className: string | null
  errors: string[]
}

export type StudentImportResult = {
  preview: { fileErrors: string[]; rows: StudentImportRow[]; errorCount: number; isValid: boolean }
  saved: boolean
  studentsAdded: number
}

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

// ---- Day 4: learning insights and AI ----

export type MasteryLevel = 'NoData' | 'Gap' | 'Developing' | 'Strength'

export type InsightOption = { schoolClassId: string; className: string; subjectId: string; subjectName: string; subjectCode: string }

export type StudentRef = { studentId: string; name: string; admissionNumber: string; percent: number | null; limitedEvidence: boolean }

export type TopicInsight = {
  topicId: string
  name: string
  averageMastery: number | null
  studentsWithData: number
  studentsBelowThreshold: number
  needingSupport: StudentRef[]
}

export type TopicCell = { topicId: string; percent: number | null; level: MasteryLevel; limitedEvidence: boolean; assessmentCount: number }

export type ClassInsights = {
  termId: string
  termLabel: string
  schoolClassId: string
  className: string
  subjectId: string
  subjectName: string
  threshold: number
  enoughData: boolean
  message: string | null
  assessmentCount: number
  topicsWeakestFirst: TopicInsight[]
  topicsInOrder: TopicInsight[]
  students: { studentId: string; name: string; admissionNumber: string; topics: TopicCell[] }[]
}

export type Evidence = { assessmentId: string; assessmentTitle: string; kind: AssessmentKind; date: string | null; score: number; maxScore: number; questionCount: number | null }

export type TopicMastery = {
  topicId: string
  name: string
  earned: number
  available: number
  percent: number | null
  assessmentCount: number
  level: MasteryLevel
  limitedEvidence: boolean
  evidence: Evidence[]
  questionCount: number
  confidence: 'Low' | 'Medium' | 'High'
}

export type StudentInsights = {
  studentId: string
  name: string
  admissionNumber: string
  schoolClassId: string
  className: string
  termId: string
  termLabel: string
  threshold: number
  subjects: { subjectId: string; subjectName: string; enoughData: boolean; message: string | null; topics: TopicMastery[] }[]
}

export type InsightSettings = { gapThreshold: number; strengthFrom: number }

export type AiStatus = { configured: boolean; model: string | null; message: string }

export type RecommendationStatus = 'Pending' | 'Approved' | 'Edited' | 'Rejected'

export type Grouping = 'whole-class' | 'small-group' | 'individual'
export type Confidence = 'low' | 'medium' | 'high'

export type InterventionItem = {
  title: string
  targetTopic: string
  targetStudents: string[]
  grouping: Grouping
  activities: string[]
  durationWeeks: number
  howToReassess: string
  rationale: string
  confidence: Confidence
}

export type InterventionPlan = { summary: string; interventions: InterventionItem[]; limitations: string }

export type InterventionEvidence = {
  className: string
  subject: string
  term: string
  thresholdPercent: number
  classSize: number
  topics: { topic: string; classAverageMastery: number | null; studentsWithData: number; studentsBelowThreshold: number }[]
  weakTopics: { topic: string; studentsBelowThreshold: { student: string; mastery: number; assessmentCount: number; limitedEvidence: boolean }[] }[]
}

export type RecommendationSummary = {
  id: string
  agent: string
  status: RecommendationStatus
  termId: string
  termLabel: string
  schoolClassId: string
  className: string
  subjectId: string
  subjectName: string
  summary: string
  interventionCount: number
  createdAt: string
  requestedBy: string | null
}

export type Recommendation = {
  info: RecommendationSummary
  promptVersion: string
  /** The model that answered. */
  model: string
  /** Set when the primary model was busy and this backup model answered. */
  fallbackFromModel: string | null
  plan: InterventionPlan
  editedPlan: InterventionPlan | null
  evidence: InterventionEvidence
  students: { code: string; studentId: string; name: string; admissionNumber: string }[]
  reviewedBy: string | null
  reviewedAt: string | null
  reviewNote: string | null
  canReview: boolean
}

// ---- Day 5: interventions, parent reports, learning dashboard ----

export type InterventionStatus = 'Planned' | 'Active' | 'Completed'
export type OutcomeCategory = 'Improved' | 'Same' | 'Declined' | 'NoReassessment' | 'NoBaseline'

export type InterventionSummary = {
  id: string
  title: string
  status: InterventionStatus
  termId: string
  termLabel: string
  schoolClassId: string
  className: string
  subjectId: string
  subjectName: string
  topicId: string
  topicName: string
  startDate: string
  endDate: string | null
  studentCount: number
  reassessed: number
  averageChange: number | null
  medianChange: number | null
  improved: number
  same: number
  declined: number
  notYetReassessed: number
  sourceRecommendationId: string | null
}

export type InterventionStudent = {
  studentId: string
  name: string
  admissionNumber: string
  baselinePercent: number | null
  baselineAssessmentCount: number
  latestPercent: number | null
  changePoints: number | null
  reassessmentCount: number
  category: OutcomeCategory
}

export type Intervention = {
  info: InterventionSummary
  description: string | null
  createdBy: string | null
  createdAt: string
  students: InterventionStudent[]
  caveats: string[]
  reassessments: { assessmentId: string; title: string; date: string | null; topicMaxScore: number; studentsScored: number }[]
}

export type ParentStrength = { subject: string; topic: string | null; explanation: string }
export type ParentArea = { subject: string; topic: string; explanation: string; evidence: string }
export type ParentReportContent = {
  headline: string
  strengths: ParentStrength[]
  areasToImprove: ParentArea[]
  homeSupport: string[]
  schoolSupport: string | null
  limitations: string
}

export type ParentInsightInput = {
  classLevel: string
  term: string
  subjects: { subject: string; total: number | null; grade: string | null }[]
  average: number | null
  strengths: { subject: string; topic: string; percent: number; assessmentCount: number }[]
  topicsToWorkOn: { subject: string; topic: string; percent: number; assessmentCount: number }[]
  schoolSupport: { subject: string; topic: string; whatTheSchoolIsDoing: string }[]
}

export type ParentReportSummary = {
  id: string
  status: RecommendationStatus
  termId: string
  termLabel: string
  studentId: string
  studentName: string
  className: string
  headline: string
  createdAt: string
  requestedBy: string | null
}

export type ParentReportDraft = {
  info: ParentReportSummary
  studentFirstName: string
  promptVersion: string
  model: string
  fallbackFromModel: string | null
  report: ParentReportContent
  editedReport: ParentReportContent | null
  evidence: ParentInsightInput
  reviewedBy: string | null
  reviewedAt: string | null
  reviewNote: string | null
  canReview: boolean
}

export type ParentReportView = { id: string; termLabel: string; childFirstName: string; approvedAt: string | null; report: ParentReportContent }

export type ChildCard = {
  studentId: string
  firstName: string
  fullName: string
  className: string | null
  latestTermLabel: string | null
  latestAverage: number | null
  report: ParentReportView | null
  activeSupport: { interventionId: string; subject: string; topic: string; title: string; startDate: string; endDate: string | null }[]
}

export type LearningDashboard = {
  schoolWide: boolean
  threshold: number
  weakestTopics: {
    termId: string; schoolClassId: string; className: string; subjectId: string; subjectName: string; topicId: string; topicName: string
    averageMastery: number; studentsBelowThreshold: number; studentsWithData: number
  }[]
  activeInterventions: InterventionSummary[]
  pendingInterventionPlans: number
  pendingParentReports: number
}

// ---- AI orchestration (ADR-0015) ----

export type WorkflowKind = 'ClassTermReview' | 'StudentLearningPath' | 'ParentUpdate' | 'TopicCheck'
export type RunStatus = 'Queued' | 'Running' | 'Succeeded' | 'PartlySucceeded' | 'Failed'
export type StepStatus = 'Waiting' | 'Running' | 'Succeeded' | 'Partial' | 'Skipped' | 'Failed'

export type OrchestrationRunSummary = {
  id: string
  workflow: WorkflowKind
  status: RunStatus
  termLabel: string
  className: string
  subjectName: string | null
  studentName: string | null
  requestedBy: string | null
  createdAt: string
  startedAt: string | null
  finishedAt: string | null
  stepCount: number
  stepsFinished: number
}

export type AnalysisReport = {
  summary: string
  points: { topic: string; observation: string; evidence: string; nextStep: string }[]
  limitations: string
}

export type AssessmentAdvice = {
  summary: string
  suggestions: { section: string; topic: string; reason: string }[]
  limitations: string
}

export type AssessmentCheck = {
  topics: string[]
  assessments: { assessment: string; title: string; sections: { section: string; topic: string | null; maxScore: number }[] }[]
  issues: string[]
}

export type ClassPerformance = {
  topicsWeakestFirst: {
    topic: string
    averagePercent: number
    medianPercent: number
    lowestPercent: number
    highestPercent: number
    studentsWithData: number
    studentsBelowThreshold: number
  }[]
}

export type GapDetection = {
  gaps: {
    topic: string
    classAveragePercent: number
    spread: string
    evidenceStrength: string
    students: { student: string; percent: number; assessmentCount: number; limitedEvidence: boolean }[]
  }[]
}

export type ProgressEvidence = {
  groups: {
    group: string
    topic: string
    students: number
    reassessed: number
    medianChangePoints: number | null
    improved: number
    aboutTheSame: number
    declined: number
  }[]
  caveats: string[]
}

export type OrchestrationStep = {
  key: string
  waitsFor: string[]
  status: StepStatus
  message: string | null
  startedAt: string | null
  finishedAt: string | null
  model: string | null
  fallbackFromModel: string | null
  promptVersion: string | null
  attempts: number | null
  modelLatencyMs: number | null
  inputTokens: number | null
  outputTokens: number | null
  evidence: unknown
  output: unknown
  resultKind: 'recommendation' | 'learning-path' | 'parent-report' | null
  resultId: string | null
}

export type OrchestrationRun = {
  info: OrchestrationRunSummary
  steps: OrchestrationStep[]
  students: { code: string; studentId: string; name: string; admissionNumber: string }[]
  mappedSections: string[]
}

export type PathWeek = {
  week: number
  topic: string
  difficulty: 'foundation' | 'building' | 'stretch'
  objective: string
  activities: string[]
  practiceQuestions: string[]
  resources: string[]
  target: string
}

export type LearningPathContent = { summary: string; weeks: PathWeek[]; limitations: string }

export type LearningPathSummary = {
  id: string
  status: RecommendationStatus
  termId: string
  termLabel: string
  studentId: string
  studentName: string
  className: string
  subjectId: string
  subjectName: string
  topics: string[]
  weeks: number
  startDate: string
  reassessmentDate: string
  createdAt: string
  itemsDone: number
  itemsTotal: number
}

export type LearningPath = {
  info: LearningPathSummary
  content: LearningPathContent
  evidence: {
    classLevel: string
    thresholdPercent: number
    gaps: { topic: string; percent: number; assessmentCount: number; limitedEvidence: boolean }[]
    strongTopics: string[]
  }
  promptVersion: string
  model: string
  fallbackFromModel: string | null
  reviewedBy: string | null
  reviewedAt: string | null
  reviewNote: string | null
  canReview: boolean
}

export type LearningPathView = {
  id: string
  childFirstName: string
  subjectName: string
  termLabel: string
  startDate: string
  reassessmentDate: string
  content: LearningPathContent
}

export type MyPath = {
  id: string
  subjectName: string
  termLabel: string
  startDate: string
  reassessmentDate: string
  summary: string
  weeks: {
    week: number
    topic: string
    difficulty: PathWeek['difficulty']
    objective: string
    target: string
    resources: string[]
    items: { id: string; kind: 'Activity' | 'PracticeQuestion'; text: string; done: boolean }[]
  }[]
  done: number
  total: number
}

export type MySubjectTopics = {
  subjectId: string
  subjectName: string
  topics: { topic: string; percent: number; level: MasteryLevel; limitedEvidence: boolean }[]
}

/** A student's own page: never a position or anyone else's data. */
export type MyLearning = {
  firstName: string
  className: string | null
  results: {
    termId: string
    termLabel: string
    className: string
    publishedAt: string | null
    average: number | null
    components: { code: string; name: string; maxScore: number }[]
    subjects: { subjectName: string; componentScores: (number | null)[]; total: number | null; grade: string | null; remark: string | null; isIncomplete: boolean }[]
  }[]
  topicsTermLabel: string | null
  subjects: MySubjectTopics[]
  paths: MyPath[]
}
