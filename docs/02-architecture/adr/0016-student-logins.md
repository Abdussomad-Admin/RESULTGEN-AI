# ADR-0016: Student logins that open only the student's own page

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for the feature), implemented by Claude

## Context
Students should see their own results, topics and approved learning paths. Most are children, so a mistake that shows one
student another student's data is the worst failure this feature can have.

## Options considered
1. **Reuse the staff and parent endpoints with a "student" filter.** Less code, but every endpoint, present and future, would need the filter.
2. **A separate `Own` scope with its own endpoints.** A little more code; nothing else opens for a student.

## Decision
Option 2. The Student role has one permission, `self.view`, with the scope `Own`. `GET /my-learning` takes no student id: the
record is found only through `Student.UserId`, so there is no id to change in the address. The page shows published terms
only, uses kind wording, and never shows a position or another person's figures. An admin creates and removes the login;
removing it keeps the student record.

## Consequences
- Every staff and parent endpoint refuses a student. Tests check this.
- A student cannot reset a password alone. An admin removes the login and creates a new one. There is no email yet.
- Schools must check their own rules on consent before giving logins to children.
