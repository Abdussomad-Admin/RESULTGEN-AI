# ResultGen AI: Phase 0 Discovery Report (Greenfield Start)

**Date:** 21 December 2026
**Status:** Approved by Abdulqayyum on 21 December 2026 (v2, with hackathon MVP)
**Author:** Claude (architect and mentor), with Abdulqayyum

> No code will be written until this report is approved. Every technology named below is a
> **recommendation**, not a final decision. Final decisions get recorded as Architecture Decision
> Records (ADRs) in `docs/02-architecture/adr/` once you approve them.

---

## How to read this report

The master prompt asked for a 12-point discovery report of an existing repository. We confirmed
that **no ResultGen codebase exists yet**, so this report adapts each point to a greenfield start:
instead of "what the code does", each section says "what exists (nothing), what we propose, and
why". Every section is tagged with one of the four labels you asked for:

| Label | Meaning |
|---|---|
| **EXISTS** | Already built and working |
| **INCOMPLETE** | Started but not finished |
| **IMPROVE** | Exists but needs work |
| **NEW** | Must be built from scratch |

Since nothing exists, almost everything is **NEW**. That is honest, and it is also an advantage:
we can design multi-tenancy, security and AI contracts in from day one instead of retrofitting them.

---

## 0. Update after Abdulqayyum's answers (21 December 2026)

These answers change the plan, so they come first.

| Question | Answer | What it changes |
|---|---|---|
| Older ResultGen? | No | Everything is NEW. Nothing needs to be preserved. |
| Deadline | **ForgeHacks: 27 December 2026, 12:00 PM US Eastern (6:00 PM in Nigeria).** About 6 days. The product will also be used in later hackathons and in real schools. | The MVP must shrink to what one developer can build *and test* in 6 days. Real-school use means security and privacy stay in the design, even where the hackathon build is simpler. |
| Grading | First: configurable school grading (CA 40 + Exam 60 = 100, school-defined bands and remarks). Second: WAEC A1 to F9 as a *separate* configuration, never mixed with term results. | The `GradeConfiguration` design must support weights and bands per school from day one. WAEC comes after the hackathon. |
| PC | 8 GB RAM (about 90% already used), Intel UHD 620 integrated graphics | **Local Gemma is not realistic.** Use Gemma through a hosted API behind `IChatClient`. **Avoid Docker Desktop** for now (it needs several GB of RAM). Install PostgreSQL natively, or use a free hosted PostgreSQL. |
| Experience | Comfortable with C#, React and SQL | Explanations focus on the *new* concepts (multi-tenancy, EF query filters, AI contracts, orchestration) rather than language basics. |

### Revised AI hosting
- **Primary:** Gemma 4 through the **Gemini API** (Google AI Studio). It offers `gemma-4-26b-a4b-it`
  and `gemma-4-31b-it`, with structured output support. It's called through the same `IChatClient`
  abstraction, so we can switch providers later without rewriting the agents.
- **Privacy rule for the hackathon:** only **synthetic demo data** ever goes to the API. Free tiers of
  hosted AI services may use inputs to improve their products, so we must check the provider's data
  terms (and use a paid or no-training tier) before any real school's data is processed.
- Real schools later: pseudonymise students before any AI call (send "Student S-104", never names).

### Revised development environment (8 GB RAM)
- **PostgreSQL** installed natively on Windows (uses far less memory than Docker Desktop).
- **Integration tests** run against a separate local test database instead of Testcontainers,
  because Testcontainers needs Docker.
- **VS Code** (lighter) is enough; full Visual Studio is optional.
- Close heavy apps while building. A RAM upgrade would help: your PC uses 1 of 2 memory slots.

