# Learning note 15: continuous integration (CI)

## What it is
A computer at GitHub checks every push: `.github/workflows/ci.yml`. It starts from an empty machine, so it also finds "I
forgot to commit that file" and "it only works on Windows" (GitHub's machine runs Linux).

## Our three jobs run at the same time
| Job | Checks |
|---|---|
| API build and tests | builds with warnings as errors, unit tests, integration tests on a real PostgreSQL 18 |
| Web build | lint, TypeScript and the production build |
| Docker image | builds the image, starts it as Render does, signs in and downloads a PDF |

## Service containers
`services: postgres` starts a throwaway database next to the job. Its password is in the file on purpose: the database is
empty and disappears after the run. A real password goes in a secret store, never in the file.

## What CI does not run
Tests that call the real AI. They need a key, cost quota, and fail when the AI is busy. A check that fails at random soon
gets ignored, so those tests are opt-in on a developer's PC.

## CI and CD
CI answers "is this change good?". CD (continuous delivery) puts good changes online. Render deploys `main` only after
these checks pass (`autoDeployTrigger: checksPass`).

## Try it yourself
The test job sets `RESULTGEN_TEST_CONNECTION`. Find where the tests read it. What happens to the PostgreSQL tests when it
is missing?
