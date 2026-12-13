```json meta
{
  "title": "Sync Playwright Docker Image Versions in GitHub Actions",
  "lead": "Stop manually updating Playwright Docker image versions in GitHub Actions. Use a Node script and local action to pull the exact version from package-lock.json.",
  "isPublished": true,
  "publishedAt": "2026-12-12",
  "openGraphImage": "posts/sync-playwright-docker-image-github-actions/og-image.jpg"
}
```

I think one of the things that most engineers chafe at is having to repeat themselves. It is one of the first things you really become sensitive to when you are learning to write code and build software. If you make a change and that necessitates you also update one or more other files or locations in your repository, especially if the thing you are updating is the same value, you start to wonder why there isn't a single source of truth and why everything isn't derived from that.

I had an issue like this that has been digging at me for the last couple years that I never took the time to address until recently. As part of my work I maintain an already large and growing suite of automated end to end tests that use Playwright as the chosen framework. Lucky for us, the Playwright team continues to be quite active and publish regular releases. I'm sure lots of people will have different opinions on this, but I like to stay up to date with the latest versions of my dependencies in any given project, and Playwright happens to be a pretty crucial one in this case.

Upgrading Playwright itself is often a pretty straightforward task. Kudos to that team for being so diligent at preventing breaking changes while also continuing to add features and fixes that make authoring end to end tests more enjoyable and less painful. However, given the size of our suite, it is necessary to shard the tests across a number of runners in a CI environment. The Playwright team makes this a little more convenient too by publishing images (`[mcr.microsoft.com/playwright](https://mcr.microsoft.com/playwright)`) that you can use for your runners that contain all the dependencies you'd need to run your tests. These images though are versioned just like the main packages the Playwright team publishes.

This is the part that presents a bit of a chore on my end and has bitten me in the foot before when doing this type of Playwright upgrade. It means that whenever I upgrade the Playwright library in the repo, I also have to remember to update the workflows that CI uses so that they are pointing at the correct corresponding container image for that version of Playwright. In my `Playwright_Tests` workflow alone, three different jobs all reference that container image. This though is a smell. It's repeating myself and specifically repeating a specific version value across a set of files. We can fix this though, right? Like I said before, in these cases you've got to ask yourself why there isn't a single source of truth and why we are not making use of that to derive the other values in those other places that need it.

## The Script

I set aside some time this week to address this using a pretty straightforward Node script that parses `package-lock.json`, or falls back to `package.json`, to get the installed version of `@playwright/test` we are using. I only used built-in Node modules here so CI can run it right after checking out the repo without having to run `npm install` first.

```js
export function resolvePlaywrightVersion(repoRoot = process.cwd()) {
  const lockfilePath = path.join(repoRoot, "package-lock.json");
  let rawVersion;

  if (fs.existsSync(lockfilePath)) {
    const lockfile = JSON.parse(fs.readFileSync(lockfilePath, "utf8"));
    rawVersion = lockfile.packages?.["node_modules/@playwright/test"]?.version;
  }

  if (!rawVersion) {
    const packageJsonPath = path.join(repoRoot, "package.json");

    if (fs.existsSync(packageJsonPath)) {
      const packageJson = JSON.parse(fs.readFileSync(packageJsonPath, "utf8"));
      const declared =
        packageJson.devDependencies?.["@playwright/test"] ??
        packageJson.dependencies?.["@playwright/test"];

      if (typeof declared === "string") {
        rawVersion = declared.replace(/^[\^~>=<\s]+/, "").trim();
      }
    }
  }

  if (typeof rawVersion !== "string" || !SEMVER_PATTERN.test(rawVersion)) {
    throw new Error(
      `Unable to resolve a valid @playwright/test version from ${repoRoot} (found: ${JSON.stringify(rawVersion)}).`,
    );
  }

  return rawVersion;
}
```

Once it has the version, it makes sure it looks like valid semver, tacks on the distro suffix to build the full `[mcr.microsoft.com/playwright:v](https://mcr.microsoft.com/playwright:v)<version>-<distro>` image tag, and writes both `version` and `image` to `$GITHUB_OUTPUT` when you pass `--github-output`.

## The Local GitHub Action

Then I created a local GitHub Action in the repo that leverages that script to output and provide that version number and image tag:

```yaml
name: Resolve Playwright image
description: >-
  Resolves the @playwright/test version and matching mcr.microsoft.com/playwright
  Docker image tag from package-lock.json (with package.json fallback).

inputs:
  distro:
    description: Linux distribution suffix for the Playwright container image tag.
    required: false
    default: "jammy"

outputs:
  version:
    description: Resolved @playwright/test semver version.
    value: ${{ steps.resolve.outputs.version }}
  image:
    description: Resolved Playwright container image tag.
    value: ${{ steps.resolve.outputs.image }}

runs:
  using: composite
  steps:
    - name: Resolve Playwright version and image
      id: resolve
      shell: bash
      run: node "$GITHUB_WORKSPACE/scripts/getPlaywrightVersion.mjs" --distro "${{ inputs.distro }}" --github-output
```

## Updating the Workflows

Then I updated the workflows that depend on that version number to just use that local action to retrieve it. At the top of `Playwright_Tests`, a quick `resolve_playwright_image` job runs right alongside shard generation:

```yaml
resolve_playwright_image:
  name: "Resolve Playwright Image"
  runs-on: ubuntu-latest
  outputs:
    version: ${{ steps.playwright_image.outputs.version }}
    image: ${{ steps.playwright_image.outputs.image }}
  steps:
    - name: Checkout repository
      uses: actions/checkout@v6
    - name: Resolve Playwright image
      id: playwright_image
      uses: ./.github/actions/resolve-playwright-image
```

And then `run_serial_tests`, `run_tests`, and `cleanup` just declare `needs: resolve_playwright_image` and pull the image from its output:

```yaml
run_serial_tests:
  name: "Playwright Serial Tests - ${{ github.event.inputs.environment }} - ${{ matrix.project }}"
  needs: resolve_playwright_image
  runs-on: ubuntu-latest
  container:
    image: ${{ needs.resolve_playwright_image.outputs.image }}
```

No more stubbing my toe on upgrading the Playwright library and forgetting to update the workflow files and not realizing it till I kick off an action that triggers a CI workflow. I kind of hate myself for putting this fix off for so long. It was far less effort than I imagined. Not to mention hacking on solutions like this often are some of the most fun I have writing code.
