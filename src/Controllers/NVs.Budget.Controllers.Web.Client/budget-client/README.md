# BudgetClient

Web app for Budget - online expence tracking and analytics service.

This project was generated using [Angular CLI](https://github.com/angular/angular-cli) version 22.2.0.

## Development server
In order to work with API server properly, app must be served via HTTPS. Current dev configuration expects to have `./certificates/dev/` folder with `nginx.crt` and `nginx.key` files. Please create your own certificate files prior to run app.

To start a local development server, run:

```bash
ng serve
```

Once the server is running, open your browser and navigate to `https://localhost:4200/`. The application will automatically reload whenever you modify any of the source files.

## UI integration tests (Playwright)

Playwright smoke tests live in `e2e/smoke` and use deterministic network mocks for:
- `/api/config`
- `/auth/whoami`
- core budget/operations API calls used by smoke scenarios

Run the suite:

```bash
npm run test:e2e
```

Run with visible browser:

```bash
npm run test:e2e:headed
```

Open Playwright UI mode:

```bash
npm run test:e2e:ui
```

CI command:

```bash
npm run test:e2e
```

## Localization (i18n)

The UI supports English and Russian. The user picks the language with the globe
button in the header; the choice is stored in `localStorage`
(`budget-app-language`) and falls back to the browser language on first visit.
Backend-provided data (operation descriptions, criterion notes, import
result messages) is not translated.

Where things live:

- `src/app/i18n/i18n.service.ts` — locale signal, persistence, `translate(key, params)`
  and `translatePlural(keyPrefix, count)`
- `src/app/i18n/translate.pipe.ts` / `translate-plural.pipe.ts` — template pipes:
  `{{ 'common.save' | translate }}`, `{{ 'operationsList.totalCount' | translatePlural: 5 }}`
- `src/app/i18n/dictionaries/en.ts` — English dictionary, the source of truth
  for the key set
- `src/app/i18n/dictionaries/ru.ts` — Russian dictionary, typed so the compiler
  enforces that every English key has a Russian counterpart

To add user-facing text, add a key to both dictionaries and use it via the
pipe (templates) or `I18nService` (TypeScript). For count-bearing labels,
declare plural categories per key prefix (`key.one`/`key.other` for English,
plus `key.few`/`key.many` for Russian).
