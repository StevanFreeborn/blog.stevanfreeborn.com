```json meta
{
  "title": "Building Stagehand: A Harness-Agnostic CLI for AI-Assisted E2E Test Authoring",
  "lead": "I wanted AI to help me write Playwright tests without taking me out of the driver's seat. Stagehand is the repo-specific CLI I built to make that possible.",
  "isPublished": true,
  "publishedAt": "2026-12-02",
  "openGraphImage": "posts/building-stagehand-a-cli-for-ai-assisted-e2e-authoring/og-image.png"
}
```

I am the only person responsible for writing and maintaining our automated end-to-end test suite at [Onspring](https://www.onspring.com/). I also do a lot of other work as a quality engineer. That creates a familiar tension. Test automation is important, but urgent work has a way of taking the day.

I still wanted to keep making progress on the suite, even when I did not have a long block of time to sit down and write every line myself. At the same time, I enjoy writing code. I did not want an AI workflow that pushed me out of the process. I wanted something that helped me move faster while keeping me responsible for the result.

That is why I built **Stagehand**, a harness-agnostic CLI and test-authoring orchestrator for our Playwright repository.

## Why I did not build a harness

There are already plenty of good coding harnesses and agent CLIs. Building another one would not have solved the real problem.

The problem was not the model's ability to write code in isolation. The problem was giving the model the right context, the right constraints, and the right feedback loop for this repository. Our suite has its own architecture, conventions, fixtures, domain models, and verification rules. A general coding agent can work in that environment, but it needs guardrails.

I started to think about the LLM less like an autonomous tester and more like two useful things: a source generator and a fuzzy finder. It is good at drafting code, searching through possibilities, and figuring out plausible UI steps or locators. It is not something I want to trust blindly. The value comes from wrapping that fuzzy generation in deterministic tools that can check the work.

## What Stagehand is

Stagehand lives in `tools/stagehand/` inside our end-to-end test repository. The README describes it as a backstage CLI and harness-agnostic test-authoring orchestrator. That description fits. It does not replace the coding CLI. It prepares the work, gives the coding CLI structured context, and verifies the output.

```txt
Test brief / issue / file / record
              │
              ▼
        Normalize brief
              │
              ▼
     Create isolated worktree
              │
              ▼
  Gather pre-flight context
  (catalog + help search)
              │
              ▼
   Run selected coding CLI
 (explore UI + author tests)
              │
              ▼
   Independent verification
 (build, tests, lint, AST, E2E)
              │
        pass / fail
              │
              ▼
      Commit + report
```

The CLI exposes a small set of commands:

```sh
npm run stagehand -- catalog --domain surveys --json
npm run stagehand -- help-search "public survey campaign"
npm run stagehand -- explore --route /Admin/Survey/12345/Campaigns
npm run stagehand -- verify tests/surveys/publicCampaign.spec.ts --skip-e2e
npm run stagehand -- ingest --issue 123
npm run stagehand -- run --issue 123 --runner opencode --domain surveys
```

Each command exists because I saw agents fail in predictable ways.

## The core authoring loop

The most useful part of Stagehand is the authoring loop. This is the part I reach for when I want help writing or extending a test but still want to control the shape of the solution.

### `catalog` keeps agents from reinventing the wheel

Large test suites accumulate helpers. Ours has targets, tasks, questions, fixtures, models, tags, and shared controls. When an agent does not know those helpers exist, it creates duplicates or reaches for raw Playwright calls.

`catalog` scans the repository and returns a structured inventory of existing building blocks. An agent can ask for survey-related tasks, fixture builders, or tag definitions before it writes anything. I can do the same thing when I am moving quickly and do not want to grep through the whole repo.

That matters because reuse is not just a style preference. In a Screenplay-style suite, reuse keeps tests readable and keeps behavior centralized.

### `help-search` gives platform context

End-to-end tests are not only about selectors. They are also about platform behavior. Before writing an assertion, I want to know how a feature is supposed to work.

`help-search` indexes local platform documentation and returns ranked sections for a query. It gives the agent, or me, a quick way to look up terminology and expected behavior without manually digging through docs.

> [!NOTE]
> I wrote a post about how this local platform documentation gets sourced and generated [here](https://blog.stevanfreeborn.com/grounding-ai-agents-in-local-documentation).

### `explore` grounds selectors in the real UI

This is the command that prevents a lot of bad guesses. Instead of asking a model to invent selectors from memory, `explore` can prepare an authenticated browser session and inspect a real page.

The tool supports a direct Playwright script mode and a CLI-driven mode. In practice, that means an agent can navigate to a route, inspect the DOM, capture accessibility snapshots, and identify stable locators before writing a target file. It turns selector discovery into an observed step instead of a hallucinated one.

### `verify` makes the feedback loop deterministic

The `verify` command is where the "source generator plus deterministic checks" idea becomes concrete. A coding CLI can draft code quickly, but I do not want to babysit every step of the quality gate.

`verify` runs the checks that matter for this repository: package builds, package unit tests, formatting, TypeScript, ESLint with zero warnings, architecture guardrails, and end-to-end tests when requested. It can also return structured JSON, which makes it easy for an agent or script to consume.

The important part is not that the command is clever. The important part is that it is consistent. I do not have to remember whether I rebuilt packages, ran Prettier, or checked the AST guardrails. The gate is encoded in the tool.

## Beyond a single test

The core loop helps when I am authoring one test at a time. Stagehand also has an orchestration layer for larger batches of work.

The `ingest` command normalizes test briefs from several sources, including Markdown, CSV, JSON, YAML, GitHub issues, and records from an internal system. That gives me one common format for work that starts in different places.

The `run` command takes those briefs and coordinates the full workflow. It creates an isolated git worktree, gathers pre-flight context, launches the selected runner, and verifies the result. If verification fails, it can feed the failure details back into another attempt. If the work succeeds, it can commit the changes and optionally open a draft pull request.

For larger batches, Stagehand can use a shared branch. Each passing test can build on the previous commits, which is useful when a set of related tests needs common helpers or fixtures. There is also a resume flow for interrupted runs, so a long batch does not have to start over from the beginning.

This part matters to me because it fits the reality of my schedule. Sometimes I have twenty minutes, not two hours. I can queue up a well-defined batch, let Stagehand handle the repetitive setup and verification, and come back to review the output. I still decide what gets merged.

## Staying in the driver's seat

I do not want AI to quietly take ownership of quality decisions. I want it to make me faster at the parts that are mechanical, repetitive, or exploratory.

Stagehand helps because it keeps the boundaries clear. The coding CLI can propose code. Stagehand can collect context, run deterministic checks, and isolate changes in a worktree. I can review the diff, run the suite, and decide whether the test actually proves what it claims to prove.

That division of labor feels right to me. The model is useful when it is generating candidates and finding likely paths through a UI. The deterministic tools are useful when they tell me whether those candidates hold up. My job is to stay accountable for the final result.

## What I learned

Building Stagehand took time, but it changed how I think about AI-assisted development in a mature codebase. The useful move was not to give an agent more freedom. It was to give it better boundaries.

If you already have strong coding agents available, you may not need a custom harness. You may need a thin, repo-specific layer that turns your conventions into tools. For me, that layer made it possible to keep moving on test automation during the weeks when urgent work would otherwise crowd it out.

The specs Stagehand produced during development and testing were not throwaway demos. I reviewed them, kept the good ones, and merged them into our main branch. That was the point. Not to replace me, but to help me keep shipping quality work.
