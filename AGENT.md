# AGENT.md

Guidance for AI coding agents working in this repository.

## What this is

`budget` is a personal budget-tracking web app and the successor of [flow](https://github.com/nvsnkv/flow2).
Users import bank CSV exports, auto-tag operations via user-defined C#-like expressions, detect
transfers between their own accounts (so they are excluded from income/expense totals), and browse
aggregated expenses in a calendar-like "logbook".

Stack: **.NET 10 / ASP.NET Core** backend + **Angular 22 / Taiga UI** SPA, **PostgreSQL** storage,
**MediatR**, **EF Core**, **OpenIddict with Yandex OAuth** (the only auth provider), **Serilog**,
**Swashbuckle**. Versions are computed by GitVersion.MsBuild.

`README.md` is the deep reference for domain concepts (reading settings, tagging/transfer/logbook
criteria semantics, import flow, duplicates handling) — read it before changing domain logic.

## Repository layout

Everything lives under `src/` (build from there, not from the repo root). The solution
(`src/NVs.Budget.sln`) is organized into numbered folders that mirror the dependency direction:

| Layer | Projects | Notes |
|---|---|---|
| 0. Domain | `Domain/NVs.Budget.Domain` | Entities (`Budget`, `Owner`, `Operation`, `Transfer`), criteria value objects (`TagBasedCriterion`, `PredicateBasedCriterion`, `SubstitutionBasedCriterion`, `UniversalCriterion`, …), `Logbook` aggregates, FluentResults errors. No external deps on layers below. |
| Application | `Application/NVs.Budget.Application.Contracts` | DTOs, options, service interfaces (`IAccountant`, `IBudgetManager`, `IReckoner`), MediatR queries/commands. |
| | `Application/NVs.Budget.Application` | Service implementations (`Services/Accounting`). |
| | `Application/NVs.Budget.Application.UseCases` | MediatR request handlers (Budgets / Operations / Owners / Transfers). |
| | `Application/NVs.Budget.Infrastructure.*.Contracts` | Interfaces implemented by infrastructure. |
| 2. Infrastructure | `Infrastructure/Persistence/NVs.Budget.Infrastructure.Persistence.EF(.Common)` | EF Core + Npgsql, `BudgetContext`, repositories, migrations. |
| | `Infrastructure/Files/NVs.Budget.Infrastructure.Files.CSV(.Contracts)` | CsvHelper-based statement parsing / storage. |
| | `Infrastructure/NVs.Budget.Infrastructure.ExchangeRates.CBRF` | Exchange rates from the Central Bank of Russia. |
| | `Infrastructure/NVs.Budget.Infrastructure.Identity.OpenIddict.Yandex` | Own `IdentityContext` + migrations; Yandex OAuth via OpenIddict. |
| 3. Controllers | `Controllers/NVs.Budget.Controllers.Web` | REST API: `Budget`, `Operations`, `Owners`, `Transfers`, `Version` controllers. Versioned routes `api/v{version}/[controller]`, current `ApiVersion("0.1")`. Emits both JSON and YAML. |
| | `Controllers/NVs.Budget.Controllers.Web.Client` | The Angular app, physically in `…Web.Client/budget-client/` (note the nesting). |
| 4. Hosts | `Hosts/NVs.Budget.Hosts.Web.Server` | Entry point (`Program.cs`), serves the API and the SPA as static files. |
| | `Hosts/web-debug`, `Hosts/web-release` | Dev / release run scripts — every script exists in both `.sh` and `.ps1` variants. |
| 5. Utilities | `Utilities/*` | `Expressions` (the readable-expressions parser used for all user-authored criteria), `Json`, `Yaml`, `MediatR`, `Testing`. |

Architectural rule: dependencies point downward (Domain ← Application ← Controllers/Hosts);
infrastructure is reached only through the `Infrastructure.*.Contracts` interfaces.

## Build & test

### .NET (verified working in this environment)

```bash
cd src
dotnet build
dotnet test            # same as CI: restore → build → test --no-build
```

- Requires .NET SDK 10.0.401+ (`src/global.json`) and **Docker** — the Persistence.EF and CSV test
  suites run PostgreSQL via Testcontainers.
- The build emits pre-existing `NU1903` vulnerability warnings for transitive crypto packages;
  they do not fail the build. Don't "fix" them incidentally.
- Local EF tools are declared in `src/.config/dotnet-tools.json` (`dotnet-ef`, `dotnet-aspnet-codegenerator`);
  run `dotnet tool restore` before using them (e.g. for new migrations).

### Frontend (commands as run by CI — `.github/workflows/frontend.yml`)

```bash
cd src/Controllers/NVs.Budget.Controllers.Web.Client/budget-client
npm ci
npm run build          # ng build
npm test               # unit tests: @angular/build unit-test builder with the vitest runner
npm run test:e2e       # Playwright smoke suites; boots `ng serve` itself via webServer config
```

- Node version: `engines` allows `^22.22.3 || ^24.15.0 || >=26`; `.nvmrc` (used by CI) pins 24.
- Styling is **Less**; components use the `app-` prefix; UI kit is Taiga UI 5.
- E2E specs live in `e2e/smoke/` with API mocks in `e2e/fixtures/api-mocks.ts`; every spec gets a
  fresh en-US context, so they assert English texts and `data-testid`s — never translated labels
  (use `data-testid` for language-independent locators).

### CI

`.github/workflows/dotnet.yml` (build + test, on pushes/PRs to `master`) and `frontend.yml`
(same, but only when the client path changes). Match these locally before pushing.

## Running locally

```bash
cd src/Hosts/web-debug
cp server.env.example server.env   # fill Auth__Yandex__ClientId / ClientSecret
./start-all.sh                    # Docker: PostgreSQL 17 (port 20000) + dev certs + dotnet watch + ng serve
curl -k https://localhost:7237/admin/patch-db   # apply EF migrations to both contexts
```

- Server: https://localhost:7237 (HTTP 5153); client dev server: https://localhost:4200.
- The server requires `ConnectionStrings:IdentityContext`, `ConnectionStrings:BudgetContext`,
  `Auth:Yandex:*`, `FrontendUrl`, and `AllowedOrigins` (semicolon-separated) — it refuses to start
  without them.
- `docker compose down -v` resets the DB; `rm -rf ./certs` regenerates SSL certs.
- Details: `DEVELOPMENT.md` and `src/Hosts/web-debug/README.md`.

## Conventions to follow

- **Errors**: business failures are `FluentResults` `Result`/`Result<T>` values end-to-end; controllers
  map them to HTTP (see `Controllers/Web/Middleware/ExceptionHandlingMiddleware.cs`, `HttpException`,
  and the `Errors` models) — don't throw exceptions for expected failures.
- **Use cases**: new features add a request in `Application.Contracts/UseCases` + a handler in
  `Application.UseCases`, then a thin controller action. Controllers stay mapping-only
  (`Utils/*Mapper.cs`).
- **User-authored criteria** (tagging, transfer detection, logbook) are stored as text and parsed at
  runtime by `ReadableExpressionsParser` (`Utilities/NVs.Budget.Utilities.Expressions`). Anything
  touching persistence of criteria or their evaluation must round-trip through that parser — check
  `Utilities/…Expressions.Tests` and the YAML serialization in `Utilities/…Yaml` when changing shapes.
- **Money**: amounts use the `NMoneys` library, not raw decimals.
- **Localization (frontend)**: the Angular client UI ships in English and Russian. Never hardcode
  user-facing strings in templates or TypeScript — add a key to
  `budget-client/src/app/i18n/dictionaries/en.ts` (the source of truth) **and** `ru.ts`; the
  compiler fails the build if the Russian dictionary misses an English key. Templates render keys
  via the `translate` pipe (import `TranslatePipe` in the component), TS via injected
  `I18nService`. Count-bearing labels use `translatePlural` (`prefix.one`/`prefix.other` in
  English, plus `prefix.few`/`prefix.many` in Russian). Backend-provided data (operation
  descriptions, criterion names/notes, API-returned messages) is *not* translated. Keep
  `data-testid`s language-independent — nav links are keyed by stable `nav.*` identifiers, not by
  their translated labels. Full reference: the "Localization (i18n)" section of
  `budget-client/README.md`.
- **Migrations**: two independent `DbContext`s (budget + identity) each with their own migration
  history; deployments apply them via `GET /admin/patch-db`. New migrations go into the matching
  `Migrations/` folder of the owning project.
- **Commits**: Conventional Commits with scopes matching the area — see history:
  `feat(budget): …`, `fix(identity): …`, `fix(operations): … (#NN)` referencing the PR number.
  PRs target `master`.
- **Packages**: central package management — add/update versions only in
  `src/Directory.Packages.props` (transitive pinning is enabled), never in individual `.csproj` files.

## Gotchas

- Build/test .NET from `src/`; the repo root has no solution file.
- The Angular workspace is nested two levels inside a `.csproj` folder (`Controllers/NVs.Budget.Controllers.Web.Client/budget-client/`) — the `Controllers.Web.Client` project exists to host the built SPA from the server.
- Operations use optimistic concurrency (`Version`); duplicate detection and transfer
  source/sink tagging have specific semantics — read `README.md` § "Budget settings" and
  "Import" before touching import/update flows.
- `server.env`, `certs/`, and build output are gitignored; never commit credentials.
- The API accepts and produces `application/yaml` (custom input/output formatters) — keep YAML
  support in mind when adding request/response models.
