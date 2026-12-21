# Entity relationships

**Status:** Day 2, 21 December 2026. Describes the tables created by migration `InitialAcademicStructure`.
Topics, assessments and scores arrive on Day 3.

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
        jsonb Details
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

`AuditLogs` has an index on (SchoolId, OccurredAt) for "latest activity in my school".

## Notes
- A teacher is a user with the Teacher role in `SchoolMemberships`; there is no separate teachers table.
- Deleting a school is not supported (foreign keys use `Restrict`). Removing a student cascades to their
  enrolments and parent links.
- `PseudonymCode` is what AI prompts will use instead of names (FR-6.6).
