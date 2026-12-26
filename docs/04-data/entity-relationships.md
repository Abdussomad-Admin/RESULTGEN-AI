# Entity relationships

**Status:** Day 4, 21 December 2026. Describes the tables created by migrations `InitialAcademicStructure`
(Day 2), `AssessmentsAndResults` (Day 3) and `AnalyticsAndAI` (Day 4); see the sections below.

Every school-owned table has `SchoolId` and is filtered to the signed-in user's school
([ADR-0003](../02-architecture/adr/0003-shared-schema-multi-tenancy.md)). Ids are version 7 GUIDs.
Identity's own tables (`AspNetUsers` and the claims, logins, roles and tokens tables) are omitted below
except `AspNetUsers`.

```mermaid
erDiagram
    Schools ||--o{ SchoolMemberships : has
    AspNetUsers ||--o{ SchoolMemberships : "belongs via"
    Schools ||--o{ AcademicSessions : has
    AcademicSessions ||--o{ Terms : "split into"
    Schools ||--o{ SchoolClasses : has
    Schools ||--o{ Subjects : has
    Schools ||--o{ Students : has
    Students ||--o{ Enrollments : "enrolled by"
    SchoolClasses ||--o{ Enrollments : contains
    AcademicSessions ||--o{ Enrollments : "for"
    AspNetUsers ||--o{ TeacherAssignments : "teaches (Teacher)"
    SchoolClasses ||--o{ TeacherAssignments : ""
    Subjects ||--o{ TeacherAssignments : ""
    AcademicSessions ||--o{ TeacherAssignments : "for"
    AspNetUsers ||--o{ ParentStudentLinks : "parent of"
    Students ||--o{ ParentStudentLinks : ""
    Schools ||--o{ AuditLogs : records
    Schools ||--o{ SchoolInvites : "admin links"

    Schools {
        uuid Id PK
        varchar Name
        varchar Slug UK
        timestamptz CreatedAt
    }
    AspNetUsers {
        uuid Id PK
        varchar Email
        varchar FullName
        bool IsPlatformAdmin
        int AccessFailedCount
        timestamptz LockoutEnd
    }
    SchoolMemberships {
        uuid Id PK
        uuid SchoolId FK
        uuid UserId FK
        varchar Role "SchoolAdmin | Teacher | Parent"
        timestamptz CreatedAt
    }
    AcademicSessions {
        uuid Id PK
        uuid SchoolId FK
        varchar Name "2026/2027"
        date StartDate
        date EndDate
        bool IsCurrent
    }
    Terms {
        uuid Id PK
        uuid SchoolId FK
        uuid AcademicSessionId FK
        varchar Name "First | Second | Third"
        date StartDate
        date EndDate
        bool IsCurrent
    }
    SchoolClasses {
        uuid Id PK
        uuid SchoolId FK
        varchar Name "JSS 2A"
        varchar Level "JSS 2"
    }
    Subjects {
        uuid Id PK
        uuid SchoolId FK
        varchar Name
        varchar Code
    }
    Students {
        uuid Id PK
        uuid SchoolId FK
        varchar AdmissionNumber
        varchar FirstName
        varchar LastName
        varchar Gender
        date DateOfBirth
        varchar PseudonymCode "S-104"
    }
    Enrollments {
        uuid Id PK
        uuid SchoolId FK
        uuid StudentId FK
        uuid SchoolClassId FK
        uuid AcademicSessionId FK
    }
    TeacherAssignments {
        uuid Id PK
        uuid SchoolId FK
        uuid TeacherUserId FK
        uuid SchoolClassId FK
        uuid SubjectId FK
        uuid AcademicSessionId FK
    }
    ParentStudentLinks {
        uuid Id PK
        uuid SchoolId FK
        uuid ParentUserId FK
        uuid StudentId FK
    }
    AuditLogs {
        uuid Id PK
        uuid SchoolId FK
        uuid UserId
        varchar Action
        varchar EntityType
        uuid EntityId
        timestamptz OccurredAt
        varchar ChangedFields "names only, never values"
        jsonb Details
    }
    SchoolInvites {
        uuid Id PK
        uuid SchoolId FK
        varchar Email
        varchar FullName
        varchar TokenHash UK
        timestamptz ExpiresAt
        timestamptz UsedAt
        timestamptz RevokedAt
    }
```

