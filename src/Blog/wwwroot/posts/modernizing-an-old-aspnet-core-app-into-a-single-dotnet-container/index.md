```json meta
{
  "title": "Modernizing an Old ASP.NET Core App Into a Single .NET Container",
  "lead": "How I revisited a small API I built years ago, simplified the stack, and shipped it as a single .NET container app that better reflects my skills today.",
  "isPublished": true,
  "publishedAt": "2026-12-05",
  "openGraphImage": "posts/modernizing-an-old-aspnet-core-app-into-a-single-dotnet-container/og-image.png"
}
```

[CriminalMindsAPI](https://criminalmindsapi.stevanfreeborn.com) is one of the first projects I built on my own when I was learning how to write software. I was proud of it then, and for a long time it sat in that familiar place where a project still works well enough to leave alone. What kept bringing it back to my attention were the occasional Dependabot alerts. Each one was a small reminder that the code was aging, and that the project no longer reflected the way I would build the same thing today.

This year I finally made time to modernize it. The goal was not to chase every new tool or turn a small app into something bigger than it needs to be. I wanted the project to reflect my current skills and judgment more accurately. It is still a portfolio piece, but it is also a record of where I started. Revisiting it turned out to be a useful way to measure how much my approach has changed.

## Why I wanted to revisit it

The original version of the app was built with the defaults that made sense to me at the time. The backend used ASP.NET Core controllers for the application, MongoDB for storing data, and Swagger for generating documentation for the different endpoints. The frontend was a Create React App (remember that?) project written in JavaScript, and the deployment setup made use of the free tier app service plan in Azure.

Looking back with the knowledge I have now, I could see plenty of places where the app could be simpler. That is one of the quiet benefits of maintaining a project over several years. You get to see how the technology changes, but you also get to see how your own standards change. Features come and go, tools improve, and old decisions start to look worse than they use to. For a small project like this, that is a good reason to do the maintenance work instead of letting it die.

## What modern looked like for this app

Bringing the project into 2026, at least in my own terms, meant making it a clearer reflection of how I build .NET apps now. I wanted the repository shape, tooling, and runtime to feel cohesive and make use of a lot of the great work that has been in the .NET ecosystem over the last several years. The app now lives as a single .NET 11 solution with the API and client under one roof. Shared build properties, central package management, analyzers, and a pinned SDK make the project easier to understand and easier to keep healthy.

The backend moved from controllers to minimal APIs organized by feature. The public `/api` routes stayed in place, and the responses kept the shapes the existing site expected. One intentional breaking change was the move from MongoDB ObjectIds to deterministic GUID strings for public IDs. Because this is a small playground API and mostly a portfolio project, I was comfortable making that trade. If it turned out someone depended on the old IDs, I would hear about it. So far, it felt like the right kind of scream test.

## The improvements I cared about most

The change I enjoyed most was replacing Swagger with [Scalar](https://scalar.com/) and making the documentation feel like part of the same site. The old docs worked, but they looked like a separate tool dropped onto the project. The new docs sit at `/docs`, use the same visual language as the main site, and fit the rest of the experience much better. That kind of consistency matters to me. Even in a small app, the edges should feel considered. It is the kind of polish that maybe others don't consciously notice, but hopefully they feel and brings me a lot of satisfaction.

I also liked bringing the backend and frontend toolchain together. The React client moved from Create React App and JavaScript to Vite, React 19, and TypeScript, and it now builds directly into the ASP.NET Core app's `wwwroot` folder. I also wanted the same sense of discipline on both sides of the codebase. The C# side uses `dotnet format` for linting and formatting needs and the client keeps its own lint and format scripts. I run both in the CI workflow so the frontend and backend stay in good shape together.

Simplifying how the data for this app was stored is another big win. The app used MongoDB before, specifically their cloud product Atlas, but the data is effectively read-only seed data. It does not need a separate database service, and it is unlikely to outgrow a single machine. Moving to EF Core with SQLite removed a lot of setup and configuration without taking anything important away. The app can seed its data, run locally with fewer moving parts, and I don't have to take a dependency on a cloud service or complicate the deployment story with needing to setup and maintain an external service.

## Adding a bit of polish

Some of the most satisfying work is the kind most people won't notice. The home page images had bothered me for years. They looked slightly distorted, and I had never taken the time to fix them properly. The cause turned out to be older image processing that forced different source images into the same canvas. Fixing it meant going back to the original assets, rebuilding the image set with the right aspect ratio, and generating some modern formats so the page could load smaller files.

That work is easy to skip (like I did the firs time) because it isn't really on the obvious feature list. But it is the kind of polish I value more now. When I know a rough edge is there, I want to handle it instead of working around it or pushing past it.

The deployment story ended up in a better place too. The published app now runs as a single container behind nginx, with the API, static frontend assets, and documentation served by the same ASP.NET Core process. The .NET SDK's container support made that packaging much simpler than maintaining a handwritten Dockerfile. I mean who wants to deal with all those path shenanigans.

## The best part

The best moment though came at the end. After all the refactoring, cleanup, and verification, I deployed the new version, opened the site, clicked through the pages, and hit the API endpoints. Everything seemed okay and nothing blew up on me.

That is the part of a modernization effort I enjoy most. You are trying to get back to the same working state, but on better foundations. The quieter the cutover is, the more it feels like the effort was worth it. The app is still a small API project I built years ago, but now it is simpler to run, easier to maintain, and much closer to the kind of work I want my projects to represent.
