```json meta
{
  "title": "How LLMs Are Changing QA",
  "lead": "LLM-generated code makes testing and verification matter to the whole team. That's good news for QA, if QA is willing to move past the inspector role and remember that you can't inspect quality into a product.",
  "isPublished": true,
  "publishedAt": "2026-12-23",
  "openGraphImage": "posts/how-llms-are-changing-qa/og-image.jpg"
}
```

I have never really understood why QA has always been treated as a second-class citizen among the disciplines in software development. The work is hard, it takes real curiosity, and everybody feels it when it's missing. Still, that status gap has been there for as long as I've been in the industry.

Here's the odd silver lining of teams adopting LLM-powered tools to generate code. When code gets cheap to produce, the scarce thing becomes knowing whether it works. I'm noticing more people asking how we verify that a system does what we expect, and the answer can't be "someone clicks through it before release" anymore. Developers, product people, and engineering leaders seem to be taking an interest in what happens during "testing." I suspect that interest will chip away at some of that second-class treatment.

It does put pressure on QA professionals, though. A lot of QA work has historically looked like an inspector standing at the end of a manufacturing line, checking finished units and pulling out the bad ones. That set of skills just isn't going to get it done on its own anymore. A team that can generate a week's worth of code in an afternoon will find the inspector at the end of the line is the bottleneck.

I think the people who do well here will be the ones willing to move up the ladder in skills and knowledge. That probably means understanding how the system is designed, where the biggest risks sit, and how to build fast, trustworthy feedback into the process. It also means writing the tests and checks that both humans and LLMs work against. The goal shifts from finding defects after the fact to creating conditions where defects are difficult to introduce and easy to catch early.

To me, this feels like the software industry finally coming around to something [Harold F. Dodge](https://en.wikipedia.org/wiki/Harold_F._Dodge) said and W. Edwards Deming later popularized in his 1982 book *Out of the Crisis*:

> "You can not inspect quality into a product."

Dodge spent more than four decades at Bell Labs, from 1917 to 1958, and he's remembered as one of the principal architects of statistical quality control and acceptance sampling. Deming carried the idea much further. It's the idea behind the third of his [14 Points for Management](https://deming.org/explore/fourteen-points/):

> "Cease dependence on inspection to achieve quality. Eliminate the need for inspection on a mass basis by building quality into the product in the first place."

Inspection finds problems, but by then the cost of making them is already sunk.

Software took its time getting there. We kept a separate phase at the end and a separate group of people to run it. LLMs didn't create that habit, but they make it hard to keep ignoring. If generation is nearly free, inspection can't be where quality comes from, because there's too much to inspect.

I'm optimistic about where this goes. If you work in QA, I'd lean into the shift: learn the system's design and get comfortable writing code. Build guardrails instead of standing at the gate. And if you work anywhere else on a team, I'd say I'd listen closely to what the QA folks around you have to say about verification. I have a feeling you'll want that perspective more, not less.