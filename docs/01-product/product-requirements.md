# Product Requirements: Hackathon MVP

**Status:** Approved scope, 21 December 2026; section 1a lists what was added on 26 December. Deadline: ForgeHacks, 27 December 2026, 12:00 PM ET (6:00 PM WAT).
**Priority key:** **M** = must have for the demo, **S** = should have if time allows, **L** = later (after the hackathon).

## 1. Functional requirements

### FR-1 Tenancy and access
| ID | Requirement | P |
|---|---|---|
| FR-1.1 | Multiple schools in one system. Every school-owned record belongs to exactly one school. | M |
| FR-1.2 | Users sign in with email and password. Passwords are hashed and accounts lock after repeated failures. | M |
| FR-1.3 | A user belongs to a school with a role: SchoolAdmin, Teacher, Parent or Student. | M |
| FR-1.4 | A user can never see another school's data, whatever request they send. | M |
| FR-1.5 | Teachers see only their assigned classes and subjects. Parents see only their linked children. | M |
| FR-1.6 | Changes to key records are written to an activity log that admins can filter. It names the changed fields, never their values. | M |
| FR-1.7 | A platform owner creates a school and invites its admin with a one-time link. | L (built 26 Dec) |

### FR-2 Academic structure
| ID | Requirement | P |
|---|---|---|
| FR-2.1 | Admin manages academic sessions (e.g. 2026/2027) and terms (First, Second, Third). | M |
| FR-2.2 | Admin manages classes (e.g. JSS 2A) and subjects. | M |
| FR-2.3 | Admin registers students and enrols them in a class for a session. | M |
| FR-2.4 | Admin assigns teachers to class + subject. | M |
| FR-2.5 | Admin links parent accounts to students. | M |
| FR-2.6 | Demo seed data: 1 to 2 schools with realistic, entirely fictional students. | M |

### FR-3 Assessment and scores
| ID | Requirement | P |
|---|---|---|
| FR-3.1 | A subject's term assessment has components with weights, default CA 40 + Exam 60 = 100, configurable per school. | M |
| FR-3.2 | Each subject has a list of topics (e.g. Mathematics: Algebra, Geometry, Statistics). | M |
| FR-3.3 | Scores can be recorded per topic within a component (e.g. Exam: Algebra 12/20, Geometry 16/20). The component total is the sum. | M |
| FR-3.4 | Teacher enters scores in a grid. Validation: never below 0 or above the maximum. | M |
| FR-3.5 | CSV import of scores with a preview, row-level errors, and nothing saved until the whole file is valid or the user confirms. | M |
| FR-3.6 | Excel (.xlsx) import of scores and student lists. | S (built 26 Dec) |
| FR-3.7 | Question-level scores mapped to topics. | L (built 26 Dec) |
| FR-3.8 | AI reads a photo or PDF of a printed score sheet; a teacher checks every mark beside the picture before anything is saved. | L (built 26 Dec) |

### FR-4 Grading and results
| ID | Requirement | P |
|---|---|---|
| FR-4.1 | Each school configures grade bands (min, max, grade, remark), e.g. 70-100 A "Excellent". | M |
| FR-4.2 | The system computes per subject the total (0-100), grade and remark, and per student the overall total and average, plus class position (ties share a position, e.g. 1, 2, 2, 4). | M |
| FR-4.3 | Calculations are deterministic backend code, covered by unit tests including edge cases (missing scores, ties, boundaries). | M |
| FR-4.4 | Results are a draft until an admin publishes them. Only published results are visible to parents. | M |
| FR-4.7 | A teacher or admin can release one assessment before the term is published. Each student and linked parent then sees only their own marks. | M (built 26 Dec) |
| FR-4.5 | PDF report card per student per term. | M |
| FR-4.6 | WAEC A1-F9 grading as a separate configuration type, never mixed with term results. | L |

### FR-5 Learning intelligence (deterministic)
| ID | Requirement | P |
|---|---|---|
| FR-5.1 | Topic mastery per student = percentage of available topic marks earned, with the number of assessments behind it. | M |
| FR-5.2 | A learning gap is flagged when mastery falls below a configurable threshold (default 50%). It is labelled "limited evidence" when based on one assessment with fewer than 5 questions on the topic (ADR-0017). | M |
| FR-5.3 | Class view: topics with the lowest average mastery, and students needing support per topic. | M |
| FR-5.4 | The system never infers topic gaps from a subject total alone. Without topic scores it says "not enough data". | M |
| FR-5.5 | One student's marks over all terms and sessions, with topics that were weak at least twice and still are, for staff, parents and the student. | L (built 26 Dec) |