### Hackathon MVP (6 days). What is IN
1. Multi-school tenancy (`SchoolId` + EF Core global query filters) + sign-in (ASP.NET Core Identity, cookies) + 3 roles: School Admin, Teacher, Parent
2. Academic setup: school, session, term, class, subject, students, teacher assignments (simple forms + seeded demo data)
3. Assessments: CA (40) + Exam (60) components, **with topic-level scores** (needed for gap detection)
4. CSV import of scores, with row-level validation errors
5. Configurable grade bands + deterministic totals, averages, grades, positions, **fully unit-tested**
6. PDF report card
7. Learning Analytics engine: topic mastery + learning gaps, each with its evidence
8. AI foundation: `IChatClient` to Gemma, versioned prompts, JSON schema validation, AI execution log, timeout and retry
9. **Teacher Intervention agent** (class and student recommendations), with approve, edit and reject
10. **Parent Insight agent** (accessible report), released only after teacher approval
11. Intervention loop: record an intervention, enter a reassessment, show before/after with honest caveats
12. Tests: calculations, tenant isolation, AI output validation, plus a small AI evaluation set
13. Devpost write-up, demo video, architecture diagram, docs that match the code

### What is OUT of the hackathon build (planned for after)
Learning Path agent (shown as "next" in the roadmap), WAEC grading, OCR, student dashboard,
notifications, Hangfire, k6 load testing at scale, deployment hardening. We say this openly in the
submission instead of faking it.

### Day-by-day plan (Nigerian time)
| Day | Date | Goal |
|---|---|---|
| 1 | Sun 21 Dec | Approve this report. Short product brief + MVP requirements. Check installed tools, install PostgreSQL. Create git repo. Scaffold the solution (after approval). |
| 2 | Mon 22 Dec | Database model + migrations, tenancy, sign-in and roles, academic setup screens, seed data |
| 3 | Tue 23 Dec | Assessments with topics, CSV import, grading config, result calculation + unit tests, PDF report card |
| 4 | Wed 24 Dec | Learning Analytics engine, AI foundation, Teacher Intervention agent + review screen |
| 5 | Thu 25 Dec | Parent Insight agent, intervention loop with before/after, dashboards |
| 6 | Fri 26 Dec | Tenant-isolation and AI tests, evaluation run, docs, diagram, demo video, Devpost draft |
| Buffer | Sat 27 Dec | Fixes only. **Submit by noon Nigerian time**, 6 hours before the 6 PM deadline. |

### Hackathon "new work" evidence
All of ResultGen AI is built during the hackathon. A git history with dated commits plus
`docs/10-presentation/hackathon-work-log.md` will show judges exactly what was built and when.

### Mentoring at hackathon speed
Each stage ends with a short "what we built and why" note plus one learning note per new concept,
saved in `docs/09-guides/learning-notes/`. Deeper explanations come after submission. Please ask
whenever something is unclear. Understanding beats speed, but the deadline is real.

---

## 1. What the existing application does

**Finding: nothing exists yet. Label: NEW.**

What was inspected on 21 December 2026:

- `C:\Users\USER\Desktop\MyApps` contains `AsOfAllocator`, `InvoiceAI`, and `InvoiceAI.zip`. No
  ResultGen folder, repository or database.
- No GitHub repository for ResultGen is attached to this project.

The new project folder is `C:\Users\USER\Desktop\MyApps\ResultGenAI`. (No space in the name,
because spaces in paths cause small, annoying problems with command-line tools, Docker volume
mounts and some build scripts.)

**Open question:** your master prompt talks about "the original ResultGen functionality". If an
older ResultGen exists anywhere (another folder, a GitHub repo, a zip, or just screenshots or a
feature list), please share it. We would treat its features as requirements to preserve.

## 2. Frontend and backend technologies

**Finding: none chosen in code yet. Label: NEW.**

Your proposed stack is a good fit. Here is the recommendation, with one important warning
about MySQL (see section 3).

