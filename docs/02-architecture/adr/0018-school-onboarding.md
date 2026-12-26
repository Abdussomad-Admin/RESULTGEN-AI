# ADR-0018: A platform owner creates schools and invites their admins by a one-time link

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for real schools), implemented by Claude

## Context
Until now schools existed only through the demo seed. A real school needs a way in that involves no fictional data, no
password chosen by someone else for its admin, and no way for one school to reach another. The app cannot send email yet.

## Options considered
1. **Public sign-up for schools.** Easy to grow, but anyone could create schools, and there is no email to confirm who they are.
2. **The owner creates the admin with a first password.** Simple, but the owner then knows the password.
3. **The owner creates the school and gets a one-time link**; the admin chooses the password.

## Decision
Option 3.
- The **platform owner** account comes only from configuration (`PlatformOwner:Email`, `PlatformOwner:Password`), never from the
  demo seed. The shared demo password is refused, and an existing account is never promoted. A wrong value is logged and skipped.
- At every start, any owner account other than the configured one is locked and its sessions end.
- The owner belongs to no school. They see school names and counts, and every school page refuses them.
- A new school starts with CA 40 + Exam 60 and grades A to F. Its admin can change these.
- A link holds 32 random bytes, works **once** and for **72 hours**. Only its SHA-256 hash is stored. The secret sits after `#`,
  which browsers do not send, and is posted in the request body, so it stays out of server logs.
- A new link for the same email cancels the older one. For an existing admin of that school it sets a new password. It cannot
  touch an account of another school or another role.
- Account, membership and used link are saved together; two people using one link at once give one account.

## Consequences
- The owner must send the link privately. Whoever opens it first becomes the admin.
- The migration removes the platform right from every account and locks them: the demo seed used to create one with the shared password.
- An owner who forgets the password sets a new `PlatformOwner:Password` and restarts the app.
- Admins cannot yet reset a teacher's or parent's forgotten password. This needs email or a similar link, and is the next step.
