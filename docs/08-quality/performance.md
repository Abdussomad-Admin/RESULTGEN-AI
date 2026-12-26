# Performance measurement

**Status:** One request at a time measured 24 December 2026, many people at once 26 December. Raw output: [perf-results](perf-results/).

**Hardware:** the development laptop. Dell Latitude 5490, Intel Core i5-8250U (4 cores, 8 threads), 8 GB RAM, Samsung
NVMe SSD, Windows 11, PostgreSQL 18.7 on the same machine.
**Data:** one fictional school, 1,000 students, 25 classes of 40, 5 subjects, 40,001 topic scores.
**Method:** Release build, one request at a time after one warm-up request (publishing has no warm-up), through the
in-memory test server: sign-in cookie, permissions, SQL, calculation and JSON are included; network and browser are not.

| Request | Samples | p50 | p95 |
|---|---|---|---|
| Admin dashboard: summary | 30 | 19 ms | 36 ms |
| Admin dashboard: learning cards (all 125 class-subjects) | 10 | 205 ms | 274 ms |
| Teacher dashboard: learning cards | 20 | 31 ms | 35 ms |
| Student list, first page | 30 | 6 ms | 10 ms |
| Class results, calculated live | 50 | 16 ms | 24 ms |
| Class insights, one subject (admin) | 50 | 19 ms | 26 ms |
| Student insights, all subjects | 30 | 36 ms | 72 ms |
| Publish one class (calculate and freeze) | 25 | 136 ms | 219 ms |
| Report card PDF | 20 | 25 ms | 28 ms |

NFR-5 asks for pages under 500 ms and one class of 40 calculated in under 2 s. Every request measured here meets that
on the server side, on 25 times the students of one demo school.

## What the measurement changed
The first run found one slow request: the admin learning cards took **1,161 ms** (p50), because they ran several
queries for each of the 125 class-subject pairs. Loading everything in a fixed number of queries brought that to
**205 ms**. An integration test checks that the cards still agree with each class's own insights page.

## Three schools and up to 100 people at once
Measured 26 December 2026 on the same laptop ([raw output](perf-results/2026-12-26-1648-load.md)): 3 schools, 3,000 students, 75 classes. Each person opens a
random page, waits about a second and opens the next, for 20 seconds.

| Request | p95 with 50 people | p95 with 100 people |
|---|---|---|
| Dashboard summary | 201 ms | 131 ms |
| Teacher learning cards | 765 ms | 170 ms |
| Results page of a class | 111 ms | 52 ms |
| Student list | 30 ms | 38 ms |
| One student's progress | 1,039 ms | 321 ms |
| Report card PDF | 172 ms | 130 ms |
| **All requests** | 900, none failed | 1,842, none failed |

The run with 50 came first, straight after start-up. That is probably why it is slower: the code and caches were still cold. Expect the
first minutes after a restart to look like the middle column.

Importing a file with 2,000 students, the most one file may hold: 0.1 s to check and 0.8 s to save.

## What this does not show
- **The live host.** Its free server is much smaller than this laptop and its database is in another place. Nothing was load-tested there.
- 10,000 students: the laptop had about 1 GB of memory free, so the run used 3,000.
- Network time and browser rendering. The people were simulated inside the test program, sharing 6 accounts, not with a separate tool such as k6.
- Many AI requests at once. One worker handles them one after another.

## Run it again
Creates and then drops its own database, `resultgen_perf`:

```powershell
$env:RUN_PERF="1"; dotnet test tests/ResultGen.IntegrationTests -c Release --filter Measure_; Remove-Item Env:RUN_PERF
```
