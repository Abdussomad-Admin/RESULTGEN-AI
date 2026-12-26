# ADR-0019: Teachers release single tests, and people are told inside the app

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for easy uploads and result notifications), implemented by Claude

## Context
Students and parents saw nothing until an admin published the whole term. The owner wants them to be told as soon as any
test result is out, and to reach it with one click.

## Options considered
- **Release:** publish parts of the term result, or release one assessment separately from the term result.
- **Delivery:** email or SMS, live push with SignalR, or a list in the app that the browser asks for regularly.

## Decision
- An assessment can be **released** by a teacher assigned to that class and subject, or by an admin. The term result keeps its
  own publish step and snapshot (ADR-0007). A release shows one student's marks per topic: no position, average or other student.
- Notifications are rows in the database, one per person, about one source (assessment, result sheet, report, path or AI job)
  and one student. A unique index and a check before writing mean that nobody is told twice.
- They are saved in the same transaction as the event. Either both exist or neither does.
- The text never contains a score, only "is out" and a link. The page behind the link checks access again.
- Taking a release back, or unpublishing a term, removes its notifications. Releasing again announces it again.
- The browser asks for the unread count every 45 seconds while the tab is visible. No extra service is needed on the free tier.

## Consequences
- A notification can appear up to 45 seconds late, and only inside the app. Email and SMS need a paid provider and consent.
- Marks changed after a release are visible at once, without a new notification. The teacher can take the release back first.
- Only people with a login are told. A student without one is reached through a linked parent.