| Area | Recommendation | Why |
|---|---|---|
| Runtime | **.NET 10 (LTS)** | LTS = Long-Term Support: Microsoft patches it for 3 years (to November 2028). .NET 11 shipped in November 2026 but is STS (shorter support). For a long-lived product, LTS is the safer default. |
| Backend | **ASP.NET Core Web API** with C# | Matches your proposal. Mature, fast, strongly typed. |
| Data access | **Entity Framework Core 10** | An ORM (Object-Relational Mapper): lets you write C# classes and LINQ queries instead of raw SQL, and generates migrations for schema changes. |
| Frontend | **React + Vite + TypeScript** | Matches your proposal. Vite is the build tool (fast dev server); TypeScript catches mistakes before runtime. |
| Frontend data fetching | **TanStack Query** | Handles API calls, caching, loading and error states, so we don't hand-write that in every page. |
| UI components | **shadcn/ui** (on Tailwind CSS) or **MUI** | Saves weeks of building buttons, tables and dialogs. To be decided together in Phase 2. |
| Charts | **Recharts** | Simple React charting, good enough for dashboards. |
| PDF report cards | **QuestPDF** | Generates PDFs from C# code. Free community licence for small organisations (we must check that the licence fits before any commercial use). |
| Excel/CSV import | **ClosedXML** (Excel) + **CsvHelper** (CSV) | Well-known, free, and they stream large files. |
| API documentation | Built-in **OpenAPI** support in ASP.NET Core + **Scalar** UI | .NET 9+ generates OpenAPI documents natively; Scalar gives a browsable page. |

**Mentoring note: what does "LTS vs STS" mean?** Microsoft releases a new .NET version every
November. Even-numbered versions (8, 10, 12) are LTS and supported for 3 years. Odd ones (9, 11)
are STS and supported for 2 years. Picking LTS means fewer forced upgrades.

## 3. Database and schema

> **Decision (21 December 2026): PostgreSQL**, chosen by Abdulqayyum. See ADR-0001.

**Finding: no database exists. Label: NEW.**

You proposed **MySQL**. Before we lock this in, there is a real, current risk you should know about:

- The most popular EF Core provider for MySQL, **Pomelo**, still has **no EF Core 10 release** (as
  of late 2026, its newest version targets EF Core 9, whose support ended 10 November 2026).
- The workarounds are: Oracle's official **MySql.EntityFrameworkCore 10.x** (vendor-backed, but a
  different API and historically weaker query translation), or **Microting.EntityFrameworkCore.MySql**
  (a community fork of Pomelo maintained mostly by one company).
- By contrast, **PostgreSQL** with the **Npgsql** provider ships EF Core support on the same day as
  each EF release, and is maintained by people who work closely with the EF team.

