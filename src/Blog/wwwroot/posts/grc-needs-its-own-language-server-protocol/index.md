```json meta
{
  "title": "GRC Needs Its Own Language Server Protocol",
  "lead": "Automated evidence collection and continuous controls monitoring are stuck in the same integration trap that developer tools faced a decade ago. The Language Server Protocol showed us how to escape it, and it offers a useful way to think about the problem in GRC.",
  "isPublished": true,
  "publishedAt": "2026-12-22",
  "openGraphImage": "posts/grc-needs-its-own-language-server-protocol/og-image.jpg"
}
```

Talk to someone responsible for Governance, Risk, and Compliance (GRC) work and two phrases will come up quickly: automated evidence collection (AEC) and continuous controls monitoring (CCM).

The appeal is easy to understand. I've never met anyone who enjoys spending the two weeks before an audit asking engineers for screenshots of GitHub branch protection rules or AWS IAM settings. A practitioner should be able to collect that state on a schedule and test it with repeatable assertions. A screenshot pasted into a ticket is a poor substitute for a record that another tool can check.

Getting there still takes too much custom plumbing. If you've spent time in software engineering, the connection problem will probably look familiar.

## The integration tax in compliance

Many compliance platforms maintain their own connector for every service their customers use. One for AWS, another for GitHub, and more for identity, HR, ticketing, and whatever SaaS product engineering adopted last quarter. Every connector needs someone to keep up with upstream API changes and permission requirements.

If 50 GRC platforms each connect to 300 systems that hold useful evidence, that's 15,000 possible connections. The exact numbers matter less than the multiplication. Each platform duplicates work that its competitors are also doing. That repetition is expensive.

When an upstream vendor changes an endpoint or introduces a new permission requirement, several compliance products can fail together. Maintainers at each vendor then have to diagnose and repair their own connector. Those hours could have gone toward helping customers understand their controls and manage risk.

The assertions often get trapped in the same private machinery. A security team might develop a useful test for a SOC 2 control, but it can't easily take that test to another platform or share it with a peer using a different product. Evidence collection and control evaluation become part of a vendor's proprietary rule engine, which makes portability much harder than it should be.

## The lesson from language servers

Developer tools had their own version of this problem. A new programming language needed a separate plugin for every editor its users cared about. Those plugins each had to provide features such as autocomplete and diagnostics. Editor teams faced the same work from the other direction because they needed language support to attract users.

The Language Server Protocol (LSP) put a common contract between those two sides. A language community can build one language server for its compiler and analysis tools. Any editor with an LSP client can then use that server. Instead of building an integration for every possible pair, each side can build to the shared contract. Multiplication becomes addition.

That didn't remove the need for language expertise. Language communities still had to understand their compilers and build useful analysis tools. LSP gave them a standard way to make that work available to every compatible editor. Editor teams could focus on the editing experience instead of carrying language-specific plugins for each language.

I think GRC needs the same kind of boundary between the systems that hold evidence and the tools that use it.

## A common contract for evidence

In this comparison, the target systems are the languages. Cloud providers, identity platforms, source control hosts, and HR systems all hold state that can become compliance evidence. The GRC platforms and audit workbenches are the editors. A CI/CD pipeline could be a consumer too.

An Evidence Server sits between those consumers and a target system. It answers two basic questions. What evidence can you provide, and how can I collect it?

Discovery gives a client a way to learn which evidence types are available and which schemas describe them. Collection gives that client a way to request a snapshot and receive it in a standard envelope. The envelope includes collection metadata and an integrity digest, so the client has a consistent way to validate what it received and understand where it came from.

The important lesson is the shared boundary. The details of the wire format can vary, but the contract gives evidence producers and consumers a common way to work together.

A clean boundary also creates room to separate evidence collection from control evaluation. Those jobs are often tangled together inside a GRC product, but they don't have to be. A collector should provide trustworthy, structured evidence about a system. An assertion engine should decide what that evidence means for a control.

We already have useful open standards around that boundary. NIST OSCAL provides machine-readable formats for controls and assessment results. Policy-as-code tools such as OPA give us Rego for writing assertions against structured data. A shared evidence protocol could connect those pieces without replacing them. Practitioners could then version and share assertion packs across different GRC platforms.

## The hard part is incentives

The engineering work is substantial, but I don't think it's the largest obstacle. The market has incentives that favor private connectors and proprietary rule engines.

GRC vendors often advertise their integration catalogs as a reason to choose one platform over another. A shared protocol reduces the value of maintaining the largest catalog, so established vendors may not rush to support it. SaaS vendors have a different problem. Building a compliance-specific endpoint has to compete with everything else on their roadmaps, and that work won't move up until buyers ask for it.

I don't expect adoption to begin with every SaaS vendor adding native support. Community-maintained adapters are a more practical starting point. An adapter can read from an existing API and expose its evidence through the common contract. The target system can continue serving that API as it does today while GRC tools gain a consistent way to collect from it.

Language servers followed a similar path. Open-source developers built servers around existing compilers and linters before language maintainers took ownership of them. In GRC, adapters plus a lightweight runner could give practitioners something useful in CI/CD without waiting for vendors to agree on a grand industry plan. The adoption question would still be open, but people would have something real to try and improve.

For platform builders, I'd argue that connector count is a fragile place to compete. The stronger product is the one that helps a practitioner understand whether a control is working and decide what to do next. Supporting shared collection standards frees more engineering time for that work.

## Practitioners can create demand

GRC practitioners have an important role here because they pay for the current arrangement in manual work. The workload keeps expanding as organizations adopt more frameworks and infrastructure. Expectations for continuous assurance are rising with it. Teams end up copying evidence between disconnected tools, and that manual effort can't keep up.

Practitioners can ask for open interfaces and portable assertions when they evaluate platforms. They can support projects that make evidence easier to inspect outside a proprietary console, and they can share useful control tests with peers. When buyers ask for those things, GRC and SaaS vendors have a reason to pay attention.

That demand matters because a protocol can be well designed and still go nowhere. It needs enough people building adapters, clients, and shared assertions to make the network useful. Practitioners understand where collection hurts today, which makes their involvement essential if we want the standard to solve real problems.

## Moving past bespoke glue code

LSP didn't make every editor identical or every language server good. It gave them a common way to communicate. I want that same kind of agreement for compliance evidence, with room for different clients, servers, and evaluation tools above the contract.

There's plenty of hard engineering and community work ahead, and no protocol succeeds on technical merit alone. Still, the path feels familiar. Put a clear contract between evidence producers and consumers. Let each side focus on what it does best. Then see what people can build when they no longer have to solve the same connection problem over and over.

