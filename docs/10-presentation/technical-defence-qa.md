# Technical defence: 15 hard questions

Short, honest answers to practise in your own words.

**1. Isn't this just a wrapper around an AI model?**
No. Switch the AI off and results, report cards, topic gaps and intervention tracking all still work. The model only
turns evidence we have already calculated into a draft.

**2. Why call it "agentic"?**
Seven specialised agents each have a role, a fixed input, a typed output and rules. A central orchestrator, written in
plain C#, runs them in order and side by side where possible. It gathers evidence, calls the model, checks the reply, asks once for a correction, and can switch to a backup model. They do not act on
their own: a person approves everything.

**3. How do you stop hallucinations?**
We limit them rather than claim to stop them. The validator rejects any topic, subject or student code that is not in
the input, and requires a number as evidence. For the five newer agents it also rejects any number
that is not in the evidence. For support plans and parent reports it checks that a number is present, not that every number is right,
which is one reason a teacher reviews each draft.

**4. How accurate is the AI?**
In our evaluation of the first two agents, all 17 completed runs passed the automatic checks, 16 on the first reply. That measures
following the rules, not usefulness. The sample is small and the cases are fictional.

**5. Your AI only answered 28% of the time?**
Yes: 17 of 60 runs on the free tier. Gemma was often overloaded and the backup hit its quota. The app shows a clear
message and saves nothing. The model is a configuration setting, so the next step is a paid tier or hosting Gemma.

**6. How do you know the intervention worked?**
We don't, and the page says so. We show the measured change, the number of students, and the reasons it may mislead:
no comparison group, a different test, and regression to the mean.

**7. How do you keep schools apart?**
Each row carries a school id. Database query filters restrict reads, a save guard blocks writes to another school, and
the school comes from the signed-in cookie. A test calls the endpoints that accept ids with another school's ids and expects a refusal.

**8. What child data goes to Google?**
Topic percentages with codes such as S-104, and the class name, for teacher plans. For parent reports, only the level,
results and topics. No names, admission numbers or school name. Codes are pseudonyms, not full anonymity, and so far all data is fictional.

**9. Is it NDPA compliant?**
We do not claim that. It was designed with data minimisation, isolation and audit logs, but contracts, consent, an
impact assessment and legal review must come before any real school. The checklist is in our security document.

**10. Why not microservices?**
One developer, one product, six days. A modular monolith is simpler to test and run, and its module boundaries allow a
split later if there is a reason.

**11. Will it scale?**
We measured one 1,000-student school on a laptop: common requests took from 6 to 205 ms (p50), one at a time. We have
not tested many users at once, so we make no claim about it.

**12. Why not RabbitMQ or Hangfire for the AI jobs?**
A table and a built-in background service were enough for a few calls a minute, and queued jobs survive a restart. Higher
volume would justify a proper queue.

**13. What happens if a teacher just approves everything?**
That is a real risk. Drafts show their evidence, and approvals are recorded with the reviewer. We have not yet
studied how teachers behave, which a pilot should test.

**14. What was the hardest bug?**
Tests that failed at random. The background worker opened database connections before the test setup dropped the
database, which killed them. Recreating the database before the API starts fixed the cause.

**15. How much did AI build?**
AI tools wrote most of the code and documents, under Abdulqayyum's direction and approval. The README says so.
Be ready to explain any part of it: the learning notes in `docs/09-guides/learning-notes` are the best revision.
