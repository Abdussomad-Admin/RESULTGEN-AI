# Learning note 17: EF Core interceptors and audit logs

## What it is
An interceptor is code that EF Core calls at a fixed moment, for example **just before SaveChanges**. Think of the guard at a
school gate: teachers do not need to remember to sign visitors in, because everyone passes the gate.

## Why we use one for the activity log
Before, each service had to remember to write its own entry. One forgotten line means an invisible change. Now
`AuditSaveChangesInterceptor` looks at EF Core's change tracker, which knows every added, changed and removed record, and adds
the missing entries itself.

## Three choices worth remembering
1. **Names, not values.** The entry says "Changed: last name". It never says what the name was, and never shows a score.
   A log that copies personal data is a second place to leak it.
2. **Same transaction.** The entry is part of the same SaveChanges. If the change fails, the entry disappears too.
3. **Order matters.** The audit interceptor runs first and the tenant interceptor second, so the new entries also get their school.

A service still writes its own entry where it knows more ("results.published"). The interceptor then adds the field names to
that entry instead of writing a second one.

## What it cannot see
`ExecuteUpdate`, `ExecuteDelete` and plain SQL skip the change tracker, so they skip the log. Someone with direct access to the
database can also change the log itself.

## Where to look
`AuditSaveChangesInterceptor.cs`, `AuditLog.cs`, and `PlatformAndAuditTests.cs`.

## Try it yourself
Change two fields of a student in one save. How many entries do you expect, and what is in `ChangedFields`?
