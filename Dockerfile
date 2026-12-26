# ResultGen AI: one image with the API and the web app (ADR-0014).
# docs/07-operations/deployment-guide.md explains each stage and how to run it.

# 1. Web app: React to plain HTML, CSS and JavaScript.
FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# 2. API. The project files are copied first, so packages are downloaded again only when they change.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /repo
COPY global.json Directory.Build.props ./
COPY src/ResultGen.Core/ResultGen.Core.csproj src/ResultGen.Core/
COPY src/ResultGen.Infrastructure/ResultGen.Infrastructure.csproj src/ResultGen.Infrastructure/
COPY src/ResultGen.Api/ResultGen.Api.csproj src/ResultGen.Api/
RUN dotnet restore src/ResultGen.Api/ResultGen.Api.csproj
COPY src/ src/
RUN dotnet publish src/ResultGen.Api/ResultGen.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# 3. What actually runs: the ASP.NET runtime only, without SDK, Node or source code, as a normal user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot
USER $APP_UID
# Render sets PORT; without it the app listens on 8080.
EXPOSE 8080
ENTRYPOINT ["dotnet", "ResultGen.Api.dll"]
