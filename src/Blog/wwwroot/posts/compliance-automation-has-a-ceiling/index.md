```json meta
{
  "title": "Compliance Automation Has a Ceiling",
  "lead": "The way the industry approaches compliance automation today has real structural flaws baked right into it. Getting past those limits is going to take a fundamental shift in how we build and standardize the underlying architecture.",
  "isPublished": true,
  "publishedAt": "2026-12-14",
  "openGraphImage": "posts/compliance-automation-has-a-ceiling/og-image.jpg"
}
```

If you listen to the compliance automation market, the audit fire drill is supposed to be a solved problem. Connect your cloud accounts, flip a few switches, and watch evidence get collected and tested automatically until messy regulatory obligations turn into reassuring green checkmarks.

For a small, cloud-native startup preparing for its first SOC 2 audit, that story probably holds up pretty well. When your entire business lives inside major cloud providers and mainstream SaaS tools, off-the-shelf integrations can likely pull enough configuration snapshots to save a team from weeks of manual screenshot gathering.

I'm not a GRC practitioner. I'm a software engineer who works at a GRC company, spends a lot of time talking with people who live and breathe this work, and has done a fair amount of self-study trying to understand it. And from what I keep hearing, the reality for larger, more mature enterprises looks very different.

Most enterprise Governance, Risk, and Compliance (GRC) teams aren't managing a tidy SaaS stack measured against a single checklist. They're governing multi-cloud and on-premises environments, decades-old ERP systems, HR and payroll platforms, homegrown internal tools, M&A leftovers, and overlapping mandates like SOX, PCI DSS, ISO 27001, HIPAA, GDPR, and FedRAMP. Even in relatively clean cloud environments, modern GRC platforms often automate only part of what an audit actually requires, and that coverage seems to drop off fast once legacy, hybrid, financial, or bespoke internal systems enter the picture.

Despite all the promise behind Automated Evidence Collection (AEC) and Continuous Controls Monitoring (CCM), mature GRC teams still end up fighting an ongoing battle in spreadsheets, custom scripts, and manual reconciliation. From where I sit, that doesn't look like a failure of effort by GRC practitioners. It looks like the result of structural problems baked into how our industry approaches compliance automation.

## The N × M integration tax

The most glaring bottleneck I see in AEC and CCM is architectural. Right now, every GRC platform tries to build and maintain its own library of integrations into the systems businesses run on so practitioners can get the material they need. As an engineer, that looks like a never-ending, ever-growing maintenance burden that adds very little value to the compliance work itself. Every time an upstream vendor changes an endpoint, tweaks pagination, or alters a permission model, dozens of platforms have to revisit their connectors. On top of that, it's anyone's guess which business systems we rely on today will still be around in 5 or 20 years. Old ones fade out and new ones show up constantly. Signing up to maintain all of those connectors is basically signing up to dig sand out of a sandbox.

For larger, more complex organizations, the problem gets even worse. No GRC vendor is going to build a native integration for your homegrown billing engine, your customized mainframe ledger, or the niche industry platform your company acquired three years ago. The burden to fill those gaps lands on internal engineering and compliance teams, who end up writing custom scripts to get at the data they need. Anyone who has spent time in software knows how that story ends: those scripts inevitably turn into permanent, underdocumented, undersupported infrastructure that demands ongoing care and feeding.

Looking at this through an engineering lens, it feels like the industry is trying to solve an ecosystem problem with point-to-point integrations. If that continues, the outcome seems pretty much predetermined: connector coverage will always lag behind the systems GRC professionals actually deal with day to day.

## Collection and evaluation are coupled

From what I've seen in most platforms offering CCM, how evidence is collected and how a control is tested are tightly coupled inside a black box. Users can't easily inspect the exact query an integration runs, version-control the testing logic, or take their control tests with them if they switch platforms.

In the conversations I've had, transparency and portability come up constantly for mature enterprises. Internal audit, external auditors, engineering teams, and control owners all want to see the exact criteria determining whether a control passed or failed. When that logic lives inside a closed rule engine, organizations can't easily tailor thresholds to their own risk appetite, share validated checks across business units, or reuse the same evidence across multiple frameworks without duplicating work.

## "Collected" is not the same as "valid"

