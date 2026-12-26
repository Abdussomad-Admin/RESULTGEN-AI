# Security and privacy

**Status:** Describes what is built and checked on 24 December 2026, updated on 26 December for school setup and the activity log. ResultGen AI holds **fictional data only**. It has
not had an outside security review or a penetration test and is not ready for a real school (see "Before real data").

## What protects the data today

| Risk | Protection | How it is checked |
|---|---|---|
| One school sees another's data | Every school-owned table has a `SchoolId`; EF Core query filters limit every read to the signed-in user's school; a save guard blocks cross-school writes. The school comes from the server-issued cookie, never from the URL or body. | Tenant tests, plus a sweep that calls the `/api/v1` endpoints as Riverside's admin with Greenfield's ids and expects 400, 403 or 404 |
| A user sees too much inside a school | Endpoints check permissions; teachers are limited to assigned classes and subjects, parents to their own children and published or approved content | Unit tests pin the permission table; integration tests cover each role |
| Stolen or guessed passwords | ASP.NET Core Identity hashing, 10-character minimum, lockout for 15 minutes after 5 failures, 10 sign-in requests a minute per address, no public sign-up | Integration tests |
| Cookie theft and cross-site requests | Cookie is HttpOnly, Secure and SameSite=Strict, 8-hour sliding expiry | Code review |
| Browser attacks | `Content-Security-Policy` (nothing may load or frame the API), `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`; HTTPS redirect and HSTS outside Development | Header test, including error responses |
| Undetected changes | Activity log written with every save of key records (scores, results, accounts, roles, students, AI decisions, plans, reports, interventions), even if a service forgets it. It names changed fields and never stores scores, names or notes. Admins only | Integration tests, including that values are absent and other roles are refused |
| Someone else opens a new school | Only the platform owner, whose account comes from configuration, can create schools. Admin links work once, for 72 hours, and only their hash is stored ([ADR-0018](../02-architecture/adr/0018-school-onboarding.md)) | Tests for used, replaced, expired and simultaneous use, and for the shared demo password being refused |
| Secrets in the repository | Database password, AI key and demo password live in .NET user-secrets | Scan below |

Sweep detail: list and create endpoints that take no ids are skipped, because they act only on the caller's own school.
The full list of skipped endpoints is in `TenantSweepTests.cs`.

## AI and privacy
- The Teacher Intervention agent receives class name, subject, term, topic percentages and codes such as `S-104`.
  The Parent Insight agent receives only the level ("JSS 2"), results, topics and approved school support.
- Except for a picture of a score sheet (see below), no names, admission numbers, dates of birth or school name are sent. Integration tests check the captured prompts.
- Codes are **pseudonyms, not anonymity**: ResultGen can link them back, and results plus a class name could identify
  a child to someone who knows the class.
- Every output is validated and stays Pending until a member of staff approves it. Parents never see drafts.
- `AIExecution` logs model, tokens, time and status, not the prompt. The evidence and output of a saved plan or report
  are stored in the school's own data.

## Checks run on 24 December 2026
| Check | Result |
|---|---|
| `dotnet list package --vulnerable --include-transitive` | No known vulnerable packages in any of the 5 projects |
| `npm audit` | 0 vulnerabilities |
| Secret scan of tracked files and full git history (Google, GitHub and `sk-` keys, private keys) | No matches |
| Password-like text in tracked files | Reviewed: test-only passwords, placeholders and field names; no real password |

The secret scan used search patterns, not a dedicated scanner, so it can miss unusual formats. Package checks only
know published vulnerabilities on the day they run.

## Known gaps
- Photos of score sheets show names and are sent to Google (ADR-0021). The feature is off outside demo installations.
- No multi-factor sign-in, and no email delivery, so no self-service password reset. A school admin can get a
  new link from the platform owner, and gives teachers, parents and students a one-time link (ADR-0020). Whoever opens it first sets the password.
- Activity log entries made before 26 December may hold an email, an admission number or a review note. Changes made directly in
  the database are not logged.
- The security headers cover the API. The web host must set its own CSP when the site is deployed.
- `AllowedHosts` is `*`; set it to the real domain in production.
- Rate limits are per API instance and in memory.
- No data export, deletion or retention feature, and no tested backup and restore.
- Isolation is enforced in the application. PostgreSQL row-level security would add a second barrier.
- No production monitoring or alerting.

## Before real data (Nigeria Data Protection Act 2023)
This is a working checklist, not legal advice. A qualified adviser should confirm it.
1. Agree who is the data controller (likely the school) and processor (likely ResultGen), in a written contract.
2. Establish the lawful basis for children's data, including parental consent where it is needed.
3. Do a data protection impact assessment and check whether registration with the Commission applies.
4. Review the AI provider: terms, data use, location and cross-border transfer. **Do not use a free AI tier with real
   student data**; its terms can allow the provider to use the content.
5. Write a privacy notice parents can understand; support access, correction and deletion requests.
6. Set retention periods, a breach response plan and tested, encrypted backups.
7. Close the gaps above and get an independent security test.