**Recommendation:** PostgreSQL, unless you have a strong reason for MySQL (hosting you already pay
for, a school's requirement, or skills you want to practise). Both are excellent relational
databases. The difference is the quality of the .NET tooling today. If you prefer MySQL, we use
Oracle's provider and accept the trade-offs, and I'll document them in an ADR.

The proposed schema (about 30 entities from your prompt section 8) will be designed in Phase 2. A
first sketch of how the core entities group together:

- **Tenancy and identity:** School, User, SchoolMembership, Role, Permission
- **Academic structure:** AcademicSession, Term, Class (class arm), Subject, Enrollment, TeacherAssignment
- **Assessment:** Assessment, AssessmentComponent (CA1, CA2, Exam...), AssessmentQuestion, Topic, QuestionTopicMapping, Score, StudentAnswer
- **Results:** GradeConfiguration, GradeBand, Result (computed and stored with the grading version used)
- **Learning intelligence:** TopicMastery, LearningGap, LearningPath, LearningPathActivity, Intervention, InterventionOutcome
- **AI and audit:** AIExecution (every model call), AIRecommendation (pending, approved, edited, rejected), AuditLog, UploadedDocument

Every tenant-owned table gets a `SchoolId` column. See section 6.

## 4. Existing architecture

**Finding: none. Label: NEW.**

**Recommended: a modular monolith.**

**Mentoring note: what is a modular monolith?**
- A *monolith* is one deployable application (one process, one database).
- *Microservices* split the system into many small, separately deployed services that talk over the network.
- A *modular monolith* is one deployable application whose code is divided into modules with
  strict boundaries (for example, the Results module may not reach into the Assessment module's
  tables directly; it calls a public interface instead).

Why it fits ResultGen AI: you are one developer. Microservices multiply deployment, debugging,
networking and data-consistency work, and solve problems (independent teams, independent scaling)
that you don't have yet. A modular monolith keeps things simple now, and if one module ever needs
to become a separate service (AI processing is the likely candidate), clean boundaries make that
possible.

**Proposed solution layout (kept deliberately small):**

```
ResultGenAI/
  src/
    ResultGen.Api/              # ASP.NET Core host: endpoints, auth, middleware, DI setup
    ResultGen.Core/             # Domain + application logic, organised by module folders:
                                #   Academic/, Assessment/, Results/, Intelligence/, AI/, Identity/...
    ResultGen.Infrastructure/   # EF Core DbContext, migrations, AI providers, PDF, file storage
  web/                          # React + Vite + TypeScript frontend
  tests/
    ResultGen.UnitTests/
    ResultGen.IntegrationTests/ # real database via Testcontainers
  docs/
```

Three backend projects rather than ten. Module boundaries are enforced with folders, `internal`
visibility, and automated architecture tests, not with extra projects. We can split later if a
module grows large enough to justify it.

## 5. Existing AI functionality

**Finding: none. Label: NEW.**

**A key design refinement:** several of the seven proposed "agents" are mostly deterministic
maths, not language tasks. Using an LLM for them would make the system slower, costlier and less
trustworthy. Proposed split:

| Proposed agent | Recommendation | Why |
|---|---|---|
| Assessment Intelligence | **Deterministic C# service** (with optional LLM help to *suggest* question-to-topic mappings, which a teacher confirms) | Validating data and mapping structure is rule-based. |
| Performance Analysis | **Deterministic C# service** | Averages, trends and distributions are statistics. |
| Learning Gap Detection | **Deterministic mastery calculation + LLM explanation** | The gap itself (Algebra at 35%) is computed. The LLM explains it in words and suggests further assessment. |
| Progress Monitoring | **Deterministic statistics + LLM narrative** | Before/after comparisons are maths. The LLM explains them, including their limitations. |
| Learning Path | **LLM agent** | Genuinely generative: plans, activities, sequencing. |
| Teacher Intervention | **LLM agent** | Generative recommendations from computed evidence. |
| Parent Insight | **LLM agent** | Turns evidence into respectful, accessible language. |

So the system has **3 true LLM agents plus 2 LLM explainers**, all fed by a deterministic
**Learning Analytics engine**. This is a stronger hackathon story ("AI only where AI adds
value, evidence always computed") and a stronger defence against hallucination questions.

**The orchestrator** starts as a typed C# workflow: plain code that runs known steps in a known
order, with timeouts, validation and logging. It is not an LLM that decides what to do. LLM-based
planning can come later if a real need appears.

**Model access:** use **Microsoft.Extensions.AI** (`IChatClient`), Microsoft's standard abstraction
for calling language models. The same code can talk to a local model (via Ollama) or a hosted
API, so the provider stays replaceable as your prompt requires.

**Model candidates (to evaluate in Phase 5, not decided now):**
- **Gemma 4** (released March 2026; sizes E2B, E4B, 26B A4B, 31B, plus a 12B variant). Can run
  locally with Ollama (privacy: student data never leaves the server), or through a hosted API.
- A hosted frontier model as a quality baseline for the evaluation dataset.
- **EmbeddingGemma** only if we later need semantic search over learning resources. Not in the MVP.

## 6. Authentication and authorisation

**Finding: none. Label: NEW.**

Recommendation:
- **ASP.NET Core Identity** for users, password hashing, lockout and (later) two-factor sign-in.
- **Cookie-based authentication** for the React app served from the same site. This is
  safer than storing JWT tokens in the browser, where malicious scripts can steal them. JWTs can be
  added later for a mobile app or third-party integrations.
- **Permission-based authorisation**: roles (SchoolAdmin, Teacher, Parent, Student, PlatformAdmin)
  map to permissions (for example `results.publish`). Endpoints check permissions, not role names.
- **Multi-tenancy, shared database and shared schema:** every tenant-owned row has `SchoolId`. The
  current school comes from the signed-in user's verified membership, never from a value the
  browser sends unchecked. EF Core **global query filters** automatically add `WHERE SchoolId = @current`
  to every query, and **tenant-isolation tests** prove School A can never read School B's data.

## 7. Existing features that must be preserved

**Finding: none in code.** If an older ResultGen exists (see question 1), its feature list goes here.
Otherwise the "preserve" list is the results-management feature set in master prompt section 2.1.

## 8. Missing features compared with the product vision

Everything in the vision is **NEW**. Grouped by priority for a realistic MVP:

**MVP (must have for the first demo):**
1. School setup, session and term, classes, subjects, students, teachers
2. Assessments with configurable components (for example CA 40% + Exam 60%)
3. Score entry + CSV/Excel import with validation and an error report
4. Configurable grading (for example WAEC-style A1 to F9, or a school's own bands)
5. Deterministic totals, averages, grades, positions, with thorough unit tests
6. PDF report cards
7. Topic-level scores (teacher-entered or per-question) leading to topic mastery and learning gaps with evidence
8. AI: teacher intervention suggestions + parent report, with human review (approve, edit, reject)
9. Basic intervention loop: record an intervention, reassess, show before/after with honest caveats
10. Multi-school isolation, roles and permissions, audit log for sensitive actions

**After MVP:** personalised learning paths with weekly targets; full progress intelligence across
sessions; dashboards for students and parents; notifications; OCR of printed result sheets;
background job dashboard; performance tuning beyond the measured needs.

**Later or only if justified:** handwriting OCR, Redis, RabbitMQ, SignalR, dedicated databases per large school.

## 9. Technical weaknesses and risks

Greenfield risks (not code defects, but things that can sink the project):

| Risk | Impact | Mitigation |
|---|---|---|
| **Scope is very large for one developer** | Nothing finished by the deadline | Strict MVP; vertical slices that each work end to end |
| **MySQL provider gap for EF Core 10** | Build or runtime breakage, upgrade pain | Choose PostgreSQL, or Oracle's MySQL provider with an ADR |
| **Topic data availability** | Gap detection is impossible without topic-level data | Make topic and question mapping a first-class part of assessment entry from day one |
| **LLM hallucination or inappropriate language about children** | Harm, loss of trust | Evidence-only prompts, structured output validation, banned-claims checks, human review, evaluation dataset |
| **Children's data privacy** (Nigeria Data Protection Act 2023 and NDPC guidance) | Legal and ethical exposure | Data minimisation, pseudonymise data sent to external AI, prefer local models, legal review before any real school |
| **Causal over-claiming in intervention tracking** | Misleading conclusions | Report "measured change" with sample size and caveats, never "the intervention caused..." |
| **Learning curve** (you want to understand everything) | Slower progress | Accepted deliberately: small stages, each with an explanation |
| **Local hardware for Gemma** | Too slow on a laptop | Measure early; fall back to a hosted API for development |

## 10. Scalability limitations

None exist yet, because no code exists. The design targets:
- **10,000+ student records** is modest for PostgreSQL or MySQL *if* we use correct indexes (always
  starting with `SchoolId`), pagination and no N+1 queries. We will **prove** it with seeded data and k6
  load tests, not assume it.
- **Stateless API**: no in-memory session state, so multiple instances can run behind a load balancer later.
- **Long-running work** (imports, PDF batches, AI analysis) runs in the background and does not
  block requests. Start with ASP.NET Core's built-in `BackgroundService` plus a database-backed job
  table. Adopt **Hangfire** only when we need retries, scheduling and a dashboard badly enough to
  justify it. **RabbitMQ and Redis are not justified** for the MVP: we have one process and one
  database, so there is nothing to broker or distribute yet.

**Mentoring note: job processor, message broker, worker. What's the difference?**
- **Background job processor** (Hangfire): "run this method later, retry it if it fails, show me a
  dashboard". It stores jobs in your database.
- **Message broker** (RabbitMQ): a separate server that passes messages between *different
  applications*. It is useful when many services must communicate reliably.
- **Worker**: any process (or hosted service inside your API) that picks up work and does it. A
  worker can get its work from a job processor, a broker, or a simple database table.

## 11. Recommended architecture (summary)

- Modular monolith: ASP.NET Core (.NET 10) API + React/Vite/TS frontend, one relational database
- Shared-schema multi-tenancy with `SchoolId`, global query filters and isolation tests
- Deterministic Learning Analytics engine as the single source of truth for numbers
- Typed C# orchestrator calling 3 LLM agents and 2 LLM explainers through `IChatClient`
- Every AI output: JSON schema validated, then stored as a *recommendation*, reviewed by a human,
  and only then made visible to parents
- Every AI call logged (prompt version, model, tokens, latency, outcome)
- Docker used only for local dev dependencies (database, Ollama) once you agree. Not required on day one.

## 12. Proposed implementation roadmap

Adjusted from your 12 phases into a sequence where each step produces something you can run and
demonstrate. Product phases stay the same, but AI work starts only after real data exists.

| Phase | Goal | Demo-able outcome |
|---|---|---|
| **0. Discovery** (this report) | Agree on scope and stack | Approved report + docs skeleton |
| **1. Product definition** | Vision, personas, MVP requirements, grading rules | PRD + functional requirements approved |
| **2. Architecture and planning** | ADRs, ERD, API conventions, security model, dev environment | Solution scaffolded, "hello world" API + React page, CI build, first test |
| **3. Core academic platform** | Schools to report cards, multi-tenant from the start | Enter or import scores, then get a PDF report card with correct, tested grades and positions |
| **4. Learning intelligence foundation** | Topics, question mapping, mastery, gap evidence | A student's topic breakdown, with the gap highlighted and evidence shown |
| **5. AI foundation** | `IChatClient`, prompt versioning, validation, logging, orchestrator, eval harness | One agent end to end, with a review screen and an evaluation run |
| **6. Intelligence features** | Teacher interventions, parent reports, learning paths | Teacher approves a recommendation; parent sees a clear report |
| **7. Intervention tracking** | Before/after comparison with honest statistics | "Algebra mastery changed from 35% to 58% (n=2 assessments, caveats...)" |
| **8. Document intelligence** | OCR, only if justified | Upload a printed sheet, review the extraction, then save |
| **9. Scale and performance** | Seeded 10k+ dataset, k6 tests, tuning | Measured numbers in docs |
| **10. Security and QA** | Threat model, security tests, AI evaluation report | Evidence-based quality report |
| **11. Deploy and demo** | Hosting, monitoring, presentation | Live demo + technical defence |

**Post-hackathon ideas (added 23 Dec 2026, Day 5):** parent reports in Yoruba, Hausa and Igbo, as separate prompt
versions reviewed by native speakers (learning note 13).

---

## Questions for Abdulqayyum

Questions 1 to 6 were answered on 21 December 2026 (see section 0). Database: PostgreSQL (ADR-0001).

Still open:
1. **Approval:** do you approve this report, the hackathon MVP and the day-by-day plan?
2. **Git hosting:** should we create a private GitHub repository for the project? Dated commits are the best evidence of hackathon work.
3. **Tools installed:** once approved, I'll check the exact versions of the .NET SDK, Node.js and Git before scaffolding anything.

## Sources checked (21 December 2026)

- .NET support policy (LTS/STS dates): https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- Pomelo vs EF Core 10 provider status: https://startdebugging.net/2026/10/fix-nu1608-nu1107-version-conflict-pomelo-entityframeworkcore-mysql-ef-core-10/
- Oracle MySql.EntityFrameworkCore 10.x: https://www.nuget.org/packages/MySql.EntityFrameworkCore
- Gemma release history: https://ai.google.dev/gemma/docs/releases
