# Learning note 13: writing AI output for parents

## Different reader, different contract
The teacher agent writes for a professional who sees evidence tables. The Parent Insight agent writes for a parent
who may read English as a second language, on a phone, and who will remember one sentence. So it has its own
prompt (`parent-insight.v1.md`) and its own validator (`ParentReportValidator`), but the same plumbing:
`AgentRunner` (time limit, repair retry, model fallback), `AIExecution` logging, and a Pending record a teacher
must approve (ADR-0009).

## Less data in, on purpose
The model gets "JSS 2" (not "JSS 2A"), the term, published subject totals and grades, the average, up to four
strong topics and three topics to work on, and a short line about school support. No name, no pseudonym, no
school, no class position. The child's first name is inserted by **our** UI when the parent reads the report.
An integration test captures the real prompt and checks that none of those appear.

## Rules enforced by code
Prompts ask; validators make sure. `ParentReportValidator` rejects a report that:
- labels the child ("lazy", "below average", "failing", "behind the class"...);
- compares with other children ("classmates", "compared with", "the rest of the class");
- predicts the future ("will fail", "will never");
- uses jargon ("mastery", "percentile", "threshold", "diagnostic");
- mentions a topic that was not in the input, or gives evidence without a number;
- suggests paid help in home tips ("tutor", "lesson teacher", "buy");
- has sentences over 30 words.

When a check fails, `AgentRunner` sends the reasons back once ("Your reply was rejected by the validator: ...").
If the second reply also fails, nothing is saved.

## Human in the loop, visible to the parent
Pending reports are invisible to parents (the API returns 404, not 403, so it does not even reveal they exist).
The teacher sees the evidence beside the editable text, plus a preview of exactly what the parent will see.
Edits are validated with the same rules, so a teacher cannot accidentally add a comparison either.

## Later
Yoruba, Hausa and Igbo versions (post-hackathon): a separate prompt version per language, with a native speaker
reviewing the banned-phrase lists.
