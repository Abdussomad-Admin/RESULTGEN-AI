# Learning note 14: Docker images

## The problem it solves
"It works on my PC" because my PC has the right .NET, the right Node and the right settings. A **Docker image** packs the
app with everything it needs. A **container** is that image running.

## Our Dockerfile has three stages
1. **web**: Node turns React code into plain files.
2. **api**: the .NET SDK compiles the API.
3. **final**: only the ASP.NET runtime, the compiled API and the web files. No SDK, no Node, no source code.

Smaller is not just faster to download: what is not in the image cannot be attacked.

## Why the project files are copied before the code
Docker remembers the result of each line. Packages change rarely and code changes often. By copying only the `.csproj`
files first, `dotnet restore` is reused until a package really changes.

## Rules we follow
- **No secrets in the image.** `.dockerignore` keeps local settings out; real values arrive as environment variables.
  `ConnectionStrings__ResultGen` (two underscores) is `ConnectionStrings:ResultGen` in .NET.
- **Not root.** `USER $APP_UID` runs the app as a normal user.
- **Nothing important on the container's disk.** It is wiped at every restart. That is why the sign-in keys moved to the
  database.

## Try it yourself
Why would `COPY . .` as the first line make every build slow, even after changing one word in a page?
