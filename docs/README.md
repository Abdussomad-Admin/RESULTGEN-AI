# ResultGen AI Documentation

**Rule:** documentation describes what is actually built or decided, never an imagined system.
Planned documents are listed with their phase and are written when that phase happens.

## Documentation plan

| # | Document (master prompt section 13) | Folder | Written in phase | Status |
|---|---|---|---|---|
| 0 | Discovery report (greenfield) | [00-discovery](00-discovery/01-greenfield-discovery-report.md) | 0 | Approved 21 Dec 2026 |
| 1 | Product Vision | [01-product](01-product/product-vision.md) | 1 | Written (MVP) |
| 2 | Product Requirements Document | [01-product](01-product/product-requirements.md) | 1 | Written (MVP) |
| 3 | Functional Requirements | [01-product](01-product/product-requirements.md) | 1 | Written (MVP) |
| 4 | Non-Functional Requirements | [01-product](01-product/product-requirements.md) | 1 | Written (MVP) |
| 5 | User Roles and Permissions | [01-product](01-product/roles-and-permissions.md) | 1-2 | Written (MVP) |
| 6 | System Architecture | [02-architecture](02-architecture/) | 2 | Day 2-5 plans written ([plans](02-architecture/plans/)) |
| 7 | Architecture Decision Records | [02-architecture/adr](02-architecture/adr/) | 2 onward | 0001-0013 accepted |
| 8 | Multi-Agent Architecture | [03-ai](03-ai/multi-agent-architecture.md) | 2, built in 4-5 | Day 5 version written (two agents) |
| 9 | Agent Responsibilities and Contracts | [03-ai](03-ai/agent-contracts.md) | 4-5 | Teacher Intervention and Parent Insight agents written |
| 10 | AI Model Strategy | 03-ai | 5 | Not started |
| 11 | Prompt Engineering Strategy | 03-ai | 5 | Not started |
| 12 | Database Design | [04-data](04-data/) | 2-3 | Not started |
| 13 | Entity Relationship Documentation | [04-data](04-data/entity-relationships.md) | 2-3 | Day 2-5 tables written |
| 14 | API Documentation | [05-api](05-api/) | 2 onward | Not started |
| 15 | Security and Privacy | [06-security](06-security/security-and-privacy.md) | 2, verified in 10 | Written Day 6 |
| 16 | OCR and Document Processing | 06-security | 8 | Not started |
| 17 | Background Processing | [ADR-0013](02-architecture/adr/0013-background-ai-jobs.md) | 3-9 | AI jobs written Day 6 |
| 18 | Scalability and Performance | [08-quality](08-quality/performance.md) | 2, measured in 9 | Measured Day 6 (1,000 students, one user at a time) |
| 19 | Testing Strategy | [08-quality](08-quality/) | 2 | Not started |
| 20 | AI Evaluation Strategy | [03-ai](03-ai/ai-evaluation.md) | 5-10 | Two runs recorded Day 6; usefulness scores pending |
| 21 | Deployment Guide | [07-operations](07-operations/) | 11 | Not started |
| 22 | Monitoring and Observability | 07-operations | 5-11 | Not started |
| 23 | Developer Setup Guide | [09-guides](09-guides/developer-setup.md) | 2 | Day 2 version written |
| 24 | User Guide | 09-guides | 6-11 | Not started |
| 25 | Hackathon Presentation and Technical Defence | [10-presentation](10-presentation/) | 11 | Written Day 6 |
| + | Learning notes (mentoring explanations) | [09-guides/learning-notes](09-guides/learning-notes/) | every phase | 01-13 written |

## How docs stay current

Every implementation stage ends with: update the affected docs, add an ADR if a decision was made,
and record real test results. A stage is not "done" until its docs are updated.