### FR-6 AI assistance
| ID | Requirement | P |
|---|---|---|
| FR-6.1 | **Teacher Intervention agent:** given computed gap evidence for a class or student, proposes interventions (activity, grouping, duration, how to reassess). | M |
| FR-6.2 | **Parent Insight agent:** given a student's computed evidence, writes a respectful, plain-language report (strengths, areas to improve, home support). | M |
| FR-6.3 | Every AI output is validated against a schema. Invalid output is rejected and logged, never saved as a recommendation. | M |
| FR-6.4 | AI output is saved as Pending. A teacher can approve, edit or reject it. Parents see only approved reports. | M |
| FR-6.5 | Every AI call is logged: agent, prompt version, model, tokens, latency, status. | M |
| FR-6.6 | Only pseudonymised, minimal data is sent to the AI provider: no names, using "Student S-104". | M |
| FR-6.7 | Learning Path agent. | L (built 26 Dec) |

### FR-7 Intervention tracking
| ID | Requirement | P |
|---|---|---|
| FR-7.1 | Teacher records an intervention (from an approved recommendation or manually) for students and topics, with start and end dates. | M |
| FR-7.2 | After a new assessment, the system shows topic mastery before and after for the targeted students. | M |
| FR-7.3 | The comparison states sample size and limitations, and never claims causation. | M |

### FR-8 Dashboards
| ID | Requirement | P |
|---|---|---|
| FR-8.1 | Teacher dashboard: class performance, weakest topics, students needing support, pending AI reviews. | M |
| FR-8.2 | Parent view: published report card, approved parent report, progress. | M |
| FR-8.3 | Admin dashboard: school-wide subject and topic overview. | S |

### FR-9 Notifications
| ID | Requirement | P |
|---|---|---|
| FR-9.1 | Students and linked parents are told in the app when a test or term result is out; one click opens it. | M (built 26 Dec) |
| FR-9.2 | Parents are told about an approved report or learning path, students about their path, and staff when an AI draft is ready. | S (built 26 Dec) |

## 1a. Built after the original scope (26 December 2026)
Seven agents run by one orchestrator, learning paths, student logins, Excel import, marks per question, school setup with invite links,
the activity log page, released tests with notifications, reading printed score sheets with AI (a teacher approves every mark) and a deployable Docker image.

**Still not built:** WAEC grading, reading handwriting, email or SMS, password reset by email (admins give a one-time link instead), data export and deletion, and load testing with many users.

## 2. Non-functional requirements
| ID | Requirement | How we verify |
|---|---|---|
| NFR-1 | **Correctness:** results calculations are 100% deterministic. | Unit tests, including boundaries and ties |
| NFR-2 | **Tenant isolation:** no cross-school data access. | Automated integration tests that try to read another school's data |
| NFR-3 | **Security:** hashed passwords, HTTPS, cookie auth with anti-forgery, server-side authorisation on every endpoint, no secrets in the repo. | Tests + code review + checklist |
| NFR-4 | **AI safety:** schema-validated output, a banned-phrase check (e.g. "lazy", "not intelligent"), human review. | AI contract tests + small evaluation set |
| NFR-5 | **Performance (hackathon):** typical pages respond in under 500 ms on demo data. Results computation for one class of 40 completes in under 2 s. | Measured and recorded; no larger claims |
| NFR-6 | **Resilience:** AI timeouts (30 s) and failures show a clear message and never break the page. | Tests with a fake failing AI client |
| NFR-7 | **Maintainability:** modular structure, consistent API errors (ProblemDetails), OpenAPI docs. | Review |
| NFR-8 | **Privacy:** synthetic data only during the hackathon. Real-school use requires an NDPA review first. | Documented policy |
| NFR-9 | **Accessibility:** readable contrast, keyboard navigation, labelled form fields. | Manual check |

## 3. Out of scope for the hackathon (as planned on 21 December; section 1a has the current list)
Learning Path agent, WAEC grading, OCR, student accounts, notifications, Excel import (unless time
allows), background job dashboard, large-scale load testing, production deployment hardening.
These are listed as next steps in the submission.

## 4. Demo script (target)
1. Sign in as a teacher at "Greenfield College" (fictional).
2. Import JSS 2A Mathematics scores (CSV) and see one validation error caught.
3. Publish results and open a PDF report card.
4. Open the class's weakest topics: Algebra is flagged, with its evidence.
5. Generate AI interventions, edit one, approve.
6. Generate a parent report and approve it. Switch to the parent view.
7. Enter a reassessment and see the before/after comparison with caveats.
8. Show that a teacher from another school cannot see any of this.
