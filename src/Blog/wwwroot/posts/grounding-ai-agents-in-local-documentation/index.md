```json meta
{
  "title": "Grounding AI Agents in Local Documentation",
  "lead": "I needed clean, local Onspring docs so AI agents would stop guessing about platform behavior. Getting there meant ditching a hacky browser script and building something I could actually trust.",
  "isPublished": true,
  "publishedAt": "2026-11-30",
  "openGraphImage": "posts/grounding-ai-agents-in-local-documentation/og-image.jpg"
}
```

Whenever I use an AI coding agent to build against an external platform like Onspring, the quality of its suggestions comes down to the quality of the grounding context I hand it. If the agent can search clean, complete documentation locally on my machine, it works well, references APIs that actually exist, and stops trying to guess about how the platform works.

Because of that, I thought I already had a pretty good solution for this when it comes to Onspring's help center. Back in 2024, I had cobbled together a quick Playwright script to sign into Onspring's Help Center, click through navigation items, and pull down the documentation. The directory and files existed on my machine, so I assumed I already had the grounding data I needed.

Then I started looking at the files a bit closer.

The administrator FAQ page had a list of questions without a single answer beneath them because the scraper never expanded the collapsed sections. Email addresses were scrambled into obfuscated placeholders. Links between articles pointed to remote web paths that meant nothing offline, and hundreds of files sat jumbled in one directory with no index to help an agent figure out where to start. When it comes to giving agents context progressive disclosure is really kind of king given the context constraints you are often working against.

That is the dangerous part about feeding incomplete data to an agent. A person would probably notice right away when a documentation page is blank, but an agent assumes the empty text is all there is. It burns through tokens searching dead ends, misses the context it needs, and hallucinates answers to fill the void.

> [!NOTE]
> The finished tool is open source on [GitHub](https://github.com/StevanFreeborn/onspring-docs) if you want to inspect the code or run it yourself.

## Leaving the browser behind

My first reaction was just to patch the Playwright script. I could have added click handlers to expand every accordion element, introduced more wait timers for lazy content, and called it a day.

The trouble was that watching Chromium launch just to click through documentation links felt too heavy and was difficult to really speed up without hogging more and more resources. I opened the browser network tab, logged into the Help Center, and watched what the site actually requested. As it turned out, the entire navigation hierarchy was already served as plain structured data behind the login page. The content was already there for the taking over plain HTTP.

That allowed me to change the plan. Instead of driving a headless browser through UI trees, I wrote a C# client to fetch the remote table of contents directly into memory and download pages concurrently.

The authentication side was pretty straightforward too. Rather than keeping Playwright around to grab session cookies, the login flow could be reduced to posting credentials to a standard web form. Submitting that form directly through an HTTP client with a cookie container eliminated the need Playwright altogether. A process that used to take several minutes using browser automation now can finish in a few seconds and be parallelized.

## Shaping docs for agents

Getting the raw HTML quickly was only the first part of the problem. Dumping converted HTML into Markdown still leaves an agent struggling if the content is full of web artifacts and noise.

Before converting anything to Markdown, the new pipeline expands collapsed sections so FAQ answers actually make it to disk. It strips out navigation widgets, decodes obfuscated text, and rewrites relative links so cross-references point to real local Markdown files. That way, when an agent follows a link from an overview guide to an API reference, it lands on an actual file on disk.

Directory structure matters just as much as clean prose. Dumping every article into one flat directory forces an agent to grep through everything blindly. The scraper arranges pages into a structured hierarchy matching the original Help Center navigation. It generates `INDEX.md` and `AGENTS.md` at the root to separate core platform guides from historical release notes and video transcripts, giving an agent a roadmap of the documentation. Remember progressive disclosure really is what we are aiming for here.

Because Onspring updates its documentation over time, I also wanted runs to be completely repeatable. The scraper avoids timestamps or machine-specific metadata that cause noisy git diffs, and it writes new runs to a staging directory before swapping files into place. If you run the tool twice against the same documentation release, the output matches byte for byte.

## Building something I actually want to maintain

I paired with an AI agent to build out the new pipeline, which made putting the initial pieces together very fast. But once the scraper worked and the tests turned green, the codebase still felt like a generic AI prototype.

It had public classes scattered everywhere, default compiler settings, and a README loaded with generic bullet points. It worked, but it did not look like something I would feel proud to maintain.

I spent time bringing the repository in line with how I build my other .NET projects. I moved internal types behind proper visibility boundaries, wired InternalsVisibleTo into the project file, and enabled strict code analysis with warnings treated as errors. Those analyzers flagged several real bugs around resource disposal and HTTP client lifetimes that had slipped through during the initial push. I also reworked the README to explain the tool simply without the usual AI fluff.

Since the tool no longer required browser binaries or reflection, compiling it as a .NET Native AOT binary was an easy decision. It now ships as a single lightweight executable for Linux, macOS, and Windows through GitHub Actions without requiring a separate .NET installation.

## Conclusion

When an AI coding agent gives a bad answer, it is easy to assume the model failed. Most of the time, the agent simply lacked the right context to give an accurate answer. Taking the time to turn an old, thrown-together script into a reliable tool gave me a local documentation set I can trust, and it made working with coding agents on things related to Onspring a much better experience.
