# Deployment guide: put the demo online (Neon + Render)

About 20 minutes. You need a GitHub account (you have one) and an email address. Decision record:
[ADR-0014](../02-architecture/adr/0014-deployment-render-neon.md).

> **Fictional data only.** This sets up the public demo. Do not enter real pupils' names or scores in it.

## 1. Create the database (Neon)
1. Open <https://neon.com>, choose **Sign up**, and sign in with GitHub.
2. Create a project. Name: `resultgen-demo`. Postgres version: **18** if offered, otherwise the newest. Region:
   **Europe (Frankfurt)**, the same city as the web service.
3. On the project page choose **Connect**. Switch **Connection pooling off** (database updates at start-up need a direct
   connection), then copy the connection string. It starts with `postgresql://`.
4. Keep it private: it contains the database password. You will paste it once, in step 2.

## 2. Create the web service (Render)
1. Open <https://render.com>, choose **Get started**, and sign in with GitHub.
2. Choose **New**, then **Blueprint**. Give Render access to the `RESULTGEN-AI` repository and select it.
3. Render reads `render.yaml` and asks for these values (leave `PlatformOwner__Email` and `PlatformOwner__Password` empty for the demo):

   | Name | What to paste |
   |---|---|
   | `ConnectionStrings__ResultGen` | the Neon connection string from step 1 |
   | `AI__Gemini__ApiKey` | your Gemini API key |
   | `Seed__DemoPassword` | a **new** password for the demo accounts: 10 or more characters, with a capital letter, a small letter, a number and a symbol |

   Do not reuse a password you use anywhere else: you will give this one to the judges.
4. Choose **Apply** (or **Deploy Blueprint**). The first build takes several minutes.
5. When it says **Live**, open the address at the top (`https://resultgen-ai....onrender.com`).

## 3. Check it
- `https://<your address>/api/health` shows `ok`.
- Sign in as `admin@greenfield.demo` with the demo password. The dashboard shows 40 students.
- As admin, open **Results** and publish JSS 2A. The online database is new, so nothing you did on your PC is in it.
- Sign in as `teacher1@greenfield.demo` and `parent1@greenfield.demo` in private windows.

## 4. For the judges
- Put the address, the three demo emails and the demo password in the Devpost "testing instructions" box.
- The free service sleeps after 15 minutes without visitors. The first page then takes about a minute, so mention it,
  and open the site yourself shortly before judging.

## Updating it
Render deploys again when `main` changes on GitHub and the CI checks pass.

If you created the service as a **Web Service** instead of a Blueprint, Render does not read `render.yaml`. Then add every setting
from the table below yourself under **Environment**, set the health check path to `/api/health` and choose Auto-Deploy "After CI Checks Pass".

## A real installation (not the demo)
Never put real students in the demo. Before any real data, work through
["Before real data"](../06-security/security-and-privacy.md). Then use a **separate** service and an **empty** database:
1. Leave out `Seed__Enabled`, `Seed__DemoPassword` and `Demo__SharedAccounts`. Keep the other settings.
2. Add `PlatformOwner__Email` and `PlatformOwner__Password` (new, 10 or more characters, all four kinds).
3. Deploy, sign in as the owner, then remove `PlatformOwner__Password` and keep `PlatformOwner__Email`. While the password stays in
   the settings, every restart sets it again. Removing the email locks the owner at the next restart.
4. Choose **Add school** and send the link privately to the school's admin. The [user guide](../09-guides/user-guide.md) covers the rest.
5. Use paid plans with backups, and test restoring one. The free plans sleep and can stop.

## Limits of the free plans (checked December 2026)
- Render: 750 hours a month for all free services together; sleeps after 15 idle minutes.
- Neon: 1 GB of storage and 100 compute-hours a month per project; sleeps after 5 idle minutes. When the hours run out,
  the database stops until the next month.

## Settings
| Variable | Demo | Meaning |
|---|---|---|
| `Database__MigrateOnStartup` | `true` | apply database updates when the app starts |
| `Seed__Enabled` | `true` | add the two **fictional** schools. Never on for a real installation |
| `Demo__SharedAccounts` | `true` | nobody can change the demo accounts' password or two-factor sign-in |
| `PlatformOwner__Email`, `PlatformOwner__Password` | (none) | optional for the public demo. The platform owner, who adds schools. Never the demo password. Any other owner account is locked at start-up |
| `ReverseProxy__Enabled` | `true` | trust the proxy's headers. Only when the app cannot be reached any other way |
| `ReverseProxy__ClientIpHeader` | `CF-Connecting-IP` | where the visitor's real address is |
| `RateLimiting__AuthPermitLimit` | `20` | sign-in requests per minute for one address |
| `RateLimiting__AiPermitLimit` | (10) | AI requests per minute for one person |
| `PORT` | set by Render | the port to listen on; 8080 if missing |

## If something goes wrong
| What you see | Likely reason |
|---|---|
| Deploy fails with "Seed:DemoPassword is not set" | the value is missing in Render, under **Environment** |
| Deploy fails while seeding users | the demo password breaks a rule in step 2 |
| "ConnectionStrings:ResultGen ... could not be read" | the Neon string was cut off when copying |
| Sign-in says too many attempts | wait one minute |
| AI requests fail | the free AI service is busy; try again in a few minutes |

## Run the same image on a PC with Docker
```
docker build -t resultgen .
docker run -p 8080:8080 -e "ConnectionStrings__ResultGen=..." resultgen
```
CI builds and starts the image on every push ([ci.yml](../../.github/workflows/ci.yml)): it checks the health address,
the web page, a sign-in and a PDF report card.
