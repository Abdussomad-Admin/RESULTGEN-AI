# User Roles and Permissions (MVP)

**Status:** Approved for MVP, 21 December 2026

Endpoints check **permissions**, not role names. Roles are bundles of permissions. This lets us add
roles later (e.g. Principal, Form Teacher) without touching endpoint code.

**Scope** limits *which records* a permission applies to:
- **School**: anything in the user's own school
- **Assigned**: only the classes and subjects the teacher is assigned to
- **Linked**: only the parent's own children
- **Own**: only the signed-in student's own record

| Permission | SchoolAdmin | Teacher | Parent | Student |
|---|---|---|---|---|
| school.manage (sessions, terms, classes, subjects, grading) | School | n/a | n/a | n/a |
| students.manage | School | n/a | n/a | n/a |
| students.view | School | Assigned | Linked | n/a |
| teachers.manage (incl. assignments) | School | n/a | n/a | n/a |
| scores.enter / scores.import | School | Assigned | n/a | n/a |
| results.view | School | Assigned | Linked, published only | n/a |
| results.publish | School | n/a | n/a | n/a |
| reportcards.download | School | Assigned | Linked, published only | n/a |
| insights.view (mastery, gaps) | School | Assigned | Linked (approved parent report only) | n/a |
| ai.generate | School | Assigned | n/a | n/a |
| ai.review (approve, edit, reject) | School | Assigned | n/a | n/a |
| interventions.manage | School | Assigned | n/a | n/a |
| audit.view | School | n/a | n/a | n/a |
| self.view (own published results, topics, approved learning paths) | n/a | n/a | n/a | Own |

The **platform owner** ([ADR-0018](../02-architecture/adr/0018-school-onboarding.md)) belongs to no school and has none of the
permissions above. They create schools, issue admin links and see counts only. The account comes from configuration.

**Clarifications (Day 2 implementation):**
- Reference data (sessions, terms, classes, subjects) can be *read* by any member of the school; changing
  it needs `school.manage`.
- Parent links and parent accounts are managed with `students.manage`; teacher accounts and teacher
  assignments with `teachers.manage`. Both are SchoolAdmin-only, as in the table.
- The table is pinned by `tests/ResultGen.UnitTests/RolePermissionsTests.cs`.

**Rule:** the school a request acts on is taken from the signed-in user's membership on the server,
never from a value the browser sends without checking it.
