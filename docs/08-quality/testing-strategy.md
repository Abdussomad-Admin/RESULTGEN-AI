# Testing strategy

| Layer | What it proves | How |
|---|---|---|
| Unit tests (286) | Marks, grades, ranks, mastery, progress, validators, file reading | Pure code, no database, a few seconds |
| Integration tests (112) | Permissions, separate schools, saving, migrations, AI jobs | The real API with a real PostgreSQL and a scripted AI model |
| Web | Types, lint rules and the production build | `npm run lint`, `npm run build` |
| Container | The image starts, signs in and makes a PDF | CI, on every push |
| Opt-in (6) | The real AI model, its evaluation, speed | Run by hand; they need a key or minutes of a free computer |

Rules:
- A test database is created for the run and is never the development or demo database.
- The normal tests never call the AI service. The scripted model can answer, be busy or answer nonsense.
- A bug gets a test that fails first. A test is not skipped or deleted to make a run green.
- `main` changes only after CI passed on the same commit.

**Still thin:** no automated browser tests (each feature was tried in a real browser by script before release), no
accessibility audit, no outside security test and no percentage of code covered.
