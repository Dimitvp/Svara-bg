# Frontend E2E tests (Playwright for .NET)

Real Chromium against the locally running Docker stack. Each player in a scenario is its own
browser context, so multi-player flows (two players at a table, a kibik watching two tables)
run exactly as they would for separate users.

Not part of `Svara.slnx`, so CI's `dotnet test` doesn't pick it up — it needs the full stack.

## One-time setup

```bash
dotnet build tests/Frontend.E2E
pwsh tests/Frontend.E2E/bin/Debug/net10.0/playwright.ps1 install chromium
```

## Before a run

1. The full stack: `docker compose up -d`.
2. The E2E overlay: Identity with raised login rate limits (every browser context in a run shares
   one IP, so the normal per-IP limits - 10 sign-in hits and 5 token requests a minute - would
   throttle the suite), Game with its Svarka test hook (see below), and the house bots off (the
   suite needs empty house tables and plays hands between its own guests).

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d identity game bots
   docker restart svara-frontend   # its nginx caches Identity's old container address
   ```

   Checks run before any test and stop the run with this same hint if the overlay isn't
   applied or bots are seated at house tables. Any later `docker compose up` without the second file silently reverts it.

## Running

```bash
dotnet test tests/Frontend.E2E
```

Tests that need a full (non-guest) account — sign-in, create-table dialog, the kibik grid — read
its credentials from the environment and are skipped without them:

```bash
E2E_ADMIN_EMAIL=... E2E_ADMIN_PASSWORD=... dotnet test tests/Frontend.E2E
```

Other settings: `E2E_BASE_URL` (default `http://localhost:4200`), `E2E_IDENTITY_URL` (default
`http://localhost:5001`). Watch a run in a real window with `HEADED=1`.

`ShutdownRefundTests` take the Game service down mid-hand — `docker stop` and `docker kill` on the
`svara-game` container, then `docker start` — so they need the docker CLI on PATH and must run
against the local stack only. `E2E_GAME_CONTAINER` overrides the container name and `E2E_GAME_URL`
(default `http://localhost:5002`) where Game is reached directly.

`SvarkaTimeoutTests` need a tie, which random cards never reliably give: Game's test hook (only in
Development, only with `TestHooks__Enabled=true` from the overlay) makes the next showdown at a
table a tie. They call it with the local stack's internal key and are skipped without it:
`E2E_GAME_INTERNAL_KEY=<GAME_INTERNAL_KEY from .env>`.

## When a test fails

The last screen of every player is saved to
`bin/Debug/net10.0/e2e-artifacts/<test name>/<player>.png` and attached to the test result.

## How the reconnect scenarios simulate a network outage

`Context.SetOfflineAsync` (the same switch as DevTools → Network → Offline) blocks new requests
but, in Chromium, leaves an already-open WebSocket untouched — on its own it never drops the
SignalR connection. So every `/gamehub` socket is relayed through Playwright
(`RouteWebSocketAsync`); an outage closes both sides of it and keeps the browser offline for
the duration, which is what a real drop looks like to both the server and the SignalR client.
The relay also records every SignalR message the page receives: the cards are drawn on a
canvas, so "the player got their hand back" is asserted on the wire, not the DOM.