A lot of current AEC and CCM tooling seems to center on dashboards that celebrate volume: lots of records pulled and lots of automated checks running on a schedule, with much less insight into whether those runs actually produce audit-grade evidence.

To me, that creates a quiet, dangerous gap between what gets collected and what is actually valid. Picture an automated check reporting green while missing half of the systems or transactions in scope—maybe the underlying inventory is incomplete, an API token lacks visibility into a new cloud account, or a truncated or empty pull simply returns zero violations. At that point, the automation is working against you rather than for you. Worse, when an integration silently breaks, those same dashboards can keep reporting on stale data, leaving hidden gaps in the assurance you think you have.

One thing that stands out in almost every conversation and resource I've studied is how much auditors care about completeness, accuracy, and chain of custody. They want to know where the data came from, exactly what was queried, what time period or population it covered, when it was captured, and whether it could have been altered along the way. Too many existing AEC tools treat provenance as an afterthought, leaving GRC teams to manually prove that their automated evidence is actually trustworthy.

## The context and judgment blind spot

Another big takeaway for me has been that enterprise GRC isn't a series of clean, binary technical checks. It's a discipline full of nuance: formal risk acceptances, compensating controls, scoped-out sandbox environments, time-bound exceptions, and controls that still require human review and sign-off.

Most CCM tools are built to flag configuration drift or rule violations in isolation, which means they tend to struggle with organizational context. For example, if a legacy server can't run a standard endpoint agent, an automated check will stay red every day unless there is a clean way to link that signal to a documented, time-bound, approved exception, or verify that a compensating control is operating in its place. Because most tools don't bridge automated signals with governance context, teams end up exporting findings back into spreadsheets and ticketing systems just to explain reality to their auditors.

## Misaligned market incentives

There's also a structural incentive problem here that doesn't get talked about enough. Because GRC platforms treat their integration catalogs as a competitive moat, standardizing how evidence is exposed and collected risks commoditizing that moat. Given how the market works today, incumbent platforms have little motivation to champion open interoperability, even though much of the work spent maintaining those integrations is the technical equivalent of ditch digging.

At the same time, the software vendors and internal engineering teams who build the systems being audited rarely feel the compliance pain directly. Exposing clean, auditable compliance data almost never makes it onto a product roadmap. As a result, GRC practitioners stay stuck with fragile scraping pipelines bolted onto systems after the fact.

## Where I think things need to go

If AEC and CCM are ever going to live up to their promise for GRC teams in complex organizations, I think we have to stop treating evidence collection as a proprietary feature inside every GRC platform and start treating it as open infrastructure.

Thinking about this over the last few months keeps bringing me back to an analogous shift in software engineering a decade ago: the Language Server Protocol. Instead of every code editor writing custom support for every programming language, the industry rallied around a single open protocol that turned an N × M problem into an N + M ecosystem. I think the GRC community could take a page from that playbook, starting with open-source adapters that wrap today's APIs for immediate value until buyer demand pushes software vendors to support it natively.

From an architecture standpoint, here are the four shifts I think it would take to get there:

- Standardize a simple, open, deterministic wire protocol so systems can expose point-in-time state, period populations, and supporting documents with cryptographic provenance, query scope, freshness, and population completeness baked in by default.
- Write control tests in an open, version-controlled format that separates the check itself from company-specific thresholds and framework mappings, so engineers and auditors can peer-review them and run them identically regardless of which GRC platform consumes the results.
- Represent governance context openly alongside automated tests without hiding underlying failures, rather than trapping it in side spreadsheets or closed UIs.
- Map verified assessment results to open standards like NIST OSCAL so enterprises can feed the same trusted evidence into existing risk registers, GRC platforms, executive dashboards, and audit portals without vendor lock-in.

Again, I'm coming at this as a software engineer, not a career GRC practitioner, so I'm sure there are nuances I'm still learning. Even so, I don't think AEC and CCM are struggling because enterprise compliance is impossible to automate. I think they're struggling because the industry has been trying to scale a scraping model to solve an enterprise architecture problem. Until we separate evidence collection, control evaluation, and governance context from proprietary platforms and build on open, verifiable standards, mature GRC teams will keep paying for more automation while still doing the hardest parts by hand.
