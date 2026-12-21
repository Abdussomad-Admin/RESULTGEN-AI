# Architecture Decision Records (ADRs)

**What is an ADR?** A short document that records one important technical decision: the context,
the options considered, what we chose and the consequences. ADRs exist so that months later you
(or a hackathon judge) can see *why* the system is built the way it is, not just *how*.

Rules: one decision per file, numbered in order (`0001-...md`), never deleted. A changed decision
gets a new ADR that supersedes the old one.

| ADR | Decision | Status |
|---|---|---|
| 0000 | Template | n/a |
| [0001](0001-use-postgresql.md) | Use PostgreSQL as the relational database | Accepted |

Decisions waiting to become ADRs after approval of the discovery report:
modular monolith, authentication approach, multi-tenancy model, AI provider abstraction, background processing.