## Unique rules (enforced by unique indexes)
| Table | Unique on | Business rule |
|---|---|---|
| Schools | Slug | One URL key per school |
| SchoolMemberships | (SchoolId, UserId) | A user has one role per school |
| AcademicSessions | (SchoolId, Name) | One "2026/2027" per school |
| Terms | (AcademicSessionId, Name) | Each term once per session |
| SchoolClasses | (SchoolId, Name) | Class names unique per school |
| Subjects | (SchoolId, Code) | Subject codes unique per school |
| Students | (SchoolId, AdmissionNumber), (SchoolId, PseudonymCode) | Admission numbers and AI codes unique per school |
| Enrollments | (StudentId, AcademicSessionId) | One class per student per session |
| TeacherAssignments | (TeacherUserId, SchoolClassId, SubjectId, AcademicSessionId) | No duplicate assignments |
| ParentStudentLinks | (ParentUserId, StudentId) | No duplicate links |

`Notifications` (26 December): SchoolId, RecipientUserId, Type, Title, Message, Link, SourceId, StudentId, CreatedAt, ReadAt. Unique on
(RecipientUserId, SourceId, StudentId), so nobody is told twice (ADR-0019). `Assessments` has ReleasedAt and ReleasedByUserId.

`AuditLogs` has an index on (SchoolId, OccurredAt) for "latest activity in my school".

## Day 3: assessments, grading and results

Every table below also has `SchoolId` (school filter, ADR-0003); it is left out of the diagram for space.
Scores and maxima are `numeric(5,2)`: exact decimals (learning note 06).

```mermaid
erDiagram
    Subjects ||--o{ Topics : "split into"
    Terms ||--o{ Assessments : "in"
    SchoolClasses ||--o{ Assessments : "for"
    Subjects ||--o{ Assessments : "of"
    AssessmentComponents ||--o{ Assessments : "counts as (CA, Exam)"
    Assessments ||--|{ AssessmentSections : "made of"
    Topics |o--o{ AssessmentSections : "tests"
    AssessmentSections ||--o{ SectionScores : "scored in"
    Students ||--o{ SectionScores : "earns"
    GradingSchemes ||--|{ GradeBands : "has"
    Terms ||--o{ ResultSheets : "for"
    SchoolClasses ||--o{ ResultSheets : "of"
    ResultSheets ||--o{ StudentTermSummaries : "snapshot"
    ResultSheets ||--o{ StudentSubjectResults : "snapshot"
    Students ||--o{ StudentTermSummaries : "ranked in"

    Topics {
        uuid Id PK
        uuid SubjectId FK
        varchar Name
        int Order
    }
    AssessmentComponents {
        uuid Id PK
        varchar Code "CA, EXAM"
        varchar Name
        numeric MaxScore "sum = 100"
        int Order
    }
    Assessments {
        uuid Id PK
        uuid TermId FK
        uuid SchoolClassId FK
        uuid SubjectId FK
        uuid ComponentId FK "null for Diagnostic"
        varchar Kind "TermComponent or Diagnostic"
        varchar Title
        date Date
        numeric MaxScore
        varchar Status "Open or Locked"
    }
    AssessmentSections {
        uuid Id PK
        uuid AssessmentId FK
        uuid TopicId FK "optional"
        numeric MaxScore "sum = assessment max"
        int Order
    }
    SectionScores {
        uuid Id PK
        uuid SectionId FK
        uuid StudentId FK
        numeric Score "no row = absent"
    }
    GradingSchemes {
        uuid Id PK
        varchar Name
        varchar Type
        bool IsDefault
    }
    GradeBands {
        uuid Id PK
        uuid GradingSchemeId FK
        numeric MinScore
        varchar Grade
        varchar Remark
    }
    ResultSheets {
        uuid Id PK
        uuid TermId FK
        uuid SchoolClassId FK
        varchar Status "Draft or Published"
        timestamptz PublishedAt
        uuid PublishedByUserId
        jsonb ComponentsJson
        jsonb SubjectsJson
        jsonb GradingKeyJson
        int RankedCount
    }
    StudentSubjectResults {
        uuid Id PK
        uuid ResultSheetId FK
        uuid StudentId FK
        uuid SubjectId FK
        jsonb ComponentScoresJson
        numeric Total
        varchar Grade
        bool IsIncomplete
        int Position
    }
    StudentTermSummaries {
        uuid Id PK
        uuid ResultSheetId FK
        uuid StudentId FK
        numeric GrandTotal
        numeric Average
        int Position
    }
```

