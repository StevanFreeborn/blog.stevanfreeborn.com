```json meta
{
  "title": "Self-Hosted Web Analytics using Rust, SQLite, and HTMX",
  "lead": "When Simple Analytics capped free-tier history at 30 days and added a badge requirement, I built a self-hosted, cookieless, privacy-first alternative in Rust, SQLite, and HTMX.",
  "isPublished": true,
  "publishedAt": "2026-12-29",
  "openGraphImage": "posts/self-hosted-web-analytics-rust-sqlite-htmx/og-image.png"
}
```

About two months ago, [Simple Analytics](https://www.simpleanalytics.com/) announced that users on their free tier would have to display a badge on their sites advertising the service. That is a pretty reasonable requirement in the grand scheme of things, and I am sure plenty of folks were happy to comply with it. For me, though, it was the straw that broke the camel's back.

Don't get me wrong. I understand how a free tier works. Simple Analytics eats real infrastructure and support costs to offer that tier, so they have every right to put whatever restrictions around it they want. I know firsthand how much work goes into running a SaaS business. Still, this came hot on the heels of another change that capped free-tier historical data at 30 days, and while I stuck around after that change, it definitely cooled my enthusiasm for relying on the service long term.

For anyone yelling at their screen right now, I get it. Beggars can't be choosers. If you rely on a service, you should be willing to pay for it. Most of my analytics traffic comes from free websites and small apps running in my own homelab. They don't make money. The numbers mostly exist to satisfy my curiosity about whether anyone ever stumbles across the things I build and share online, and piling up monthly SaaS bills for projects that don't sustain themselves never made much sense to me. It adds up fast.

On top of that, I am a software engineer, I already run my own infrastructure, and my analytics needs are pretty simple. You can probably see where this is going. Why not just build my own analytics app? I know how naive that sounds. Then again, most people who start building something do it from a place of mild ignorance, because if you knew every edge case waiting for you at the start, you'd probably never open the editor. It looked like a fun project, and maybe something useful for other folks who like putting things on the web without paying a monthly fee to see who visits.

I ended up calling it [My Analytics](https://github.com/StevanFreeborn/my-analytics). Mostly because I am not super clever with names, and partly because I wanted something adjacent to Simple Analytics that made the self-hosted angle obvious. Functionally, I wanted to mirror their privacy-first approach while still getting decent insights into what's coming and going across my sites.

The tech stack was part practicality and part selfish excuse to write more [Rust](https://www.rust-lang.org/), which I have grown fond of over the last year. I wanted tools that are simple, well tested, and leave a small memory and CPU footprint when deployed, while still holding up if a post or project unexpectedly takes off.

Most of the choices after Rust are easy to guess. I used [Axum](https://github.com/tokio-rs/axum) and [MiniJinja](https://github.com/mitsuhiko/minijinja) on the backend, [SQLite](https://www.sqlite.org/) for storage, [HTMX](https://htmx.org/) for interactive dashboard updates, and [Chart.js](https://www.chartjs.org/) for the small amount of visualization I needed. The code is open source on [GitHub](https://github.com/StevanFreeborn/my-analytics) under the [MIT license](https://github.com/StevanFreeborn/my-analytics/blob/main/LICENSE), so feel free to run it as is or adapt it to your own setup. I won't bore you with every detail, though I do want to share a few pieces I enjoyed building.

## Counting unique visitors without cookies

Privacy-first analytics tools avoid cookies and avoid storing personal data like raw IP addresses. That immediately raises a practical question. How do you know whether two pageviews came from the same visitor today if you refuse to drop a cookie or save their IP?

My approach uses a daily-rotating random salt that lives only in memory. When a pageview arrives, the server combines the current day's salt, the site ID, the client IP, and the `User-Agent` header, then hashes them with SHA-256. The resulting digest goes into an in-memory `HashSet` (capped at five million entries so a flood can't blow up memory) to determine whether that visitor is unique for the day. At UTC midnight, the salt rotates to a fresh UUID and the set clears.

```txt
daily salt (in memory) + site_id + client_ip + User-Agent
                          │
                          ▼
                       SHA-256
                          │
                          ▼
            visitor_day_hash (daily only)
```

Because the salt is never written to disk and disappears at midnight, you can't correlate a visitor across days. Raw IP addresses never hit SQLite. Raw `User-Agent` strings aren't stored either; the server parses them on the fly into coarse buckets for device type, browser, and operating system, then drops the original header. I also strip non-UTM query parameters from tracked URLs and strip query strings completely from referrers so accidental tokens or messy tracking parameters don't end up sitting in the database.

Adding `visitor_day_hash` actually bit me in production. Early on, I only stored an `is_unique_visitor` boolean, which worked fine for visitor counts but couldn't calculate bounce rate accurately. Once I started persisting the daily hash to group single-page sessions, every site on my dashboard suddenly reported a bounce rate over 100%. That was a fun surprise. Existing rows from before the migration had no hash, so the single-page count and the total visitor denominator didn't match up, and computing bounce rate strictly over rows with a `visitor_day_hash` fixed the math. It was a good reminder to always check how schema changes interact with live data.

For country breakdowns, I went with the free [DB-IP Country Lite](https://db-ip.com/db/download/ip-to-country-lite) `.mmdb` database loaded into memory via [`maxminddb`](https://docs.rs/maxminddb). If you enable `GEOIP_AUTO_UPDATE`, the app downloads the monthly update in the background and decompresses the gzip payload under a strict size cap. Before replacing the live file, it validates the `.mmdb` archive and swaps the reader behind an `RwLock`. Lookups happen locally in microseconds. Zero third-party API calls.

## A small tracker script for the real web

I wanted a lightweight client script with zero build step and zero external dependencies. [`tracker.js`](https://github.com/StevanFreeborn/my-analytics/blob/main/static/js/tracker.js) ended up at around 200 lines of plain JavaScript. Dropping it onto a site takes one `<script>` tag, plus an optional `<noscript>` fallback that requests a 1x1 transparent GIF from `/api/pixel.gif` for visitors with JavaScript disabled.

Before sending anything, the script checks [Do Not Track](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/DNT) and [Global Privacy Control](https://globalprivacycontrol.org/), along with a per-browser `?ma_ignore=true` toggle stored in `localStorage` so I can exclude my own devices easily. You can also ignore specific IP addresses or CIDR ranges from the settings UI or environment variables.

Because plenty of modern sites are single-page apps, the tracker wraps `history.pushState` and `history.replaceState` alongside a `popstate` listener so client-side route changes record new pageviews automatically. It also tracks active time on page by pausing its timer whenever `document.hidden` flips to true, and it tracks max scroll depth inside a [`requestAnimationFrame`](https://developer.mozilla.org/en-US/docs/Web/API/Window/requestAnimationFrame) callback so scroll events don't thrash layout. When a visitor switches tabs or leaves, the script fires a [`navigator.sendBeacon`](https://developer.mozilla.org/en-US/docs/Web/API/Navigator/sendBeacon) request to `/api/pageview/update` with the final duration and scroll percentage.

Click tracking works the same way: without any extra setup, the script listens for outbound links, `mailto:` links, and common file downloads, and when you want custom events, you can slap a `data-ma-event` attribute on an HTML element or call `window.ma('signup', { plan: 'pro' })` from JavaScript. That covers almost everything I ever need.

## Tuning SQLite and deploying one binary

SQLite is a great fit for self-hosted analytics, as long as you configure it with concurrent reads and writes in mind. At startup, the app turns on [WAL mode](https://www.sqlite.org/wal.html) with `synchronous` set to `NORMAL`, alongside a 64 MB page cache, in-memory temporary tables, and memory-mapped I/O. That is plenty for a small VPS or homelab box.

When you open the dashboard, the server loads its metrics, time-series chart, and breakdown tables concurrently with `tokio::try_join!`, backed by a covering index on `pageviews` so SQLite can answer most dashboard queries straight from the index. Public dashboards sit behind a short-lived in-memory TTL cache and their own rate limiter. Optional data retention works in batches too: expired rows get deleted 5,000 at a time with `tokio::task::yield_now()` between batches so pruning doesn't stall incoming pageviews.

My favorite part of the Rust setup is how clean the deployment artifact turned out. Every MiniJinja template, every HTMX partial, `tracker.js`, `app.js`, and all of the [`sqlx`](https://github.com/launchbadge/sqlx) migrations are embedded directly into the binary at compile time with `include_str!` and `sqlx::migrate!`. There is no separate asset folder to sync and no migration runner to babysit. You can run it directly under [`systemd`](https://systemd.io/) on Linux or as a native Windows service with `--service`. If you prefer containers, the [Alpine](https://www.alpinelinux.org/) [Docker](https://www.docker.com/) image runs the same binary as a non-root user.

## The unglamorous work that makes it usable

The fun part of a side project is getting the first slice of functionality to work. The more difficult part is deciding you actually trust it enough use it and leave exposed on the public internet.

Most of that work came down to things I didn't think about until real traffic started hitting the server. Behind [Nginx](https://nginx.org/) or Cloudflare, it's tempting to just read `X-Forwarded-For` and move on. Anyone on the internet can spoof that header, though, which lets them get around rate limiting or pollute country stats. I ended up making proxy trust explicit through a `TRUSTED_PROXIES` list so forwarding headers only count when the connection actually comes from my reverse proxy.

Tightening that up bit me right away. When I added CSRF origin checks to the login and settings forms, I locked myself out of my own production instance because the check wasn't looking at `X-Forwarded-Host` from trusted proxies. Every form post got rejected. That one took a quick fix, though it was a good reminder that local tests rarely mirror how your reverse proxy behaves in production.

Since the admin dashboard is exposed on the public internet, I also spent time locking down authentication with [TOTP](https://datatracker.ietf.org/doc/html/rfc6238) authenticator MFA, recovery codes, and server-side expiring sessions. Around the same time, I opened the dashboard one afternoon and found a few absurdly long URLs blowing out the layout of the breakdown tables. Stripping referrer query strings and adding single-line ellipsis truncation with hover tooltips cleaned that up. Fixes like that never look exciting in a changelog, yet they are the exact things that make a prototype feel like software you don't mind maintaining.

## Where it stands now

My Analytics has been running in my homelab for my own sites, and it has been quietly doing its job well. I keep as much history as my disk will hold, and my sites don't include third-party badges or cookies. The whole process runs on a tiny slice of memory.

If you're in a similar spot and want simple, privacy-friendly analytics on your own hardware, take a look at the [repository](https://github.com/StevanFreeborn/my-analytics). Feel free to run it, break it, open an issue, or fork it into whatever you need. And if you end up getting value out of it, you can always support my work over at [Grounds for Support](https://groundsforsupport.stevanfreeborn.com).
