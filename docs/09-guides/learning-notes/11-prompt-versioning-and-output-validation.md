# Learning note 11: prompt versioning and output validation

## Prompts are code
A prompt changes the program's behaviour as much as any C# change, so ResultGen treats it like code:
- each agent's instructions live in a file: `src/ResultGen.Core/Ai/Prompts/teacher-intervention.v1.md`;
- the file is embedded in the Core assembly (`<EmbeddedResource ... LogicalName="Prompts.%(Filename)%(Extension)" />`)
  and loaded by `PromptLibrary.Load("teacher-intervention.v1")`;
- the version is stored on every `AIExecution` and `AIRecommendation`.

**Never edit a released version.** To change the instructions, add `teacher-intervention.v2.md`, switch the
constant, and keep v1. Then every saved recommendation still says exactly which instructions produced it, and the
Day 6 evaluation can compare v1 and v2 on the same saved cases.

## What goes in the prompt
1. Role and task, in one or two sentences.
2. What the model is given (computed evidence, pseudonyms) and what it is not (names, causes).
3. Numbered rules: use only given topics and codes, cite numbers, flag limited evidence, describe needs not
   children, no guesses about home or behaviour.
4. The exact output shape.

The evidence goes in the **user** message as JSON; the instructions go in the **system** message. Keeping data out of
the instructions makes the prompt reusable and reduces the chance that data is read as an instruction.

## Validate everything the model says
Treat a model reply like a form submitted by a stranger:
- parse strictly; tolerate only a code fence around the JSON;
- check ranges and enums;
- check references against the input (topics, pseudonyms) — this is what stops invented students;
- check content rules (banned labelling phrases, rationale must cite numbers);
- never save what fails; log it instead (`AIExecution.Status = InvalidOutput`, with the reasons).

The same validator runs on a teacher's edited plan, so an edit cannot add a student who was not in the evidence.

## Tests that pin this
`AiAgentTests` (unit): valid plan, invalid JSON, unknown student, real name as a target, unknown topic, banned
phrases (and words that only contain them), too many items, uncited rationale, repair retry, timeout, provider error.
`InsightsAndAiTests` (integration): the prompt sent through the real API contains no name, admission number or school
name; invalid output twice saves nothing.