| Table | Unique on | Business rule |
|---|---|---|
| Topics | (SubjectId, Name) | A topic name once per subject |
| AssessmentComponents | (SchoolId, Code) | One CA, one EXAM per school |
| Assessments | (TermId, SchoolClassId, SubjectId, ComponentId) where Kind = TermComponent | One CA and one Exam per term, class and subject; Diagnostic checks are unlimited |
| AssessmentSections | (AssessmentId, Order) | Sections in a fixed order |
| SectionScores | (SectionId, StudentId) | One score per student per section; check constraint Score >= 0 |
| GradingSchemes | (SchoolId, Name); (SchoolId) where IsDefault | One default scheme per school |
| GradeBands | (GradingSchemeId, MinScore) | No two bands start at the same score |
| ResultSheets | (TermId, SchoolClassId) | One result sheet per class per term |
| StudentSubjectResults | (ResultSheetId, StudentId, SubjectId) | One frozen line per subject |
| StudentTermSummaries | (ResultSheetId, StudentId) | One frozen summary per student |

Snapshot rows are written only when results are published and deleted when they are unpublished (ADR-0007).

## Day 4: learning analytics and AI

Migration `AnalyticsAndAI` adds one column and two tables. Topic mastery itself is **not stored**: it is computed
from `SectionScores` on request, so it can never be out of date.

- `Schools.GapThreshold` numeric(5,2), default 50: mastery below this is a learning gap (FR-5.2).

```mermaid
erDiagram
    Schools ||--o{ AIRecommendations : has
    Terms ||--o{ AIRecommendations : "for"
    SchoolClasses ||--o{ AIRecommendations : "for"
    Subjects ||--o{ AIRecommendations : "for"
    AIRecommendations |o--o{ AIExecutions : "produced by"

    AIRecommendations {
        uuid Id PK
        uuid SchoolId FK
        varchar Agent "teacher-intervention"
        varchar PromptVersion "teacher-intervention.v1"
        varchar Model
        uuid TermId FK
        uuid SchoolClassId FK
        uuid SubjectId FK
        varchar Status "Pending, Approved, Edited, Rejected"
        jsonb OutputJson "the model's validated plan"
        jsonb EditedJson "the reviewer's version"
        jsonb EvidenceJson "pseudonymised input the model saw"
        uuid RequestedByUserId
        timestamptz CreatedAt
        uuid ReviewedByUserId
        timestamptz ReviewedAt
        varchar ReviewNote
    }
    AIExecutions {
        uuid Id PK
        uuid SchoolId FK
        varchar Agent
        varchar PromptVersion
        varchar Model
        bigint InputTokens
        bigint OutputTokens
        int LatencyMs
        int Attempts
        varchar Status "Succeeded, InvalidOutput, Timeout, Error"
        varchar Error
        uuid RequestedByUserId
        timestamptz CreatedAt
        uuid RecommendationId FK "null when the call failed"
    }
```

| Table | Index | Purpose |
|---|---|---|
| AIRecommendations | (SchoolId, Status, CreatedAt) | "Pending AI reviews" for a school, newest first |
| AIRecommendations | (TermId, SchoolClassId, SubjectId) | Recommendations for one class and subject |
| AIExecutions | (SchoolId, CreatedAt) | Cost and latency monitoring per school |

Both tables are school-owned (`ITenantOwned`) and filtered like every other. `AIExecutions` never stores prompt
text or student names (ADR-0009, multi-agent architecture).

## Day 5: parent reports and intervention tracking

Migration `ParentReportsAndInterventions`. All three tables are school-owned (`ITenantOwned`) and filtered like
every other. `AIExecutions` gains `ParentReportId` (null for teacher-agent calls and failed calls).

