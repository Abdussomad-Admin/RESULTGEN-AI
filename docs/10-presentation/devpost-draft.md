# Devpost draft

Edit this into your own words before you submit. Check the ForgeHacks rules for required fields, video length and
AI-use disclosure; this draft was not checked against them.

**Name:** ResultGen AI
**Tagline:** From results to understanding: topic-level learning gaps, teacher-approved AI support and honest follow-up.

## Inspiration
A report card says how much a student scored, not what they don't understand. A child with 65% in Mathematics can be strong in
Geometry and lost in Algebra, and nobody sees it. [Add your own story here: why this matters to you.]

## What it does
ResultGen AI manages school results, then goes further. It finds the topics each student and class struggles with and
shows the evidence. Seven AI agents, run by one central orchestrator, check the assessments, explain
performance and gaps, draft support plans and learning paths, describe measured progress, and draft plain-language
reports for parents. Staff approve, edit or reject every draft. After support, the teacher reassesses and sees the measured
change, with its limits stated. Marks can be entered per topic or per question, by hand or from Excel, and each student has a page of
their own.

## How we built it
ASP.NET Core on .NET 10, PostgreSQL and React with TypeScript. Every number comes from tested C# code. The agents use
Gemma 4 through Microsoft's `IChatClient`, with Gemini 3 Flash as a backup, and run as background jobs. Replies must match a
strict contract: known topics only, evidence quoted, no labels or comparisons. Student names are never sent to the model.

## Challenges
Free AI capacity. In our evaluation only 17 of 60 runs got an answer, because the models were overloaded or out of
quota. Background jobs, a backup model and clear messages keep the app usable, but real use needs paid or self-hosted capacity.

## Accomplishments
- All 17 completed AI runs passed our checks, 16 on the first reply.
- 374 automated tests pass, including one that tries one school's ids as another school across the API.
- The admin learning cards for a 1,000-student school went from 1,161 ms to 205 ms after we measured them.

## What we learned
[Your words. Ideas: why code should calculate and AI should only write; what regression to the mean is; why measuring
the AI changed what you trust.]

## What's next
A data-protection review and one-school pilot, WAEC grading, and parent reports in Yoruba, Hausa and Igbo.

## Built with
c#, .net, asp.net-core, entity-framework, postgresql, react, typescript, vite, material-ui, gemma, gemini, questpdf

## AI-use disclosure
AI coding tools (Claude Code) wrote most of the code, tests and documentation, directed and approved by Abdulqayyum. The
product itself uses Gemma 4 and Gemini 3 Flash. All schools, people and scores are fictional.

## Links
- Code: https://github.com/Abdussomad-Admin/RESULTGEN-AI
- Video: [add your link]
