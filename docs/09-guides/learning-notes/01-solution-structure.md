# Learning note 01: How the solution is structured, and why

*Day 1, 21 December 2026*

## Why three backend projects instead of one

| Project | Holds | May depend on |
|---|---|---|
| `ResultGen.Core` | The rules of the school: grade bands, totals, positions, topic mastery | nothing of ours |
| `ResultGen.Infrastructure` | How we talk to the outside world: PostgreSQL via EF Core, later the AI provider and PDF generation | Core |
| `ResultGen.Api` | HTTP: controllers, authentication, startup wiring | Core, Infrastructure |

The important part is the arrow direction. Calculating a student's position has nothing to do with
PostgreSQL or HTTP, so that code lives in Core, where it can be unit-tested in milliseconds without a
database. (Update, Day 2: Core services query data through `IResultGenDbContext`, which uses EF Core's
provider-neutral `DbSet` and LINQ. So Core references the `Microsoft.EntityFrameworkCore` package, but
never Npgsql, connection strings or migrations; those stay in Infrastructure.) Infrastructure *implements* things Core needs (for example "save these results"), and the Api
project plugs the two together with dependency injection.

## What project references enforce

A `<ProjectReference>` is a compile-time permission. Core has no reference to Infrastructure, so if
someone uses `ResultGenDbContext`, Npgsql or anything PostgreSQL-specific inside Core, **the build
fails**. The architecture rule is checked by the compiler, not by memory or code review. That matters
under hackathon pressure, when shortcuts are tempting.

Test projects follow the same idea: `UnitTests` references only Core (so unit tests cannot
accidentally need a database), and `IntegrationTests` references Api (it starts the whole app in memory
with `WebApplicationFactory<Program>`). That is why `Program.cs` ends with
`public partial class Program { }`: top-level statements generate an internal `Program` class, and the
test project needs a public type to point at.

## global.json

Pins the .NET SDK used by `dotnet` commands in this folder to 10.0.404. With
`"rollForward": "latestFeature"` a newer 10.0.4xx-or-later feature band is accepted, but an older SDK
(this PC also has 10.0.100) is not. Everyone, including CI, builds with the same compiler.

## Directory.Build.props

MSBuild automatically imports a file with this name from any parent folder of a project. Putting
`TargetFramework`, `Nullable`, `ImplicitUsings` and `LangVersion` there means every project gets the
same settings, and changing them (for example moving to .NET 11) is a one-line change. The individual
`.csproj` files then contain only what is specific to them: references and packages.

## How the Vite proxy avoids CORS in development

Browsers block JavaScript on one *origin* (scheme + host + port) from reading responses from another
origin unless the server sends CORS headers. In development the React app runs on
`http://localhost:5173` and the API on `http://localhost:5033`: different ports, so different origins.

Instead of opening up CORS on the API, `web/vite.config.ts` has `server.proxy['/api']`. The browser
calls `/api/health` on its own origin (5173), and the Vite dev server, which is a Node process and not
a browser, forwards that request to 5033 and passes the response back. As far as the browser knows,
there is only one origin. In production the same effect comes from serving the built frontend and the
API from one host, so the frontend code (`fetch('/api/...')`) never has to change.
