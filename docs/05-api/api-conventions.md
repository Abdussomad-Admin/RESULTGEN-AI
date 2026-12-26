# API conventions

A JSON API under `/api/v1`. In development the full list of endpoints, generated from the code, is at `/scalar` and
`/openapi/v1.json`. It is switched off elsewhere.

| Topic | Rule |
|---|---|
| Sign-in | `POST /api/auth/login?useCookies=true` sets the cookie `rg.auth`: HttpOnly, Secure, SameSite=Strict, 8 hours |
| School and role | Always from the signed-in account, never from the address or the body |
| Permissions | Each endpoint names one, for example `scores.enter`. A scope then limits it to the school, the teacher's classes or the parent's children |
| Lists | Long lists use `?page=1&pageSize=25` (at most 100) and return `items`, `page`, `pageSize`, `totalCount` |
| Enums and dates | Enums as text, dates as `2026-12-26`, times in UTC |
| Slow work | AI requests answer 202 at once. The page then asks for the job or the sheet until it is ready |
| Files | Up to 5 MB, checked by content and not only by name |

Errors use ProblemDetails (RFC 9457):

| Status | Meaning |
|---|---|
| 400 | Invalid input, with messages per field |
| 401 / 403 | Not signed in / not allowed |
| 404 | Not found. Another school's record gives this too, so its existence is not revealed |
| 409 | Not possible in the present state, for example changing a published result |
| 422 | An imported file has errors. Nothing was saved |
| 429 | Too many requests |
| 502 / 503 | The AI gave no usable answer / AI is not set up |

An integration test calls the endpoints that take an id as a user of another school, and another calls every endpoint as a student.

**Still thin:** there is no public client, no API keys for other systems, and no written rule yet for retiring a version.
