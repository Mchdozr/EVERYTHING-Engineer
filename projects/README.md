# Projects Showcase – Mücahid Özer

Public, sanitized snapshots of my personal projects. The originals live in private repositories;
these copies contain **no git history**, and all real credentials, server addresses and local paths
have been replaced with placeholders (`<set-locally>`, `<PROD_SERVER_IP>`, env variables).

| Project | What it is | Stack | AI / agent angle |
|---|---|---|---|
| [kararbaz](kararbaz/) | Place recommendation / decision engine (intent + location → short list) | ASP.NET Core (Clean Architecture), PostgreSQL, Redis, JWT, Blazor admin, React Native (Expo, TypeScript), Docker | Built spec-first with Claude Code: design spec + implementation plan (`docs/superpowers`), `AGENTS.md`/`CLAUDE.md`; 86 xUnit tests |
| [glastok](glastok/) | Inventory / stock management product – live demo at demo.glastok.com | ASP.NET Core Web API, Blazor Server, EF Core, SQL Server, Docker, GitHub Actions CI/CD | Agent-driven development with `AGENTS.md`, audit and fix reports, unit + e2e + performance tests |
| [linkedin-job-bot](linkedin-job-bot/) | Autonomous job-application agent: parses CV, scores job matches, applies via Playwright | .NET Worker, Blazor (MudBlazor), Playwright | Scheduled autonomous agent with DryRun mode, daily limits and match thresholds |
| [alpaca-trading-bot](alpaca-trading-bot/) | Trading bot with strategy, risk management and backtesting | .NET, Worker service, web dashboard, xUnit, Docker, Railway | Self-improvement engine that evaluates candidate parameter sets via backtest and keeps the best |
| [tryon-ai](tryon-ai/) | AI virtual try-on web app | React, TypeScript, Tailwind, Supabase edge functions | Generative AI API integration (Fashn.ai) with status polling and webhooks |

## Multi-agent system at Ledajans (description only)

The company codebase is private, so it is described here rather than published:

- **15 role-based LLM agents** (content, technical SEO, structured data, performance, QA, deploy, risk review) as Cursor / Claude Code sub-agents.
- **Router rules** that dispatch each request to the right agent; a **Python orchestrator** that reads agent reports,
  detects changes by content signature and updates shared state (STATE / blocker alerts), plus a live dashboard.
- **Tool calling via MCP** (WordPress, Apify) and REST APIs; a weekly pipeline topic → LLM draft → metadata → WordPress publish.
- **Guardrails:** a risk-guardian agent (P0–P2) blocking secret leaks and unapproved deploys, dry-run and human approval gates.

## Running locally

Each project has its own README. Secrets are read from environment variables – set them locally
(e.g. `ADMIN_PASSWORD`, `JWT_SECRET_KEY`, `FASHN_API_KEY`) before running.
