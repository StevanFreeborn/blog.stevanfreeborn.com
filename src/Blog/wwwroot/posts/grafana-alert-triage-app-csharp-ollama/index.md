```json meta
{
  "title": "Building a Grafana Alert Triage App with C# and Ollama",
  "lead": "After a bot traffic incident on one of my home lab servers, I got tired of repeating the same first SSH checks for every Grafana alert. I built a small read-only C# app that collects diagnostics, asks Ollama for a summary, and posts it to Discord.",
  "isPublished": false,
  "publishedAt": "2026-12-27",
  "openGraphImage": "posts/grafana-alert-triage-app-csharp-ollama/og-image.jpg"
}
```

When a [Grafana](https://grafana.com/) alert goes off, I know fairly well how the next ten minutes are going to look. I'll open a terminal, SSH into the offending box, and run the same small set of commands while I try to figure out whether anything is actually on fire. `uptime`. `vmstat`. `top`. `docker stats`. A quick grep through logs. Then I start building a theory from whatever I happened to notice first.

It works, but it's a lousy way to wake up.

The one that finally annoyed me enough to do something about it was a high CPU and load alert on one of my home lab servers. I figured I had a stuck container. The actual answer was dumber and more annoying. My [Gitea](https://about.gitea.com/) container had pushed 375 GB of outbound traffic in six days. Crawlers were hitting it close to 200 times a minute, with [`GPTBot`](https://platform.openai.com/docs/gptbot) making up a big chunk of that traffic and other scrapers crawling expensive paths like `/blame`, `/commits`, and `.bundle` downloads.

The part that made the server respond particularly poorly was the storage setup behind it. The Gitea data was on a CIFS share mounted over [Tailscale](https://tailscale.com/). So every one of those requests could turn into git reads over encrypted SMB traffic. That put pressure on `tailscaled`, pushed up I/O wait, and made the whole box look worse than plain CPU usage would have suggested. I knew this wasn't the recommended setup when I stood up my Gitea server, but I liked the idea of not having to worry about disk space over time. Turns out that wasn't the right trade-off.

The fixes, though, were pretty straightforward once I saw that. I moved the Gitea data onto local SSD and kept a nightly mirror back to the NAS. I turned off source archive downloads, then put some bot blocking and rate limits in front of it. This made context switches drop right away.

The messy part came after that, though, trying to figure out the best way to mitigate the bot traffic. I tried [Anubis](https://github.com/techaroHQ/anubis) for the scrapers that were using the same user agent as a normal browser, but my Nginx setup was sitting behind Cloudflare and wasn't passing the [real client IP](https://nginx.org/en/docs/http/ngx_http_realip_module.html) through. This meant every asset request looked like a new client, so the challenge loop broke the UI. I also just didn't care for the challenge page that Anubis displayed. Looked sketchy from a visitor perspective. I pulled it out and fixed the real IP handling. Then I turned on [Cloudflare Bot Fight Mode](https://developers.cloudflare.com/bots/get-started/bot-fight-mode/) and added a [WAF](https://developers.cloudflare.com/waf/) challenge on the expensive paths. I still saw `GPTBot` getting through, though. The reason was a bit embarrassing, but also kind of informative about how good these bots are. I had an old, unused domain that was still sitting in my Nginx config, and it bypassed Cloudflare entirely, making all those mitigations I put in place useless.

Now none of that was magical or particularly special compared to other alerts I've responded to. But the slow part was how much manual digging it took to get from "CPU is high" to "here is the actual problem." And that seemed solvable to me.

So I built [triage](https://www.google.com/search?q=https://github.com/StevanFreeborn/triage).

Triage is a small C# app that sits behind a [Grafana webhook](https://grafana.com/docs/grafana/latest/alerting/configure-notifications/manage-contact-points/integrations/webhook-notifier/). When an alert comes in, it looks at the `instance` label and figures out which host to inspect. Then it grabs a read-only snapshot. Local hosts run commands through `bash`. Remote hosts go over SSH in batch mode with a dedicated identity.

The command bundle depends on the alert. CPU and load alerts get things like `top`, `vmstat`, `docker stats`, and a quick look at top Nginx user agents when that log is there. Memory alerts pull `free -h`, top memory processes, container memory, and recent OOM lines from `dmesg`. Disk alerts look at space usage and the usual Docker and journal culprits. If a host is down, it falls back to `ping` and `tailscale ping` from the triage box, all of which just represent the set of commands I would normally respond with manually when looking into the alert.

After that, triage sends the alert payload and the snapshot to my local [Ollama](https://ollama.com/) server with a prompt. The prompt tells it to stick to the evidence and avoid guessing about metrics that are not there. I ask for a short answer I can read in Discord: status, likely cause, evidence, next steps. I care a lot about that part because I don't really want a story. I want a decent first read so I don't have to start my work from a blank page.

If Discord is configured, triage finds the matching alert message and opens a thread on it. Then it drops the report there. If Discord is not configured, it just prints the report to stdout. It also has a cooldown per alert fingerprint so a flapping rule doesn't spam the channel.

The whole thing is two C# files ([file-based apps](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps) ftw) compiled as a [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) binary and run under `systemd`. It can look around, but it can't fix anything. That is a boundary that I feel best about when it comes to responding to situations that probably should have some human judgment involved. I'd rather have a fast, boring first pass than a tool with too much authority on my servers confidently making changes based on a bad hallucination.

The bot traffic incident would still have needed me to connect the dots. Triage would not have guessed that an old domain was hanging around in Nginx. Although I probably could evolve its prompts and checks over time as I identify more sets of patterns in how I investigate these issues. But it would have put the right clues in front of me sooner, and that's the part I actually want.
