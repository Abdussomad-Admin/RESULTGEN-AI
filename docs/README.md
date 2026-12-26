# ResultGen AI Documentation

**Rule:** documentation describes what is actually built or decided, never an imagined system.

## The 25 documentation areas

Checked on 26 December 2026. "Thin" means it is true but not complete enough for a school in real use.

| # | Document (master prompt section 13) | Where | Status |
|---|---|---|---|
| 0 | Discovery report (greenfield) | [report](00-discovery/01-greenfield-discovery-report.md) | Written |
| 1 | Product Vision | [vision](01-product/product-vision.md) | Written |
| 2-4 | Product, Functional and Non-Functional Requirements | [requirements](01-product/product-requirements.md) | Written, one document for the three |
| 5 | User Roles and Permissions | [roles](01-product/roles-and-permissions.md) | Written |
| 6 | System Architecture | [architecture](02-architecture/system-architecture.md), [day plans](02-architecture/plans/) | Written |
| 7 | Architecture Decision Records | [ADRs](02-architecture/adr/) | 0001 to 0021 |
| 8 | Multi-Agent Architecture | [agents](03-ai/multi-agent-architecture.md) | Written |
| 9 | Agent Responsibilities and Contracts | [contracts](03-ai/agent-contracts.md) | Written |
| 10 | AI Model Strategy | [models](03-ai/model-strategy.md) | Written; no cost per school measured |
| 11 | Prompt Engineering Strategy | [prompts](03-ai/prompt-engineering.md) | **Thin:** no scored comparison of prompt versions |
| 12 | Database Design | [database](04-data/database-design.md) | **Thin:** no retention periods, no tested restore |
| 13 | Entity Relationship Documentation | [tables](04-data/entity-relationships.md) | Written |
| 14 | API Documentation | [conventions](05-api/api-conventions.md), generated list at `/scalar` | Written |
| 15 | Security and Privacy | [security](06-security/security-and-privacy.md) | Written; no outside review |
| 16 | OCR and Document Processing | [ADR-0021](02-architecture/adr/0021-reading-printed-sheets.md) | **Thin:** printed sheets only, tried on one sample |
| 17 | Background Processing | [ADR-0013](02-architecture/adr/0013-background-ai-jobs.md), [architecture](02-architecture/system-architecture.md) | Written |
| 18 | Scalability and Performance | [performance](08-quality/performance.md) | Measured on one laptop, not on the live host |
| 19 | Testing Strategy | [testing](08-quality/testing-strategy.md) | Written |
| 20 | AI Evaluation Strategy | [evaluation](03-ai/ai-evaluation.md) | **Thin:** first two agents only, usefulness scores pending |
| 21 | Deployment Guide | [deployment](07-operations/deployment-guide.md) | Written for the demo |
| 22 | Monitoring and Observability | [monitoring](07-operations/monitoring-and-observability.md) | **Thin:** no alerts or dashboards |
| 23 | Developer Setup Guide | [setup](09-guides/developer-setup.md) | Written |
| 24 | User Guide | [user guide](09-guides/user-guide.md) | Written |
| 25 | Hackathon Presentation and Technical Defence | [presentation](10-presentation/) | Written |
| + | Learning notes (mentoring explanations) | [notes](09-guides/learning-notes/) | 18 notes |

## How docs stay current

Every implementation stage ends with: update the affected docs, add an ADR if a decision was made,
and record real test results. A stage is not "done" until its docs are updated.
