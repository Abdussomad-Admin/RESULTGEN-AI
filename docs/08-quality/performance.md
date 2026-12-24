# Performance measurement

**Status:** Measured 24 December 2026. Raw output: [perf-results](perf-results/).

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

## What this does not show
Many users at once, larger schools, a remote database, network time or browser rendering. No claim is made about them.

## Run it again
Creates and then drops its own database, `resultgen_perf`:

```powershell
$env:RUN_PERF="1"; dotnet test tests/ResultGen.IntegrationTests -c Release --filter Measure_a_school; Remove-Item Env:RUN_PERF
```