```mermaid
erDiagram
    Terms ||--o{ Interventions : "during"
    SchoolClasses ||--o{ Interventions : "for"
    Subjects ||--o{ Interventions : "in"
    Topics ||--o{ Interventions : "on"
    AIRecommendations |o--o{ Interventions : "created from (SetNull)"
    Interventions ||--o{ InterventionStudents : "includes (cascade)"
    Students ||--o{ InterventionStudents : "is in"
    Students ||--o{ ParentReports : "about"
    Terms ||--o{ ParentReports : "for"
    ParentReports |o--o{ AIExecutions : "logged by (SetNull)"

    Interventions {
        uuid Id PK
        uuid SchoolId FK
        uuid TermId FK
        uuid SchoolClassId FK
        uuid SubjectId FK
        uuid TopicId FK
        varchar Title
        varchar Description
        date StartDate
        date EndDate
        varchar Status "Planned, Active, Completed"
        uuid SourceRecommendationId FK "null for manual"
        uuid CreatedByUserId
        timestamptz CreatedAt
    }
    InterventionStudents {
        uuid Id PK
        uuid SchoolId FK
        uuid InterventionId FK
        uuid StudentId FK
        numeric BaselinePercent "5,1; frozen at creation"
        int BaselineAssessmentCount
    }
    ParentReports {
        uuid Id PK
        uuid SchoolId FK
        uuid TermId FK
        uuid StudentId FK
        uuid SchoolClassId FK
        varchar PromptVersion
        varchar Model
        varchar FallbackFromModel
        varchar Status "Pending, Approved, Edited, Rejected"
        jsonb OutputJson
        jsonb EditedJson
        jsonb EvidenceJson "the anonymous input the AI saw"
        uuid RequestedByUserId
        timestamptz CreatedAt
        uuid ReviewedByUserId
        timestamptz ReviewedAt
        varchar ReviewNote
    }
```

| Table | Index | Purpose |
|---|---|---|
| Interventions | (SchoolId, Status, StartDate) | Active interventions for the dashboard |
| Interventions | (TermId, SchoolClassId, SubjectId) | Interventions for one class and subject |
| Interventions | (SourceRecommendationId) | "Already created from this plan?" (409) |
| InterventionStudents | (InterventionId, StudentId) unique | A student is in an intervention once |
| InterventionStudents | (StudentId) | Support shown on a child's card and parent report |
| ParentReports | (SchoolId, Status, CreatedAt) | Pending parent reports for review, newest first |
| ParentReports | (StudentId, TermId) | Latest approved report for a child |

There is no table for reassessment scores: a reassessment is an ordinary Diagnostic `Assessment` with one topic
section, so its scores live in `AssessmentScores` and never count toward term results. Measured change is computed
when read (ADR-0012), so it can never drift from the scores.

## AI orchestration and learning paths
Migration `AiOrchestrationAndLearningPaths`. All four tables are school-owned and filtered like every other.

```mermaid
erDiagram
    OrchestrationRuns ||--|{ OrchestrationSteps : "has"
    LearningPaths ||--|{ LearningPathActivities : "one per week"
    Students ||--o{ LearningPaths : "for"
    Subjects ||--o{ LearningPaths : "in"
    Terms ||--o{ LearningPaths : "during"
```

The background job points to its run through `AiJobs.ResultId` (no foreign key, as for the other job kinds).
An `OrchestrationStep` keeps its status, times, model, tokens, computed evidence and validated output. A `LearningPath` is
Pending, Approved, Edited or Rejected; parents can read only the approved or edited ones of their own children.

## Scanned score sheets
`ScannedSheets` (migration `ScannedSheets`): SchoolId, AssessmentId, uploader, file name and type, the file, the AI's reading as JSON, and a status
(Reading, NeedsReview, Imported, Discarded). The file and the reading are emptied when the sheet is imported or discarded.
`SchoolInvites.UserId` (migration `PasswordLinks`) marks a link that resets an existing account's password.

## Notes
- A teacher is a user with the Teacher role in `SchoolMemberships`; there is no separate teachers table.
- Deleting a school is not supported (foreign keys use `Restrict`). Removing a student cascades to their
  enrolments and parent links.
- `PseudonymCode` is what AI prompts will use instead of names (FR-6.6).
