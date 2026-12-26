# Prompt strategy

Prompts are versioned files in `src/ResultGen.Core/Ai/Prompts` (for example `teacher-intervention.v1.md`), built into the program.
Every execution stores its prompt version. A change in meaning gets a new version; `assessment-intelligence` is at v2.

## How a prompt is built
1. **The instructions** say what the agent may do, what it may not claim, and the exact JSON it must return.
2. **The evidence** is computed by our code: percentages, topics, counts and codes such as `S-104`. No names.
3. **The reply** is parsed and checked by a validator in C#. Anything unknown, missing or out of range is refused.
4. **One repair:** the validator's errors go back once. A second failure is an error the person sees, never a saved draft.

## Rules the prompts share, where they apply
- Use only the evidence given. Do not calculate, guess a cause or diagnose a child.
- No labels such as "lazy" or "weak student". The validator checks for banned phrases as well.

The rules that matter are enforced in code, because a prompt is a request and not a guarantee.

**Text from people** (a test title, a question, a photographed sheet) could hold a hidden instruction. The prompts do not warn about this yet.
What limits the harm today: the model has no tools, its reply must fit a strict form, and a person approves the result.

**Still thin:** prompts were improved by reading outputs, not by comparing versions on a scored set. The saved evaluation covers the
first two agents only.
