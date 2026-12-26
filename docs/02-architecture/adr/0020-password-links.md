# ADR-0020: A school admin resets a forgotten password with a one-time link

**Status:** Accepted
**Date:** 2026-12-26
**Deciders:** Abdulqayyum (asked for live use by real schools), implemented by Claude

## Context
The app cannot send email yet, so "forgot password" by email is not possible. Many parents and students may have no email they read.

## Options considered
1. **The admin types a new password for the person.** Simple, but the admin then knows it.
2. **Email or SMS reset.** The usual way, but it needs a paid provider and consent.
3. **A one-time link**, made by the school admin and sent by hand, for example on WhatsApp.

## Decision
Option 3, using the same table, page and rate limit as admin invites (ADR-0018).
- A link works **once**, for **24 hours**, for exactly one teacher, parent or student of the admin's own school. A new link replaces the older one.
- Only a hash is stored. The secret sits after `#` and is sent in the request body, so it stays out of server logs.
- An admin cannot reset another admin or the platform owner. The platform owner does that, so admins cannot take over each other.
- The account is checked again when the link is used: a removed login, or a person who became an admin, is refused.
- A new password changes the security stamp. Sessions opened with the old password end within 5 minutes.
- The activity log records who made a link and when it was used, never the link.
- With `Demo:SharedAccounts` on (the public demo) no link can be made, or one visitor could lock out the others.

## Consequences
- Whoever opens the link first can set the password, so it must be sent privately.
- An admin could open a link themselves and sign in as that person. The activity log shows the link and the reset, and the person
  notices because the old password no longer works. Email delivery would remove this risk.
- Teachers cannot make links, not even for their own students. Admins do it for now.
