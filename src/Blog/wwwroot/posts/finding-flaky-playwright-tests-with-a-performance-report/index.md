```json meta
{
  "title": "Finding the Real Cause of Flaky Playwright Tests with a Performance Report",
  "lead": "When my Playwright suite started flaking in CI, the failures looked random. Building a lightweight performance report showed me the test environment was saturated, not the tests.",
  "isPublished": true,
  "publishedAt": "2026-12-04",
  "openGraphImage": "posts/finding-flaky-playwright-tests-with-a-performance-report/og-image.png"
}
```

End-to-end tests with [Playwright](https://playwright.dev/) are one of the best ways to build confidence in a web application. They exercise the system the way a user actually experiences it. When a good end-to-end test passes, it tells you a lot more than a unit test can.

The tradeoff is cost. End-to-end tests are slower to run, more expensive to maintain, and harder to keep stable. A suite that covers real workflows across multiple pages, with meaningful setup and teardown, will never have the same tight feedback loop as a unit or integration test suite. That is fine as long as the signal is trustworthy.

The trouble starts when the signal that is supposed to be giving you confidence gets noisy. If a test suite fails often enough for reasons unrelated to the code under test, people stop trusting it. Every flaky failure turns into an investigation. Someone has to explain why the run failed, why the failure is not real, and whether it is safe to ignore. After enough of those conversations, the suite loses the confidence it was supposed to create.

I ran into that problem with the Playwright suite I maintain at [Onspring](https://www.onspring.com/). The test suite itself seemed to start exhibiting flakiness even when tests hadn't be altered or new code had been deployed to the environment under test. But I really didn't have a good way to begin investigating beyond that. I needed some way to collect data during the runs and analyze it in the context of the test results.

## The mystery in CI

The suite had grown large enough that running it with high parallelism was necessary to keep feedback times reasonable. That gave me the throughput I wanted, but it also produced a frustrating pattern: flaky tests and failures that did not point to any obvious change. I saw random `waitForResponse` timeouts, Cloudflare origin timeout errors, and tests hitting the overall test timeout.

Without visibility into how the target web server was behaving, every failure looked plausible. Maybe a selector was brittle. Maybe a wait was missing. Maybe a test depended on timing it should not have depended on. I could spend days chasing individual symptoms and still not know whether I was fixing tests or working around an overloaded environment.

That uncertainty is common with end-to-end suites. The browser side of an end-to-end test is resource intensive, especially in CI runners with limited CPU and memory. You can only push a single runner so far before browser instability becomes its own problem. The usual answer is to parallelize at the runner or machine level.

But the test environment has limits too. Most teams do not run their full end-to-end suite against production, and for good reason. Lower environments are safer, but they rarely match production capacity one to one. If you push too many concurrent test workers against a smaller environment, the environment degrades. When that happens, stable tests start to look flaky.

What I needed was observability from the client perspective. I needed to know how the server was responding during the test run, while the run was happening, with enough detail to separate server saturation from actual test defects.

## Building lightweight telemetry inside Playwright

I did not need a full external APM product to answer this question. Playwright already gives you access to network events through `BrowserContext`. I attached listeners for `requestfinished` and `requestfailed` to every authenticated browser context in the test fixtures.

The collector only runs in CI or when `COLLECT_PERF_METRICS=true` is set locally. It tracks `document`, `xhr`, and `fetch` requests sent to the target instance, normalizes dynamic route segments like numeric IDs and GUIDs, and writes one JSON record per request to per-worker `.ndjson` files.

```typescript
function attachPerfMetricsListeners(
  context: BrowserContext,
  testInfo: TestInfo,
): void {
  fs.mkdirSync(PERF_METRICS_DIR, { recursive: true });
  const metricsFilePath = getMetricsFilePath(testInfo);
  const startWallClock = new WeakMap<Request, number>();
  const isTrackedRequest = (req: Request): boolean =>
    req.url().startsWith(BASE_URL) &&
    TRACKED_RESOURCE_TYPES.has(req.resourceType());

  context.on("requestfinished", (req) => {
    if (!isTrackedRequest(req)) {
      return;
    }
    void recordFinishedRequest(
      req,
      startWallClock.get(req),
      testInfo,
      metricsFilePath,
    );
  });

  context.on("requestfailed", (req) => {
    if (!isTrackedRequest(req)) {
      return;
    }
    appendPerfMetric(metricsFilePath, {
      ts: startWallClock.get(req) ?? Date.now(),
      method: req.method(),
      route: normalizePerfRoute(req.url()),
      status: 0,
      failureText: req.failure()?.errorText ?? "unknown",
      project: testInfo.project.name,
      shard: env.SHARD ?? "local",
      testTitle: testInfo.title,
    });
  });
}
```

Each record includes the timestamp, HTTP method, normalized route, status, time to first byte, total duration, project, shard, test title, and failure text when present. Normalizing routes matters because `/Admin/Survey/123/Edit` and `/Admin/Survey/456/Edit` are the same endpoint from a performance perspective. Grouping them as `/Admin/Survey/:id/Edit` makes the report useful.

## Turning raw metrics into a report

Collecting data is only half the job. I needed a report that made the bottleneck obvious or at the very least serves up the data in a way I can quickly grok, interpet, and make decisions based on it.

After all shards finish, a Node script merges the `.ndjson` files into two artifacts: a self-contained dark mode `perf-report.html` and a machine-readable `perf-summary.json`. I published them alongside Playwright's normal HTML report in CI.

```txt
Playwright workers
  (requestfinished / requestfailed)
              │
              ▼
   per-worker .ndjson metric files
              │
              ▼
   GitHub Actions artifact merge
              │
              ▼
 scripts/generatePerfReport.mjs
              │
     ┌────────┴────────┐
     ▼                 ▼
perf-report.html   perf-summary.json
```

The report focuses on a few signals that matter when you are trying to diagnose flakiness:

- **Time to first byte (TTFB):** how long the server took to start responding. This is the primary signal for backend or environment saturation.
- **Percentiles, not just averages:** median (`p50`) shows the typical request, while upper percentiles expose tail latency. A healthy median with a bad tail is a classic sign of queueing under load.
- **Active shards and throughput over time:** if latency spikes while concurrency is high and falls when shards finish, that points to saturation.
- **Early vs. late drift:** comparing early median latency to late median latency for an endpoint helps distinguish saturation from progressive degradation. Negative drift as shards finish suggests recovery. Positive drift while concurrency stays steady suggests a deeper problem.
- **Server errors vs. client cancellations:** browser-aborted requests are not the same thing as server failures, and counting them together makes the error rate misleading.

## The aha moment: too much parallelism

The first report interestingly enough gave me the answer I needed and had suspected all along.

With the higher shard count, the median TTFB looked fine. However, the tail did not. Tail latency climbed into the seconds, the slowest requests ran long enough to trigger Cloudflare origin timeouts, and the error rate was noticeable. The suite was spending lots of time waiting on the server.

The most important clue was the early vs. late drift. On one heavy endpoint, the median response time dropped sharply as shards finished and concurrency fell. That pattern pointed directly at concurrency saturation. The server was recovering when load went down.

I reduced the shard count and ran the suite again.

| Signal              | Higher parallelism | Lower parallelism     |
| ------------------- | ------------------ | --------------------- |
| Median TTFB         | healthy            | healthy               |
| Tail TTFB           | severely degraded  | much lower and stable |
| Gateway timeouts    | present            | gone                  |
| Load-induced flakes | present            | gone                  |
| Total run time      | shorter            | longer                |

The run took longer, but the tail latency improved significantly, the gateway timeouts went to zero, and the same tests that were looking flaky no longer did. Sure the tests took longer to run, but when we are already talking in minutes I'd much rather have the run take longer, but give me a strong and more consistent signal than one that erodes confidence.

## Fixing the real bugs that remained

Once the server noise was gone, the remaining failures were much easier to trust. They were indeed problems in the tests or in shared infrastructure, not the symptoms of an overloaded environment.

One failure came from a missing inner timeout in a `Retry.until` check. The assertion inherited the full CI expect timeout, so the retry loop never got a chance to run a second time. I fixed that by giving the retryable check a short inner timeout and making the surrounding workflow more explicit.

Another failure came from an unconditional `waitForResponse`. The test assumed a specific API request would always fire after saving campaign settings. The application code only fired that request when certain fields changed. Once I inspected the real behavior, the fix was to wait only when the request should actually happen.

I also found dropdown timing issues where async rebinds made option clicks flaky. Wrapping the open and select sequence in `Retry.until` with a short timeout made those interactions stable without adding arbitrary sleeps.

At the infrastructure level, I widened transient navigation retry in the shared `BrowserActions` so brief `502`, `503`, and `504` responses during `goto` or `reload` would back off and retry. Because every browser interaction flowed through that shared adapter, the fix applied across the suite.

Finally, I isolated a large upload test behind a `@serial` tag and ran it in a dedicated job with limited parallelism. That kept it from colliding with the rest of the suite and hitting hard timeout limits under load.

## The `net::ERR_ABORTED` discovery

The first version of the report showed me something else. A clean run still showed hundreds of "errors," which did not match what I was seeing. When I added an error breakdown panel, the reason became much easier to see that most of those errors were `net::ERR_ABORTED`.

Those were browser cancellations, not server failures. They happened when a file download used `Content-Disposition: attachment`, when a background heartbeat was cancelled during context teardown, or when background grid requests were cancelled during navigation. They looked like failures in a naive count, but they did not represent the thing we actually care about which is server health.

After separating client cancellations from server and network errors, the real server error rate in a clean run was tiny. That change made the report much more honest. It also made future investigations faster because I could ignore browser lifecycle noise and focus on actual service problems.

## The final result

After tuning concurrency, fixing the deterministic test issues, and cleaning up the report's error classification, I reached consecutive full CI runs where the entire suite passed with no unexpected failures, no flaky tests, and no skipped tests. The performance report settled into a healthy range, with a steady median response time and a much calmer tail.

The important outcome was not just a green run though. It was confidence in why the run was green and being able to count on it not being green being something meaningful to respond to.

## Why this kind of report matters

Stable tests and resilient tests are not the same thing as a stable test environment. You can write good Playwright tests, use web-first assertions, avoid sleeps, and still watch your suite flake if the environment cannot handle the concurrency you throw at it.

For end-to-end suites, observability has to include the server's point of view as seen by the client. A simple performance report gives me that. It helps me choose the right level of parallelism, separate infrastructure noise from actual defects, and protect the signal that my test suite is supposed to provide.

If your Playwright suite is flaky in CI, it is worth asking a simple question before you rewrite another test: is the test failing, or is the environment telling you it has had enough?
