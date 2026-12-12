```json meta
{
  "title": "Migrating 1,600+ Playwright Tests to the Screenplay Pattern",
  "lead": "Page Object Models work fine until your test suite grows to hundreds of classes and over a thousand tests. Here is how I migrated our enterprise Playwright suite to a functional Screenplay architecture with strict monorepo boundaries and AST guardrails.",
  "isPublished": true,
  "publishedAt": "2026-12-01",
  "openGraphImage": "posts/migrating-playwright-from-pom-to-screenplay/og-image.jpg"
}
```

When you start building an end-to-end test suite in [Playwright](https://playwright.dev/), the Page Object Model (POM) is most often the default recommendation. You wrap a page in a class, expose locators as properties, add a few action methods like `createApp()` or `save()`, and wire those classes into Playwright fixtures. For the first few dozen tests, the approach works well.

After a couple of years, our end-to-end suite for [Onspring](https://www.onspring.com/) had grown to well over 1,000 tests across more than 90 spec files. At that scale, the cracks in my Page Object Model were slowing down how quickly I could write, debug, and maintain tests.

I recently completed a full migration of that suite (**810 changed files, +43,785 / -35,690 lines**) from a traditional Page Object and Component Object Model to a functional **Screenplay Pattern** backed by monorepo workspace boundaries and AST guardrails. The migration changed how our tests read, how reliable they are in CI, and how safely both humans and AI coding agents can work in the repository.

Here is why my Page Objects broke down, what I replaced them with, and the payoffs I saw before the migration was even finished.

> [!NOTE]
> If you are like me and like to look at code you can find the PR where the migration was merged to master [here](https://github.com/StevanFreeborn/OnspringEnd2EndTests/pull/335).

## Where Page Objects broke down at scale

In theory, a Page Object encapsulates a page's UI structure so your tests only care about user workflows. In practice, most web applications these days do not neatly divide into isolated pages. They have shared navigation headers, slide-out drawers, nested iframe dialogs, data grids, and multi-tabbed admin modals. And a lot of user workflows span all those things and more.

Over time, our `pageObjectModels/` and `componentObjectModels/` directories accumulated hundreds of classes that shared the same problems.

- Bloated Classes => An `AppAdminPage` or `ReportPage` had to know about every tab, modal, button, and edge case on that screen. Classes grew to hundreds of lines that mixed locators, wait logic, navigation, and assertions.

- Leaky abstractions => Because every page object held a public `readonly page: Page` reference and exposed raw Playwright `Locator` properties, specs constantly reached past the page objects. If a helper did not quite do what a test needed, I would write `await appAdminPage.page.waitForLoadState()`, chain `.locator().getByRole('row').first()` directly in the test, or call `appAdminPage.generalTab.editGeneralSettingsModal.statusSwitch.click()`.

- Poor discoverability => When a new engineer or an AI coding agent needs to write a test that creates a user, assigns them to a role, and verifies permissions on an app, the codebase offered no clear path. The author had to decide whether to inject `AddUserAdminPage`, `EditUserAdminPage`, and `UsersSecurityAdminPage` into the test fixture or hunt for a helper function buried elsewhere.

The following example from `tests/app/app.spec.ts` shows how much setup noise and property chaining leaked into the spec before the refactor:

```typescript
// Before (Page Object Model)
test("Give app administration permissions to specific users", async ({
  adminHomePage,
  sysAdminPage,
  appAdminPage,
}) => {
  const appName = FakeDataFactory.createFakeAppName();
  const newUser = UserFactory.createNewUser(UserStatus.Inactive);
  appsToDelete.push(appName);
  const usersToDelete = [newUser.username];

  await test.step("Create user that will be given admin permissions", async () => {
    const addUserAdminPage = new AddUserAdminPage(sysAdminPage);
    const editUserAdminPage = new EditUserAdminPage(sysAdminPage);
    await addUserAdminPage.addUser(newUser);
    await addUserAdminPage.page.waitForURL(editUserAdminPage.pathRegex);
  });

  await test.step("Create the app whose administration permissions will be changed", async () => {
    await adminHomePage.createApp(appName);
  });

  await test.step("Give app admin permissions to user", async () => {
    await appAdminPage.generalTab.editAdminSettingsLink.click();
    await appAdminPage.generalTab.editGeneralSettingsModal.selectAdminPermissions(
      "Private",
    );
    await appAdminPage.generalTab.editGeneralSettingsModal.selectUser(
      newUser.fullName,
    );
    await appAdminPage.generalTab.editGeneralSettingsModal.save();
  });

  await test.step("Verify app admin permissions were given to user", async () => {
    await expect(appAdminPage.generalTab.adminPermissions).toHaveText(
      "Private",
    );
    await expect(appAdminPage.generalTab.adminUsers).toHaveText(
      newUser.fullName,
    );
  });

  await test.step("Delete user", async () => {
    const usersSecurityAdminPage = new UsersSecurityAdminPage(sysAdminPage);
    await usersSecurityAdminPage.deleteUsers(usersToDelete);
  });
});
```

When a convenience method did not exist on the Page Object, the spec became a step-by-step script of UI mechanics:

```typescript
// Before: UI mechanics leaking directly into the spec
await test.step("Create the copy of the app", async () => {
  await adminHomePage.page.waitForLoadState();
  await adminHomePage.adminNav.adminCreateButton.hover();
  await expect(adminHomePage.adminNav.adminCreateMenu).toBeVisible();
  await adminHomePage.adminNav.appCreateMenuOption.click();

  await expect(adminHomePage.createAppDialog.copyFromRadioButton).toBeVisible();
  await adminHomePage.createAppDialog.copyFromRadioButton.click();
  await adminHomePage.createAppDialog.copyFromDropdown.click();
  await adminHomePage.createAppDialog.getAppToCopy(appName).click();
  await adminHomePage.createAppDialog.continueButton.click();

  await expect(adminHomePage.createAppModal.nameInput).toBeVisible();
  await expect(adminHomePage.createAppModal.nameInput).toHaveValue(
    expectedAppCopyName,
  );
  await adminHomePage.createAppModal.saveButton.click();
});
```

When a modal or dropdown changed in Onspring, I had to hunt down dozens of specs that poked directly at its internal locators.

## Adapting the Screenplay Pattern for Playwright

The Screenplay Pattern inverts the model. Instead of organizing code around **Pages** that own both locators and actions, you organize code around **Actors** (who uses the system), **Abilities** (what tools they have), **Tasks** (what business actions they perform), **Questions** (what state they query), and **Targets** (where elements live on screen).

```txt
Actor ("Who")
  │
  ├── Has Abilities (e.g., BrowseTheWeb)
  │     └─ Encapsulates the driver (Playwright Page)
  │
  ├── Performs Tasks ("What happens")
  │     └─ Composable functions of user intent
  │
  ├── Asks Questions ("What is the state")
  │     └─ Extracts derived or non-DOM data
  │
  └── Uses Targets ("Where")
        └─ Stateless locator functions
```

Classical implementations of Screenplay, such as Serenity/JS or Serenity BDD, often create a separate class for every low-level interaction (`Click.on(button)`, `Enter.theValue(text).into(input)`). I wanted to avoid that ceremony. Playwright locators already auto-wait, its `expect` matchers already retry, and TypeScript has first-class functions.

I came up with a functional adaptation of Screenplay tailored to TypeScript and Playwright. The entire core abstraction in `packages/screenplay` is a minimal number of lines of code with no external dependencies:

```typescript
export type Ability = {
  readonly name?: string;
};

export type AbilityType<T extends Ability = Ability> = abstract new (
  ...args: never[]
) => T;

export type Task<TActor extends Actor = Actor> = (
  actor: TActor,
) => Promise<void>;

export type Question<TActor extends Actor = Actor, TAnswer = unknown> = (
  actor: TActor,
) => Promise<TAnswer>;
```

In this model, a **Task** is a higher-order function executed through `await actor.attemptsTo(...)`. A **Question** is a function executed through `await actor.asks(...)`. A **Target** is a stateless function that resolves a Playwright locator from a `Page`. Low-level browser actions and web-first assertions live on the actor's `BrowseTheWeb` ability, exposed as `actor.browse()`.

The same tests from `tests/app/app.spec.ts` read differently after the migration:

```typescript
// After (Screenplay Pattern)
test("Give app administration permissions to specific users", async ({
  sysAdminActor,
}) => {
  const appName = FakeDataFactory.createFakeAppName();
  const newUser = FakeDataFactory.createFakeUser("Inactive");
  appsToDelete.push(appName);
  const usersToDelete = [newUser.username];

  await test.step("Create user that will be given admin permissions", async () => {
    await sysAdminActor.attemptsTo(UserTasks.create(newUser));
  });

  await test.step("Create the app whose administration permissions will be changed", async () => {
    await sysAdminActor.attemptsTo(AppTasks.create(appName));
  });

  await test.step("Give app admin permissions to user", async () => {
    await sysAdminActor.attemptsTo(
      AppTasks.setAdminPermissions("Private", { user: newUser.fullName }),
    );
  });

  await test.step("Verify app admin permissions were given to user", async () => {
    await sysAdminActor
      .browse()
      .check(AppDetailTargets.generalTab.adminPermissions)
      .hasText("Private");

    await sysAdminActor
      .browse()
      .check(AppDetailTargets.generalTab.adminUsers)
      .hasText(newUser.fullName);
  });

  await test.step("Delete user", async () => {
    await sysAdminActor.attemptsTo(UserTasks.deleteUsers(usersToDelete));
  });
});
```

Copying an app through the header becomes a single composable task:

```typescript
await test.step("Create the copy of the app", async () => {
  await sysAdminActor.attemptsTo(
    AppTasks.copyViaHeader(appName, expectedAppCopyName),
  );
});
```

The test no longer instantiates three different page objects to create and delete a user. An actor named `sysAdminActor` attempts `UserTasks.create(newUser)` and `AppTasks.setAdminPermissions(...)`, then checks `AppDetailTargets` with web-first retrying assertions.

A Question can also return a new `WebActor` bound to a newly opened tab. For example, previewing a survey campaign in test mode creates a second actor for the public page:

```typescript
await test.step("Open the test campaign view and verify test mode banner and question", async () => {
  const testActor = await sysAdminActor.asks(
    SurveyCampaignQuestions.openTestCampaign(campaign.name),
  );

  try {
    await testActor
      .browse()
      .checkPage()
      .hasUrl(PublicSurveyPageTargets.testPathRegex);

    await testActor
      .browse()
      .check(PublicSurveyPageTargets.testModeBanner)
      .hasText(PublicSurveyPageTargets.testModeBannerText);

    await testActor
      .browse()
      .check(PublicSurveyPageTargets.questionText(question.questionText))
      .isVisible();
  } finally {
    await testActor.browse().close();
  }
});
```

## Strict downward layers with monorepo packages

Separating Targets, Tasks, and Questions solves the bloated Class problem, but a flat `src/` folder can still lead to circular imports and boundary leaks.

To keep boundaries firm, I split the supporting codebase into five npm workspace packages under `packages/` with a strict downward dependency flow:

```txt
[ tests/ ] (Test Specs)
    │
    ▼
[ fixtures/ ] (Fluent Fixture Builders & Persona Setup)
    │
    ▼
[ packages/onspring-ui ] ──────────► [ packages/onspring-models ]
(Targets, Tasks, Questions, Controls)  (Domain Models & FakeDataFactory)
    │                                          ▲
    ▼                                          │
[ packages/screenplay-playwright ] ────────────┘
(WebActor, BrowseTheWeb, BrowserActions, TargetAssertions, Retry)
    │
    ▼
[ packages/screenplay ]
(Core Actor, Ability, Task, Question primitives)
```

Each package has a clear responsibility and compiler constraints:

- `packages/screenplay` => contains the core `Actor`, `Ability`, `Task`, and `Question` types. It has no external dependencies and no Playwright imports.
- `packages/screenplay-playwright` => contains the Playwright adapter. It knows how to drive Playwright and nothing about Onspring.
- `packages/onspring-models` => contains domain models, string union UI labels, and `FakeDataFactory`.
- `packages/onspring-ui` => contains Onspring-specific `*.targets.ts`, `*.tasks.ts`, `*.questions.ts`, and reusable widget task modules.
- `packages/testing-services` => contains services for offline and external integrations like email polling, file parsing, SFTP uploads, and DNS checks.

For `screenplay`, `screenplay-playwright`, `onspring-models`, and `onspring-ui`, I set `"types": []` in `tsconfig.json` and required explicit `.js` extensions on relative ESM imports. This means the compiler rejects any accidental imports of Node's `fs`, `path`, `process.env`, or root `env.ts` configuration inside the UI or model layers.

## Enforcing architecture automatically

If you have worked with AI coding agents or on a growing engineering team, you know that an `ARCHITECTURE.md` file is only half the battle. If an escape hatch exists, someone will eventually use it when a test fails late in the day.

I wanted the architecture to enforce itself as much as possible.

First, `WebActor` and `BrowserActions` fully encapsulate Playwright's `Page` and `Locator`. `WebActor` exposes no `.page` property. Specs and fixtures interact only through `actor.attemptsTo(...)`, `actor.asks(...)`, and `actor.browse().check(...)`.

Second, because assertions use `await actor.browse().check(target).isVisible()` instead of `await expect(locator).toBeVisible()`, I registered every `TargetAssertions` and `PageAssertions` method in `eslint.config.mjs` under `playwright/expect-expect`'s `assertFunctionNames`. ESLint still flags tests that forget an assertion and we run ESLint with `--max-warnings 0`.

Third, I added a TypeScript AST verification stage (`architecture:guardrails`) to our verification CLI. It parses each UI test spec and fixture file with the TypeScript compiler API and audits the syntax tree:

```typescript
const FORBIDDEN_CALL_METHODS = new Set([
  "locator",
  "getByRole",
  "getByLabel",
  "getByText",
  "getByPlaceholder",
  "getByTitle",
  "getByTestId",
  "frameLocator",
]);
```

On every verify run, the AST check enforces these rules:

- No raw Playwright selector calls appear in `tests/` or `fixtures/`. All selector expressions belong in `*.targets.ts`.
- No raw `page.*` manipulation** or `test.only` calls slip into specs or fixtures.
- No `networkidle` waits or `waitForTimeout()` calls appear in specs.
- Every module inside `packages/onspring-ui/src/` is re-exported through the package barrel `index.ts`, and every internal package import uses explicit `.js` ESM specifiers.

This means when someone writes a test and tries to call `.getByRole()` inside a `.spec.ts` file, the guardrail reports the exact file and line number before a browser launches.

## The payoffs showed up before I finished

A refactor of 810 files is a large investment, but the migration proved its value before it was complete.

### Hardening all 1,673 tests in a single file

Every browser interaction in the repository now flows through `BrowserActions` in `packages/screenplay-playwright/src/index.ts`. This gives the suite a single chokepoint for browser resilience.

During full-suite regression passes against our test environments, I occasionally saw transient `502`, `503`, or `504` gateway responses when target instances were under heavy load. I also saw occasional flakiness when dragging legacy jQuery UI layout elements across drop zones.

In the old POM codebase, fixing those issues across all specs would have required auditing hundreds of `page.goto()` and `dragTo()` calls scattered across page objects. In the Screenplay architecture, I added transient navigation retry with a backoff to `BrowserActions.goto()` and `BrowserActions.reload()`, and a stepped mouse drag loop with drop-indicator verification to `BrowserActions.dragWithMouse()` in one file:

```typescript
const TRANSIENT_NAV_STATUS_CODES = new Set([502, 503, 504]);
const NAV_RETRY_DELAYS_MS = [2_000, 5_000, 10_000, 15_000];

private async navigateWithTransientRetry(
  action: () => Promise<Response | null>,
  label: string
): Promise<void> {
  const maxAttempts = NAV_RETRY_DELAYS_MS.length + 1;
  let lastStatus: number | undefined;
  let lastUrl = label;

  for (let attempt = 1; attempt <= maxAttempts; attempt++) {
    const response = await action();
    const status = response?.status();
    if (response) {
      lastUrl = response.url();
    }

    if (status === undefined || !TRANSIENT_NAV_STATUS_CODES.has(status)) {
      return;
    }

    lastStatus = status;

    if (attempt < maxAttempts) {
      await new Promise(resolve => setTimeout(resolve, NAV_RETRY_DELAYS_MS[attempt - 1]));
    }
  }

  throw new Error(
    `Navigation to ${lastUrl} failed after ${maxAttempts} attempts with HTTP ${lastStatus}.`
  );
}
```

Now all tests inherited that resilience without changing a bunch of specs.

### Version branching in a few lines

Around the same time, an upcoming platform release (v38) updated several security permission labels across the UI. Report security options changed from `'Private to me'` / `'Private by Role'` to `'Private'` / `'Rule-Based'`, and field and layout security options changed from `'Private by Role'` to `'Role-Based'`.

In the old architecture, where string literals and locators were duplicated across specs and page objects, maintaining a release branch alongside `master` was painful. Because domain types now live in `packages/onspring-models` and selectors and workflows are centralized in `packages/onspring-ui`, the entire diff between `master` and `releases/version-38` across the repository came down to a few files and a dozen changed lines, with no changes to any specs.

## Conclusion

When the migration merged, all **1,673 out of 1,673 tests** passed in CI with **0 failures** and **0 flaky retries** across consecutive full runs.

Page Object Models are not bad. For a small project, they remain a quick way to get started. As an end-to-end suite grows into a critical platform asset, treating UI automation as a layered software architecture pays off. Splitting responsibilities into Actors, Tasks, Questions, and Targets, then backing those boundaries with workspace packages and AST guardrails, turned an existing test repository into a codebase that is easier to read, predictable for authors to navigate, and much more pleasant to maintain.
