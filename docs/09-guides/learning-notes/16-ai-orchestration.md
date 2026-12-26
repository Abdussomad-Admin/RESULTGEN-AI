# Learning note 16: AI orchestration

## What it is
An orchestrator is the part that decides **which agent runs when**. Think of a kitchen: the chef who calls out the orders does
not cook every dish, but knows that the rice must be ready before the plate goes out.

## A workflow is a graph
Each step says what it waits for. In a class review, Performance Analysis and Learning Gap Detection both wait only for
Assessment Intelligence, so they run **at the same time**. Teacher Intervention waits for both. Such a graph must have no
loops: if A waits for B and B waits for A, nothing can ever start, so the engine refuses it.

## Why the orchestrator is not an AI
The order never needs creativity. Plain C# always gives the same order, costs nothing and can be tested. The AI is used
only where words are needed.

## Three rules worth remembering
1. **Pass records, not prose.** The next agent gets `GapDetection` (a C# record we computed), never the previous agent's sentences.
2. **Check every number.** `AgentText.OnlyNumbersFrom` rejects a reply with a number that is not in the evidence.
3. **Fail in small pieces.** If the AI is busy, the figures are still shown and the step is marked Partial.

## How we test "at the same time"
Not with a stopwatch, which fails at random on a slow PC. In the test, each of the two steps waits until the other has
started. If they ran one after the other, the test would never finish.

## Where to look
`WorkflowEngine.cs` (the graph), `OrchestrationService.cs` (the workflows), `OrchestrationTests.cs` (the proof), and
[ADR-0015](../../02-architecture/adr/0015-central-ai-orchestrator.md).

## Try it yourself
In `WorkflowEngineTests`, add a step that waits for two steps where one of them fails. What status should it get with
`needs`, and what with `after`?
