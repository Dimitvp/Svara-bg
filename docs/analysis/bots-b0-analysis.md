# Svara.Bots — B0 Discovery Analysis

Pure investigation of the Game service's SignalR surface, auth, table/round lifecycle, and hand
scoring, to scope a future Svara.Bots microservice that connects to `GameHub` as a real .NET
SignalR client (JWT-authenticated) calling the same hub methods a browser does. No code changes
were made for this report.

All paths are relative to the repo root.

---

## 1. GameHub contract

Hub class: `src/Services/Game/Hubs/GameHub.cs:17` — `[Authorize] public sealed class GameHub : Hub`.
Mapped at `/gamehub` (`src/Services/Game/Program.cs:206`). A second filter class,
`HubRateLimitFilter` (`src/Services/Game/Hubs/Filters/HubRateLimitFilter.cs:11`), caps every
connection at 20 invocations/second (`GameLimits.HubInvocationsPerWindow`,
`src/Services/Game/GameLimits.cs:51`) and throws `HubException` above that — relevant for a bot
that might poll or retry aggressively.

### Client → server hub methods

| Method | Params | Preconditions | Who may call |
|---|---|---|---|
| `CreateTable` | `CreateTableRequest` | Not a guest (`GameHub.cs:103`); balance > 0; `AssertCanCreateTable` (max 3 open tables/creator, `GameHub.cs:114`) | Any authenticated non-guest |
| `JoinTable` / `JoinTableWithPassword` | `tableId, chips, password?, avatarUrl?, offsetX?, offsetY?, zoom?` | `0 < chips ≤ 1,000,000` (`GameLimits.MaxChipsPerBuyIn`); not banned; password match; ≤ table `MaxBuyIn`; min buy-in = 5× ante (`Table.Join`, `Table.cs:129`); one-table-at-a-time via Redis session (`ISessionService.TryJoinTableAsync`) | Any authenticated user, including guests |
| `RejoinTable` | `tableId` | Caller must already have a seat (`GameHub.cs:217`) | Seated player whose seat is `Disconnected` |
| `RequestTableState` | `tableId` | none beyond auth | Anyone seated/observing (used on page load) |
| `UpdateTableSettings` | `tableId, CreateTableRequest` | Caller must be `AdminId`; table not mid-round (`Table.UpdateRules`, `Table.cs:158-161`) | Table admin only |
| `LeaveTable` | `tableId` | none (self-leave always allowed) | Seated player |
| `KickPlayer` / `BanPlayer` | `tableId, targetPlayerId` | Requester must be `AdminId`; not house table; cannot target self (`Table.cs:171-198`) | Table admin only |
| `DeleteTable` | `tableId` | Not house table; caller must be `AdminId` (`GameHub.cs:423-426`) | Table admin only |
| `StartRound` | `tableId` | Caller must be seated (`GetSeat`); ≥2 funded players (`DoStartRoundAsync`, `GameHub.cs:877-882`) | Any seated player — starts immediately, no vote |
| `RequestStartRound` | `tableId` | ≥2 seats; no round already in progress; no pending vote (`GameHub.cs:470-483`) | Any seated player |
| `VoteStartRound` | `tableId, accept` | Caller must be "askable" (seated, connected, funded) for a pending vote (`TableManager.RecordVote`, `TableManager.cs:80-89`) | Askable seated players |
| `FinalizeStartRound` | `tableId` | No-op unless vote pending and timeout elapsed (`GameHub.cs:531-532`) | Any client (harmless no-op otherwise) |
| `PlaceBlindBet` | `tableId, amount` | Phase = `BlindBet`; caller is `CurrentActorId`; amount ≥ ante (first) or ≥ 2× last blind (`Round.PlaceBlindBet`, `Round.cs:152-176`) | Current actor only |
| `EndBlindBetting` | `tableId` | Caller must be `CurrentActorId` (`GameHub.cs:618-619`) | Current actor only |
| `PlaceBet` | `tableId, action ("Fold"/"Call"/"Raise"), amount` | Phase = `NormalBet`/`LightBet`; caller is `CurrentActorId`; action-specific chip checks (`Round.PlaceBet`, `Round.cs:214-271`) | Current actor only |
| `DeclareLightBet` | `tableId` | Phase = `NormalBet`; caller is `CurrentActorId`; caller's chips < call amount, i.e. genuinely can't cover (`Round.DeclareLightBet`, `Round.cs:187-212`) | Current actor only, and only when short-stacked |
| `CallShowdown` | `tableId` | Caller seated; active round exists | Any seated player (triggers showdown regardless of who calls) |
| `RegisterSvarkaJoin` | `tableId, wantsToJoin` | Active pending svarka must exist; caller not already tied (`GameHub.cs:704-727`) | Non-tied seated players |
| `ContinueSvarka` | `tableId, joiningPlayerIds[]` | Caller must be one of the tied players (`GameHub.cs:742-744`) | Tied player only |
| `RefreshMyAvatar` | `avatarUrl?, offsetX?, offsetY?, zoom?` | Caller must be at a table (silently returns if not, `GameHub.cs:829-830`) | Seated player |
| `ChooseRevealCards` | `tableId, reveal` | Round phase must be `Complete`/`Svarka` (`GameHub.cs:843-844`) | Seated player with a hand |
| `WatchTable` / `WatchTableWithPassword` | `tableId, password?` | Table allows kibik; not banned; not already seated; password match | Any authenticated user (observer role) |
| `StopWatching` | `tableId` | none | Observer |
| `ApproveKibik` / `DenyKibik` | `tableId, observerPlayerId` | Only `AdminId` (deny explicitly checked, `GameHub.cs:1025`; approve delegates check into `Table.ApproveObserver`, `Table.cs:78`) | Table admin |
| `RequestJoinAsPlayer` | `tableId, chips, avatarUrl?, offsetX?, offsetY?, zoom?` | Caller must already be an observer (`GameHub.cs:1053`); chip bounds | Observer wanting to become a player |
| `ApproveKibikJoin` / `DenyKibikJoin` | `tableId, observerPlayerId, ...` | Only `AdminId` | Table admin |

### Server → client events (`Clients.X.SendAsync(...)`)

| Event | Target | DTO shape (informal) | Fires when |
|---|---|---|---|
| `TableUpdated` | Group (table) or Caller | `TableStateDto` (`Application/Dtos/TableStateDto.cs:5`) | After almost every state-changing action — the primary state-sync event (`GameHub.cs:1195-1201` `BroadcastTableState`) |
| `HandDealt` | Specific connection (`Clients.Client(connectionId)`) | `List<CardDto>` (`Application/Dtos/CardDto.cs:5`) | After `DealCards` in `DoStartRoundAsync` (`GameHub.cs:905`, via `SendHandsToPlayers`, `GameHub.cs:1206-1216`); also on rejoin (`GameHub.cs:236`) and after a Svarka redeal (`GameHub.cs:811,817`) — **sent per-connection, never to the group**, so only that player's own connection ever receives their own cards |
| `StartRoundRequested` | Group | `{tableId, requesterId, requesterName, timeoutSeconds}` | `RequestStartRound` (`GameHub.cs:485`) |
| `StartVoteUpdated` | Group | `{tableId, voters:[{playerId, vote}], remainingSeconds}` | After every vote / request (`GameHub.cs:542`) |
| `StartRoundCancelled` | Group | `{tableId, voterName, reason}` | Vote resolved but round couldn't start (`GameHub.cs:575`) |
| `RoundResult` | Group | `{tableId, winnerNames[], winnerIds[], pot, winnerCombination?, winnerScore?, isSvarka}` | Showdown completion, both normal (`RoundCompletionService.cs:55`) and Svetlo paths (`SvetloOutcomeService.cs:66,118,191`) |
| `SvarkaJoinWindow` | Specific connection (non-tied players) | `{tableId, entryFee, timeoutSeconds}` | After a tie, sent to every non-tied seated player (`RoundCompletionService.cs:105`, `SvetloOutcomeService.cs:214`) |
| `SvetloEliminated` | Group | `{tableId, svetloPlayerId, continuingPlayerIds[], reason, revealedHands[]}` | Svetlo resolves to single/multiple beaters (`SvetloOutcomeService.cs:94,140`) |
| `SvetloSvarka` | Group | `{tableId, tiedPlayerIds[], potAmount, entryFee, svetloPlayerId, participantCount, revealedHands[]}` | Svetlo resolves to a tie (`SvetloOutcomeService.cs:178`) |
| `RevealChoiceRequired` | Specific connection | `{timeoutSeconds, tableId}` | Round complete/uncontested, reveal policy requires a choice (`RoundCompletionService.cs:141`) |
| `RevealChoiceAcknowledged` | Caller only | (no payload) | After caller declines reveal (`GameHub.cs:854`) |
| `PlayerDisconnected` | Group | `{tableId, playerId}` | Disconnect grace period expires (`DisconnectTimeoutHandler.cs:73`) |
| `PlayerKicked` / `PlayerBanned` | Specific connection (target) | `tableId` (string) | `KickPlayer`/`BanPlayer` (`GameHub.cs:384`) |
| `TableDeleted` | Group | `tableId` (string) | `DeleteTable` (`GameHub.cs:440`) |
| `PublicTablesUpdated` | Group `"lobby"` | (no payload — a "go refetch the list" signal) | Any table-list-affecting change (`GameHub.cs:1203-1204`) |
| `KibikRequested` / `KibikPending` / `KibikApproved` / `KibikDenied` | Admin conn / caller / observer conn | small anonymous objects, see `GameHub.cs:974-1041` | Kibik observe/approve/deny flow |
| `KibikJoinRequested` / `KibikJoinPending` / `KibikJoinApproved` / `KibikJoinDenied` | Admin conn / caller / observer conn | small anonymous objects, see `GameHub.cs:1070-1174` | Kibik-to-player upgrade flow |

`GameHub` has no typed `Hub<TClient>` client interface — all server→client calls are untyped
`SendAsync("EventName", payload)`, so a bot's DTO contracts must be inferred from these call
sites and the anonymous objects above (there is no shared C# or TS type for these payloads other
than `TableStateDto`, `CardDto`, `RoundHistoryEntryDto`, `SeatDto`, `ObserverDto`).

---

## 2. Player-visible state

`TableStateDto` (`Application/Dtos/TableStateDto.cs:5-59`) is the table/round snapshot sent via
`TableUpdated`. It embeds `IReadOnlyList<SeatDto> Seats` for every seat, `CurrentActorId`
(`TableStateDto.cs:26,55`), `Phase`, `Pot`, `SvarkaWinnerIds`, and `Observers`.

**Own-cards-only guarantee** — confirmed at two independent points:
- `SeatDto.From` (`Application/Dtos/SeatDto.cs:22-39`) only populates `RevealedCards` when
  `seat.Status == SeatStatus.Light || (seat.CardsRevealed && seat.Status != SeatStatus.Folded)`
  (`SeatDto.cs:34-37`) — i.e. every seat in the broadcast `TableStateDto` shows other players'
  cards only once they are contractually revealed (Svetlo all-in or an explicit post-round
  reveal choice), never otherwise. `HasHand` (a bare bool, `SeatDto.cs:33`) is the only
  hole-card signal for a still-hidden hand.
- The actual hand content (`HandDealt` event, `List<CardDto>`) is sent exclusively via
  `Clients.Client(connectionId)` — a single specific SignalR connection — in
  `SendHandsToPlayers` (`GameHub.cs:1206-1216`), on rejoin (`GameHub.cs:236`), and after a Svarka
  redeal (`GameHub.cs:811,817`). It is never sent to `Clients.Group(...)`, so a player's raw hand
  never reaches any other connection.

**"It is my turn" signal** — `TableStateDto.CurrentActorId` (`TableStateDto.cs:26,55`, sourced
from `Round.CurrentActorId`, `Round.cs:82-96`). A bot must compare this string GUID against its
own player id after every `TableUpdated`.

**Legal-actions signal** — there is **no explicit "legal actions" field** in `TableStateDto` or
any event. A client (bot or browser) must derive legality itself from `Phase` (e.g. `BlindBet` →
`PlaceBlindBet`/`EndBlindBetting` are legal; `NormalBet` → `PlaceBet`/`DeclareLightBet`) combined
with each seat's own `Chips`/`ChipsWagered` to compute the call amount, mirroring the server-side
checks in `Round.PlaceBet` (`Round.cs:214-271`) and `Round.DeclareLightBet` (`Round.cs:187-212`).
The frontend Angular client duplicates this arithmetic client-side; a bot will have to do the
same, or call and interpret `HubException` failures reactively — see Open Questions.

---

## 3. Turn flow

**Turn-action timeout / auto-fold** — Yes. `TurnTimeoutService`
(`Application/Services/TurnTimeoutService.cs:10-76`) arms a 30-second backstop
(`GameLimits.TurnActionTimeoutSeconds`, `GameLimits.cs:49`) whenever `Round.CurrentActorId` is
set during `BlindBet`/`NormalBet` (`TurnTimeoutService.cs:24`), via `Sync(table)` called after
every broadcast (`GameHub.cs:1200`, `RoundCompletionService.cs:123`, `SvetloOutcomeService.cs:238`,
etc.). On elapse, `TurnTimeoutHandler.HandleTimeoutAsync`
(`Hubs/TurnTimeoutHandler.cs:19-62`) re-validates the actor/phase is still current, then applies
a default action: during `BlindBet` it ends blind betting (skip); during `NormalBet` it force-folds
the idle player via `round.PlaceBet(seat, BetAction.Fold, 0)` (`TurnTimeoutHandler.cs:51`). This
is purely a server-side backstop — it does **not** depend on any client-side countdown; a bot
that simply never acts will be auto-folded/skipped after 30s, same as an idle human.

There is a separate **disconnect grace period**: `DisconnectGracePeriodService`
(`Application/Services/DisconnectGracePeriodService.cs:8-66`) gives a disconnected seat 15s
(`GameLimits.DisconnectGracePeriodSeconds`, `GameLimits.cs:16`) before
`DisconnectTimeoutHandler.HandleTimeoutAsync` (`Hubs/DisconnectTimeoutHandler.cs:18-80`) removes
the seat via `table.Leave(playerId)`, refunds any pot as appropriate, and broadcasts
`PlayerDisconnected`.

**VoteStartRound flow** — `RequestStartRound` computes the "askable" set (seated, not
Out/Disconnected, `Chips > 0`, `GameHub.cs:477-480`) and calls
`ITableManager.TryRequestStart` → `TableEntry.TrySetStartVote` (`TableManager.cs:59-77`), which
implicitly records the requester's own "yes" vote. Each `VoteStartRound(tableId, accept)` call
records into `TableEntry.RecordVote` (`TableManager.cs:80-89`) and rebroadcasts
`StartVoteUpdated` with a live snapshot (`StartVoteSnapshot`,
`Application/Services/StartVoteSnapshot.cs`). Once every askable player has responded
(`snapshot.AllResponded`, checked at `GameHub.cs:516`) the vote finalizes immediately; otherwise
any client can call `FinalizeStartRound` once its local 30-second countdown
(`GameLimits.StartVoteTimeoutSeconds`, `GameLimits.cs:35`) elapses (`GameHub.cs:525-535`) — the
server independently re-checks `snapshot.RemainingSeconds > 0` (`GameHub.cs:532`) before doing
anything, so this is safe to call speculatively/early from a bot. Non-responders are treated as
"sit out this round only," not blocking. The round only actually starts if ≥2 funded players
said yes (`DoStartRoundAsync`, `GameHub.cs:877-882`).

**Svarka (tie) flow** — On a tie, `RoundCompletionService`/`SvetloOutcomeService` store winner
ids via `ITableManager.StoreSvarkaWinners` and push `SvarkaJoinWindow` (with `entryFee` and a
15s `GameLimits.SvarkaJoinTimeoutSeconds`, `GameLimits.cs:27`) to every non-tied seated player
(`RoundCompletionService.cs:94-111`, `SvetloOutcomeService.cs:202-220`). A non-tied player who
wants in calls `RegisterSvarkaJoin(tableId, true)` (`GameHub.cs:704`), which just records intent
server-side (`ITableManager.RegisterSvarkaJoin`) and rebroadcasts `TableUpdated` — it does **not**
itself start the new round. Only a **tied** player can call `ContinueSvarka(tableId,
joiningPlayerIds[])` (`GameHub.cs:729`, guarded at `GameHub.cs:743-744`), which merges
server-registered joiners with any ids passed explicitly, validates each joiner can afford the
entry fee (`round.Pot.SvarkaCost`, `GameHub.cs:761-771`), and calls `table.ContinueSvarka(...)`
(`Table.cs:277-313`) to deal a fresh Svarka round. **A bot playing a tied hand must itself decide
when to call `ContinueSvarka`** — there is no server-side auto-continue after the 15s window;
the window is purely informational for non-tied bystanders and its expiry is never enforced
server-side (see Open Questions).

**Svetlo (light bet / all-in reveal) flow** — A player declares light via
`DeclareLightBet(tableId)`, which the server only accepts when the caller genuinely cannot cover
the call (`Round.DeclareLightBet`, `Round.cs:194-201`, throws otherwise). The seat is revealed
immediately (`Seat.DeclareLight`, `Seat.cs:89-101`), the hub broadcasts `TableUpdated`
**before** resolving so clients see the revealed cards (`GameHub.cs:681-682`), then the hub
calls `round.ResolveSvetloOutcome` (`Round.cs:299-361`) synchronously and dispatches one of
`SvetloWins`/`SingleWinner`/`NormalContinue`/`Svarka` outcomes via `ISvetloOutcomeService`
(`SvetloOutcomeService.cs:43-224`) — **no further client input is required** for a
Svetlo/all-in resolution; it plays out entirely server-side once declared. Zero-chip players are
auto-declared Svetlo without any client call at all (`Round.TryAutoSvetlo`/`TryAutoSvetloFromBlind`,
`Round.cs:391-453`, orchestrated by `SvetloOutcomeService.TryHandleAutoSvetloAsync`,
`SvetloOutcomeService.cs:20-41`, invoked after nearly every betting action in `GameHub.cs`
e.g. lines 603, 631, 666).

---

## 4. Auth

**Token issuance (Identity)** — Built on OpenIddict (`Program.cs:85-189` in
`src/Services/Identity/Program.cs`), endpoints `/connect/authorize`, `/connect/token`,
`/connect/userinfo`, `/connect/logout` (`Program.cs:91-94`). Three flows are wired:
- **Authorization Code + PKCE** — `AuthorizeController`
  (`Controllers/AuthorizeController.cs:35-99`), used by the browser SPA; requires an interactive
  cookie-authenticated session, not usable headlessly by a bot without a real login UI.
- **Password (ROPC) grant** — `PasswordGrantHandler`
  (`Application/PasswordGrantHandler.cs:18-48`), registered via
  `options.AllowPasswordFlow()` + `UseScopedHandler<PasswordGrantHandler>()`
  (Identity `Program.cs:158-160`). Looks up by email or username, validates the password via
  `UserManager.CheckPasswordAsync`, and issues a token carrying `sub`, `email`, `name`, and role
  claims, with `resources("game-api","stats-api","chat-api")` (`PasswordGrantHandler.cs:32-42`).
  **This is the most direct headless path for a bot** — a bot service account with a real
  username/password could call `/connect/token` with `grant_type=password`. Note the comment at
  Identity `Program.cs:155-157`: "the only password-grant client is `svara-dev-cli`, seeded only
  in Development" (`Data/DataSeeder.cs` — not read in this pass) — i.e. **in the current
  OpenIddict client-application registrations, password grant may only be permitted for a
  dev-only client; a production bot client would need its own registered OpenIddict application
  with the `password` grant permission.** See Open Questions.
- **Guest grant** — `GuestGrantHandler` (`Application/GuestGrantHandler.cs:19-99`), custom grant
  type `urn:svara:params:oauth:grant-type:guest`, registered via `AllowCustomFlow` (Identity
  `Program.cs:164-166`). Creates a throwaway `ApplicationUser` (`IsGuest = true`,
  `GuestGrantHandler.cs:82-91`), a `UserProfile` with `Chips = 1000` (`GuestGrantHandler.cs:22,50`),
  and issues a token with an extra `is_guest: "true"` claim (`GuestGrantHandler.cs:62`). Per
  Identity `Program.cs:162-163`, "Only `svara-spa` has the permission" for this grant — so it is
  also client-gated. Tokens are 15-minute access tokens / 7-day refresh tokens
  (`Program.cs:120-121`).

**GameHub's auth requirements** — `[Authorize]` at the class level (`GameHub.cs:16`), standard
JWT bearer validation configured in Game `Program.cs:33-56`: `Authority` = Identity's internal
container URL, `Audience = "game-api"`, `MapInboundClaims = false`. Critically, SignalR cannot
attach an `Authorization` header on WebSocket upgrade requests from a browser, so the token is
passed as `?access_token=...` on the query string and explicitly extracted only for the
`/gamehub` path (`Program.cs:47-55`) — **a .NET SignalR client must do the same**, i.e. configure
`HubConnectionBuilder.WithUrl(url, opts => opts.AccessTokenProvider = () => ...)`, which the
`Microsoft.AspNetCore.SignalR.Client` package handles by appending `access_token` to the query
string automatically for WebSocket/SSE transports — matches the pattern the Angular frontend
uses at `src/Frontend/src/app/services/game-hub.service.ts:59-61`
(`accessTokenFactory: () => this.auth.getToken() ?? ''`). Inside hub methods, the player identity
is derived from the JWT's `sub` claim (`GameHub.GetPlayerId`, `GameHub.cs:1184-1191`, via
`ClaimsPrincipalExtensions.GetSubjectId`, `Shared/Infrastructure/Security/ClaimsPrincipalExtensions.cs:12-13`)
and display name from `name`/`ClaimTypes.Name`/`preferred_username`
(`ClaimsPrincipalExtensions.cs:19-23`). `Context.User.IsGuest()`
(`ClaimsPrincipalExtensions.cs:26-27`) gates the guest-forbidden `CreateTable` check
(`GameHub.cs:103-104`).

**Service-to-service auth** — There is **no OAuth client-credentials grant** anywhere in the
codebase searched. Instead, Game→Identity chip-sync traffic
(`Infrastructure/IdentityChipsClient.cs`) and Identity→Stats/Chat traffic both use a shared-secret
`X-Internal-Key` header validated with a constant-time comparison
(`Shared/Infrastructure/Security/InternalApiKey.cs:18-26`, checked e.g. in Identity's
`Controllers/InternalController.cs:26,42`). This mechanism is for backend-to-backend machine
calls, not for issuing a player-identity JWT — a future Svara.Bots service would still need to go
through the normal token endpoint (most plausibly the password grant) to get a per-bot player JWT
for GameHub, not the internal API key.

**Guest account creation** — see Guest grant above; guests get a real `PlayerId` (GUID) as any
user, 1000 starting chips, and cannot `CreateTable` (`GameHub.cs:103-104`) but can otherwise join
tables/place bets like any player. A background job periodically cleans up stale guest accounts
(`Infrastructure/GuestAccountCleanupJob.cs`, not read in depth this pass).

---

## 5. Table lifecycle

**Joining a seat** — `GameHub.JoinTable`/`JoinTableWithPassword` → `JoinTableCore`
(`GameHub.cs:144-206`). Validates chip bounds, checks for an existing `Disconnected` seat
(routes to reconnect instead of a fresh buy-in, `GameHub.cs:157-162`), ban list, password,
table's `MaxBuyIn` cap, and a Redis one-table-at-a-time session lock
(`ISessionService.TryJoinTableAsync`). The actual seat creation is `Table.Join`
(`Domain/Aggregates/Table.cs:112-139`), which additionally enforces capacity
(`Rules.MaxPlayers`), no duplicate seat, and a **minimum buy-in of 5× the table's ante**
(`Table.cs:129-132`). On success the hub deducts the buy-in from the player's Identity-side
balance immediately (`_chipsService.AddChipsAsync(playerId, -chips, ...)`, `GameHub.cs:201`) —
**chips are provided by the caller as a `decimal` parameter to `JoinTable`, not looked up
server-side from Identity** (contrast with `CreateTable`, which does call
`_chipsService.GetChipsAsync` just to check `balance > 0`, `GameHub.cs:108-110`). A bot must
supply its own intended buy-in amount and is trusted (subject to `MaxChipsPerBuyIn` and the
table's own `MaxBuyIn`) not to over-claim; the actual deduction only happens after the domain
`Table.Join` succeeds, with a Redis-session compensating rollback if it fails
(`GameHub.cs:183-192`, marked `// BUG-07`).

**Leaving a seat** — `GameHub.LeaveTable` (`GameHub.cs:287-342`). Captures the seat's current
chip balance and any in-flight pot, calls `Table.Leave` (which auto-folds the seat if mid-round,
`Table.cs:209-217`, and transfers `AdminId` off the leaver if needed, `Table.cs:222-226`),
handles auto-win/pot-abandonment edge cases when few players remain, and finally credits the
player's Identity balance with their remaining chips (`GameHub.cs:338-339`). The same
"snapshot chips → Leave → credit" pattern is duplicated for `KickPlayer`/`BanPlayer`
(`GameHub.cs:350-416`) and for the disconnect-timeout path (`DisconnectTimeoutHandler.cs:26-71`).

**Chip-count-hits-zero handling** — `Seat.ResetForNewRound` (`Domain/Entities/Seat.cs:218-227`)
sets `Status = Chips > 0 ? SeatStatus.Waiting : SeatStatus.Out` at the start of each new round —
so a broke seat is marked `SeatStatus.Out` (`Domain/Enums/SeatStatus.cs:9`, "eliminated — no
chips remaining") but **stays at the table** (not physically removed); it's simply excluded from
future rounds (`Table.StartRound` filters `s.Status is not SeatStatus.Out`, `Table.cs:255-256`)
and never counted as "askable" for start-round votes (`GameHub.cs:477-480`). A broke seat is only
actually removed from the table via an explicit `LeaveTable`/`KickPlayer`/`BanPlayer` call or a
disconnect timeout — going to `Out` status alone does not auto-eject the seat. Mid-round,
`DeclareLight`/auto-Svetlo already handle the 0-chip-during-a-hand case by forcing an all-in
reveal rather than removal (`Round.cs:187-212, 369-453`).

---

## 6. Hand scoring

`IHandScorer` (`src/Shared/Domain/Services/IHandScorer.cs:12-23`) and its implementation
`HandScorer` (`src/Shared/Domain/Services/HandScorer.cs:11-51`) — a stateless chain-of-responsibility
over `IHandEvaluator` nodes (`ThreeAcesEvaluator → ThreeOfAKindEvaluator → TwoAcesEvaluator →
TwoSevensEvaluator → FlushEvaluator → ThreeSevensEvaluator → HighCardEvaluator`,
`HandScorer.cs:42-47`) — live in **`src/Shared/Svara.Shared.csproj`**, the `Svara.Shared` domain
project (not `Svara.Shared.Infrastructure`, a sibling project).

Checked `Svara.Shared.csproj` (`src/Shared/Svara.Shared.csproj:1-14`) directly: it has **zero
`PackageReference` entries and zero `ProjectReference` entries** — it only targets `net10.0` with
`ImplicitUsings`/`Nullable` enabled, and explicitly excludes the nested `Infrastructure\` folder
from its own compile glob (`Svara.Shared.csproj:9-12`). By contrast,
`Svara.Shared.Infrastructure.csproj` (`src/Shared/Infrastructure/Svara.Shared.Infrastructure.csproj`)
pulls in `Serilog.AspNetCore`/`Serilog.Enrichers.Environment` and is a **separate assembly**.
`Svara.Game.csproj` (`src/Services/Game/Svara.Game.csproj:29-32`) references both project files
independently.

**Conclusion**: `Svara.Shared` (containing `IHandScorer`, `HandScorer`, all `IHandEvaluator`
implementations, `Card`, `Deck`, `HandCombination`, `TableRules`, and the shared enums) is a
genuinely clean, dependency-free domain-only class library. A `Svara.Bots` project could add a
plain `ProjectReference` (or, more cleanly, a packaged reference) to `Svara.Shared.csproj` alone
to reuse the exact same hand-scoring/combination logic for bot decision-making, without pulling
in ASP.NET Core, EF Core, SignalR, or any other infrastructure package — it would only need to
also depend on `Microsoft.AspNetCore.SignalR.Client` (a NuGet package, not a project reference)
to actually talk to `GameHub`.

---

## 7. Risks for a non-browser (headless bot) SignalR client

1. **SignalR-level reconnect does not automatically rejoin the table group** — this is the most
   significant concrete risk found. The Angular client uses
   `.withAutomaticReconnect()` (`src/Frontend/src/app/services/game-hub.service.ts:62`), and its
   `onreconnected` handler only flips a `connected` flag / shows a toast
   (`game-hub.service.ts:101-105`) — it never calls `RejoinTable` or `RequestTableState` after a
   pure transport-level reconnect (confirmed: no reference to `RejoinTable`/`rejoinTable` exists
   anywhere under `src/Frontend/src`). The *only* rejoin path implemented client-side is a
   **full-page-reload** flow using `sessionStorage` + calling `JoinTable` again on `ngOnInit`
   (`src/Frontend/src/app/game/game-table.ts:282-297`), which the server routes into
   `PerformRejoinAsync` because the seat is still `Disconnected`
   (`GameHub.cs:157-162, 223-237`). Server-side, `OnDisconnectedAsync` fires on the *old*
   connection as soon as the transport drops — well before the client's automatic reconnect
   completes — and immediately starts the 15-second disconnect grace period
   (`GameHub.cs:74-77`, `DisconnectGracePeriodService.cs:14-53`). Because nothing calls
   `RejoinTable`/`RequestTableState`/`JoinTable` after a same-process SignalR reconnect, a bot
   (or a human who doesn't reload the page) that merely blips its network connection will have
   its *new* connection silently missing from the table's SignalR group — it stops receiving
   `TableUpdated`/`RoundResult`/etc. — and will still be auto-folded/removed by the grace-period
   timer 15 seconds later regardless of the fact its socket "reconnected." **A bot client must
   explicitly call `RejoinTable(tableId)` (or `RequestTableState`) itself inside its own
   `HubConnection.Reconnected` handler** — it cannot rely on copying the existing frontend
   pattern, because the existing frontend doesn't actually handle this case either.

2. **30-second turn-action timeout is a hard backstop, not a hint** — `TurnTimeoutService`
   (`GameLimits.TurnActionTimeoutSeconds = 30`, `GameLimits.cs:49`) will auto-fold/auto-skip a
   bot exactly as it would an idle human. A bot must act well within 30s of becoming
   `CurrentActorId`, and should not assume any grace beyond this.

3. **No server-side auto-continue for Svarka** — the 15-second `SvarkaJoinTimeoutSeconds` window
   (`GameLimits.cs:27`) sent via `SvarkaJoinWindow` is purely informational for non-tied
   bystanders; nothing in `RoundCompletionService`/`SvetloOutcomeService`/`GameHub` forces
   `ContinueSvarka` to fire when that timer elapses (unlike the turn-action and start-vote
   timeouts, which do have server-side enforcement). If a tied bot never calls `ContinueSvarka`,
   the table simply stalls in `RoundPhase.Svarka` indefinitely (confirmed by grep — no
   background service or timeout handler references `ContinueSvarka` or a Svarka-specific
   timeout). A bot that can be a Svarka party must reliably call `ContinueSvarka` itself; there
   is no fallback.

4. **`StartRound` vs `RequestStartRound`/`VoteStartRound`** — `StartRound` (`GameHub.cs:447-453`)
   starts a round immediately with no vote, no consent from other seated players, as long as ≥2
   are funded. A bot using `StartRound` directly (instead of the vote flow) will unilaterally
   force a round to start for every seated human — likely undesirable/surprising UX if a bot
   shares a table with humans; the vote flow (`RequestStartRound`/`VoteStartRound`/
   `FinalizeStartRound`) is presumably the intended path for shared/human-mixed tables.

5. **Client-side legality computation isn't mirrored server-side as data** — as noted in §2,
   `TableStateDto` never tells a client which actions are currently legal or what the exact call
   amount is; the Angular client (not audited line-by-line here) presumably recomputes this from
   `SeatDto.Chips`/`ChipsWagered`/`Phase` the same way `Round` does internally. A bot must
   reimplement this arithmetic (or a subset of it) client-side to decide what to send, and any
   mismatch will simply surface as a rejected `HubException`, not a structured "invalid action"
   response — a bot needs to treat every `PlaceBet`/`PlaceBlindBet`/`DeclareLightBet` invocation
   as fallible and catch/parse the Bulgarian-language `HubException.Message` text
   (see e.g. `Round.cs:159-165, 196-201, 259-261`) rather than relying on structured error codes.
   There is no separate machine-readable error code/enum for these validation failures anywhere
   in `Round`/`GameHub` — every failure surfaces as a free-text Bulgarian string.

6. **All error messages are Bulgarian free text** — every domain-level validation failure in
   `Round`/`Table`/`Seat`/`GameHub` throws with a Bulgarian-language message (e.g.
   `"Не е твой ред."`, `Round.cs:566`; `"Сляпото залагане трябва да е поне..."`, `Round.cs:160-161`).
   If Svara.Bots ever needs to branch its behavior on *why* an action was rejected (rather than
   just "it failed, try something else"), it will need to either match on these Bulgarian
   strings or the domain layer would need new structured error codes — neither exists today.

7. **Rate limiting is aggressive but flat** — `HubRateLimitFilter` allows only 20 invocations/sec
   per connection with `QueueLimit = 0` (immediate `HubException` above the cap,
   `Hubs/Filters/HubRateLimitFilter.cs:22-33`). A bot polling `RequestTableState` or firing many
   rapid actions (e.g. a loop that retries on `HubException`) could trip this; worth pacing bot
   action loops deliberately.

8. **No animation/UI-pacing dependency was found in the server code itself** — `Round`,
   `Table`, `SvetloOutcomeService`, and `RoundCompletionService` do not `await` anything tied to
   client rendering; the deliberate ordering seen (e.g. "Broadcast LightBet state BEFORE
   resolving so clients see revealed cards," `GameHub.cs:681-682`, `SvetloOutcomeService.cs:31-33`)
   is just event-ordering for UI correctness, not a timing dependency a bot needs to replicate —
   a bot can safely process events as fast as they arrive.

---

## Open questions

- **Is a bot-usable OpenIddict client actually registered?** The `password` grant is described
  in comments as gated to a dev-only client `svara-dev-cli` (Identity `Program.cs:155-157`), and
  the guest grant is gated to `svara-spa` (`Program.cs:162-163`). `src/Services/Identity/Data/DataSeeder.cs`
  (which seeds OpenIddict client applications) was not read in this pass — it needs to be audited
  to confirm exactly which grant types/scopes/resources any given `client_id` is permitted, and
  whether a new bot-specific client application (with `password` grant + `game-api`/`chat-api`
  resources) would need to be added to that seeder for production use.
- **Exact legality/call-amount formulas the Angular client uses** were not independently
  re-derived from `src/Frontend` TypeScript in this pass (only confirmed they are *not* sent by
  the server) — worth a follow-up read of the betting-related Angular components/services to
  make sure a bot's local recomputation of "call amount"/"min raise" exactly matches
  `Round.PlaceBet`'s server-side arithmetic (`Round.cs:214-271`), since a bot obviously cannot
  tolerate the same soft UX slack a human forgives.
- **`GuestAccountCleanupJob`** (`src/Services/Identity/Infrastructure/GuestAccountCleanupJob.cs`)
  was located but not read in depth — if bots were provisioned as guest accounts (simplest, no
  client registration needed) rather than real password-grant accounts, it's worth confirming
  this cleanup job wouldn't delete/expire long-lived bot accounts mid-session.
- **Whether any hub method assumes a *human-scale* minimum delay between actions** beyond the
  flat 20/sec rate limiter (e.g. any deliberate `Task.Delay` for pacing) was not found by search,
  but the codebase is large enough that a targeted grep for `Task.Delay` across
  `src/Services/Game` beyond the timeout/reveal services documented above would be worth a
  follow-up if a bot needs to act unusually fast (e.g. faster than the ~1s a human needs to
  click a button).
- **DataSeeder / house table seeding** (`Infrastructure/HouseTableSeederService.cs`) creates
  tables under a fixed `HousePlayerId` (`TableManager.cs:207`) — whether bots are meant to
  populate these house tables specifically, or player-created tables, is a product decision this
  report can't resolve from code alone.

---

## F1 — Buy-in balance verification

**Verdict: VULNERABLE.** A player (bot or human) can seat themselves with an arbitrary chip
amount — up to the global cap and any table `MaxBuyIn` — regardless of their real Identity-side
balance, and the shortfall is silently absorbed rather than rejected or rolled back.

### 1. `IdentityChipsClient.AddChipsAsync`

`src/Services/Game/Infrastructure/IdentityChipsClient.cs:19-36`. Sends
`PATCH api/internal/players/{playerId}/chips` with body `{ delta }`. On a non-success HTTP status
it only **logs an error and returns** (`IdentityChipsClient.cs:27-30`, `// BUG-7` comment already
flags this) — the method's return type is `Task`, not `Task<bool>`/`Task<Result>`, so the caller
in `GameHub` has **no way to observe failure**. A thrown exception (network error, Identity down)
is likewise caught and only logged (`IdentityChipsClient.cs:32-35`). Either way, `GameHub`
proceeds as if the deduction succeeded.

### 2. Identity internal endpoint — no balance floor check

`src/Services/Identity/Controllers/InternalController.cs:36-52`, `AdjustChips`:

```csharp
profile.Chips = Math.Max(0m, profile.Chips + body.Delta);
await _db.SaveChangesAsync();
return NoContent();
```

There is **no check that `profile.Chips + body.Delta >= 0` before applying it** — a delta that
would drive the balance negative is silently **clamped to 0** instead of being rejected. The
endpoint always returns `204 NoContent`; there is no distinct "insufficient funds" response the
caller could branch on even if `IdentityChipsClient` did propagate failures. **No DB constraint
either** — the `Chips` column is defined as plain `numeric(18,2) nullable:false`
(`Migrations/20260515113416_AddUserProfile.cs:41`); no `CHECK (chips >= 0)` or equivalent exists
in any migration.

Net effect: a player with a real balance of, say, 50 chips who triggers a `-1,000,000` delta will
simply have their Identity balance clamped to `0`, with `204 NoContent` returned as if the
deduction were legitimate. Nothing downstream — `IdentityChipsClient` or `GameHub` — ever learns
the requested deduction wasn't actually honored in full.

### 3. `JoinTableCore` — seat created before deduction, no upfront balance check, no rollback

`src/Services/Game/Hubs/GameHub.cs:144-206`. The `chips` parameter is **entirely client-supplied**
and is bounds-checked only against static limits, never against the caller's actual balance:
- `0 < chips ≤ GameLimits.MaxChipsPerBuyIn` (1,000,000) — `GameHub.cs:146-147`
- `chips ≤ table.Rules.MaxBuyIn` if the table creator set one — `GameHub.cs:176-178`
- `chips ≥ 5 × ante` (domain minimum) — enforced inside `Table.Join`, `Domain/Aggregates/Table.cs:129-132`

None of these compare `chips` to the player's real Identity balance. `_chipsService.GetChipsAsync`
— the only balance lookup that exists anywhere in `GameHub` — is called **exactly once in the
whole file**, inside `CreateTable` (`GameHub.cs:108`), to check `balance > 0` before allowing a
table to be *created*; it is never called in the join path.

Sequencing confirms the seat is real before any deduction is attempted:
1. `table.Join(playerId, chips, ...)` at `GameHub.cs:186` — creates the `Seat` with
   `Seat.Chips = chips` taken verbatim from the caller's parameter (`Table.cs:134`,
   `Domain/Entities/Seat.cs` constructor). The seat is now live at the table — the player can
   immediately bet, win, and have `LeaveTable`/`KickPlayer` credit `seat.Chips` back to their
   Identity balance (`GameHub.cs:293,338-339`) as real, spendable value.
2. Only *after* that succeeds does the hub fire `_chipsService.AddChipsAsync(playerId, -chips, ...)`
   at `GameHub.cs:201` — a **fire-and-forget deduction with no result checked**.

There is **no rollback of the seat** if the deduction fails or is silently clamped — contrast this
with the Redis session lock a few lines above, which *is* explicitly compensated on domain
rejection (`// BUG-07` comment, `GameHub.cs:183-192`: `table.Join` throwing triggers
`_sessions.LeaveTableAsync`). No equivalent compensation exists for the chip deduction — the
developer's own `BUG-07`/`BUG-7` comments acknowledge the failure-to-persist case but the code
still treats it as non-fatal.

**Concretely:** a player with a real balance of 0 (or any amount) can call
`JoinTable(tableId, 1_000_000, ...)` (subject only to the table's `MaxBuyIn` if the admin set one)
and be seated with 1,000,000 chips they never owned. Identity's balance for that player is
simply clamped to 0 — no error, no rejection, no seat removal.

### 4. `RequestJoinAsPlayer` → `AutoJoinKibikAsync` / `ApproveKibikJoin` — same pattern

- `AutoJoinKibikAsync` (`GameHub.cs:1078-1108`, used for house tables with no human admin): same
  shape — `table.Join(playerId, chips, ...)` at `GameHub.cs:1094` before
  `_chipsService.AddChipsAsync(playerId, -chips, ...)` at `GameHub.cs:1103`. No `GetChipsAsync`
  call, no rollback on deduction failure.
- `ApproveKibikJoin` (`GameHub.cs:1111-1158`): identical — `table.Join(observerId, chips, ...)`
  at `GameHub.cs:1141` before `AddChipsAsync(observerId, -chips, ...)` at `GameHub.cs:1150`. Here
  `chips` is a parameter on the *admin's* approve call, which the Angular client presumably
  populates by echoing the `chips` value the observer sent in the original
  `KibikJoinRequested` payload (`GameHub.cs:1072`) — but the server does not re-validate it
  against anything besides `table.Rules.MaxBuyIn`. The original untrusted value from
  `RequestJoinAsPlayer` (`GameHub.cs:1047`, same `0 < chips ≤ MaxChipsPerBuyIn` check only,
  `GameHub.cs:1056-1057`) is what ultimately reaches `Table.Join` regardless of which of the two
  code paths is taken. Same vulnerability, same absence of a balance check or rollback.

### 5. Concurrency — Redis session lock does **not** cover this vulnerability (and isn't itself racy)

`SessionService.TryJoinTableAsync` (`src/Services/Game/Infrastructure/Redis/SessionService.cs:16-54`)
uses a single atomic Lua script (`EVAL` of a combined `GET` + conditional `SET`) keyed on
`user-table:{playerId}`, so two concurrent `JoinTable` calls from the **same player** to
**different tables** cannot both succeed — the second one's script observes the key already set
to the first table's id and returns `0`, which `JoinTableCore` turns into
`HubException("Вече си на друга маса.")` (`GameHub.cs:180-181`). This part is race-free by
construction (no TOCTOU window — the comment at `SessionService.cs:14-15` confirms this was a
deliberate fix). Double-seating on the *same* table is separately guarded by an in-memory
`lock (_lock)` inside `Table.Join` itself (`Table.cs:121-126`, checks `_seats.Any(s =>
s.PlayerId == playerId)`).

However, **none of this is the actual attack surface here** — the balance-inflation exploit needs
no concurrency at all. A single `JoinTable` call with an inflated `chips` value is sufficient; the
session lock only ever constrains *which table* a player can be seated at simultaneously, never
*how many chips* they're allowed to claim relative to their real balance.

### Proposed fix (description only — no code changes made)

1. **Make the balance check authoritative, not decorative.** In `JoinTableCore` (and
   `AutoJoinKibikAsync` / `ApproveKibikJoin`), call `_chipsService.GetChipsAsync(playerId)` before
   `table.Join(...)` and reject with `HubException` if `chips > balance` (mirroring the existing
   `balance <= 0` check already done for `CreateTable`).
2. **Make the Identity-side deduction fail closed, not clamp.** `AdjustChips` should return an
   error status (e.g. `409 Conflict` / a typed "insufficient funds" response) when
   `profile.Chips + body.Delta < 0`, instead of silently flooring to `0` and returning `204`. Any
   legitimate negative-delta caller (buy-in, penalty) should get a real failure signal it can act
   on.
3. **Make `IdentityChipsClient.AddChipsAsync` return a result the caller must check**, and have
   `GameHub` roll back the seat (`table.Leave`/equivalent) plus the Redis session entry — the same
   compensation pattern already used for `table.Join` throwing — whenever the deduction fails or
   is rejected under fix #2. This closes the "seat created but never actually paid for" window
   that exists today regardless of fix #1 (e.g. a genuine race between balance check and
   deduction, or an Identity outage).
4. Longer-term: add a DB-level `CHECK (chips >= 0)` constraint on `UserProfiles.Chips` as a
   defense-in-depth backstop against any future code path that forgets the application-level check.

---

## F1a callers

Diagnosis for fix #2/#3 above, scoped to `src/Services/Identity` per task F1a. Every caller of
`IdentityChipsClient.AddChipsAsync` (Game's HTTP client for `InternalController.AdjustChips`),
found by searching all services:

| Caller | Delta sign | Purpose |
|---|---|---|
| `GameHub.cs:201` (`JoinTableCore`) | **negative** (`-chips`) | Buy-in |
| `GameHub.cs:1103` (`AutoJoinKibikAsync`) | **negative** (`-chips`) | Buy-in (house-table kibik) |
| `GameHub.cs:1150` (`ApproveKibikJoin`) | **negative** (`-chips`) | Buy-in (admin-approved kibik) |
| `GameHub.cs:326` (`LeaveTable`, abandoned-round refund) | positive | Credit |
| `GameHub.cs:339` (`LeaveTable`, remaining stack) | positive | Credit |
| `GameHub.cs:404` (`RemovePlayerFromTableAsync`, abandoned-round refund) | positive | Credit |
| `GameHub.cs:415` (`RemovePlayerFromTableAsync`, remaining stack) | positive | Credit |
| `GameHub.cs:444` (`DeleteTable` refunds) | positive | Credit |
| `DisconnectTimeoutHandler.cs:53` (abandoned-round refund) | positive | Credit |
| `DisconnectTimeoutHandler.cs:71` (remaining stack on timeout removal) | positive | Credit |

(`Program.cs:224-231`'s `NoOpIdentityChipsService` is a local-dev stub, not a real caller.)

**Result: every negative-delta caller is exactly one of the three buy-in call sites the task
pre-identified — no STOP condition triggered.** All other 7 callers are credits (positive delta)
on leave/kick/ban/delete/disconnect-timeout and are unaffected by hardening `AdjustChips` to
reject negative deltas.

**Related but out-of-scope finding:** `AdminOperationsService.AdjustChipsAsync`
(`Application/Services/AdminOperationsService.cs:134-149`), reached via `AdminController`
(`api/admin/users/{userId}/chips`, JWT-admin-role-gated) and `AdminInternalController`
(`api/internal/admin/users/{userId}/chips`, `X-Internal-Key`-gated, used by the separate
Svara.Admin service) is a **third, independent** chip-mutation path that also accepts a negative
delta and also clamps rather than rejects: `actualDelta = delta >= 0 ? delta : Math.Max(delta,
-profile.Chips)` (`AdminOperationsService.cs:144`). It does **not** call
`InternalController.AdjustChips` or `IdentityChipsClient` — it mutates `UserProfile.Chips`
directly via its own read-then-write against the same `ApplicationDbContext`. It is not a buy-in
path (it's manual admin/support chip adjustments) and is therefore outside this task's literal
STOP condition ("caller of `AddChipsAsync`"/"client of `InternalController.AdjustChips`"), and
outside F1a's scope as scoped by the task. It is **not touched by this change** and still has its
own non-atomic read-then-write with silent clamping — worth a follow-up ticket, since it's the
same class of bug in a sibling code path, just with a much smaller blast radius (admin-only, not
reachable by arbitrary players).

---

## F1a — Atomic chip debit (implemented)

Branch: `feature/f1a-atomic-chip-debit` (off `main`). Scope respected: `src/Services/Identity`
and its test project only — `src/Services/Game` was not touched.

**Step 1 — `POST api/internal/chips/{userId}/debit`** (`Controllers/InternalController.cs`):
same `X-Internal-Key` gate as the existing endpoints; `amount <= 0` → `400`; atomic single-statement
conditional update — `_db.UserProfiles.Where(p => p.UserId == id && p.Chips >= body.Amount)
.ExecuteUpdateAsync(s => s.SetProperty(p => p.Chips, p => p.Chips - body.Amount), ct)` — no
read-then-write; `0` rows affected (insufficient balance *or* unknown user — indistinguishable by
design, matching the task's spec) → `409`; success → `200 { newBalance }`.

**Step 2 — `AdjustChips` hardening:** now rejects `body.Delta < 0` with `400` before touching the
DB (`"...use POST api/internal/chips/{userId}/debit"`); the `Math.Max(0m, ...)` clamp is gone —
positive-delta (credit) behaviour is unchanged (plain `profile.Chips += body.Delta`).

**Step 3 — DB defense in depth:** `ApplicationDbContext.cs` now declares `CK_UserProfiles_Chips_NonNegative`
(`"Chips" >= 0`) on `UserProfiles` via `ToTable(t => t.HasCheckConstraint(...))`; migration
`20260923085354_AddChipsNonNegativeCheckConstraint` generated and reviewed (`AddCheckConstraint`/
`DropCheckConstraint`, clean up/down). **Not yet applied to any running database** — needs a normal
migration deploy.

**Step 4 — Tests** (`tests/Identity.Tests/InternalControllerChipsTests.cs`, 10 new tests, all
passing; full Identity suite 53/53 passing):
- `DebitChips_SufficientBalance_Returns200_AndDecreasesBalanceExactly` ✅
- `DebitChips_InsufficientBalance_Returns409_AndLeavesBalanceUnchanged` ✅
- `DebitChips_UnknownUser_Returns409` ✅
- `DebitChips_AmountNotPositive_Returns400` (amount = 0 and −1) ✅
- `DebitChips_ConcurrentDebitsExceedingBalance_ExactlyOneSucceeds` ✅ — two debits of 70 against a
  balance of 100, issued from genuinely independent DB connections via `Task.WhenAll` (see note
  below), resolve to exactly one `200` + one `409`, final balance `30`, never negative.
- `DebitChips_MissingApiKey_Returns401` / `DebitChips_WrongApiKey_Returns401` ✅
- `AdjustChips_NegativeDelta_Returns400_AndLeavesBalanceUnchanged` ✅
- `AdjustChips_PositiveDelta_StillIncreasesBalance` ✅ (regression guard — credit path unchanged)

Test-infra note: the existing Identity test convention uses EF Core's **InMemory** provider, which
does **not** implement `ExecuteUpdateAsync`/`ExecuteDeleteAsync` (confirmed by first running these
tests against it — `InvalidOperationException: ... not supported by the current database
provider`). Added `Microsoft.EntityFrameworkCore.Sqlite` to `Identity.Tests.csproj` and switched
this one test file to a shared-cache Sqlite in-memory database (`Data Source=file:{guid}?mode=
memory&cache=shared`), which is a real relational provider and does support it — matching
production's Npgsql/Postgres closely enough to exercise the actual translated `UPDATE ... WHERE`
statement. The concurrency test opens two independent `SqliteConnection`s against the same shared
in-memory DB (a single `DbContext`/connection cannot safely serve two overlapping async calls) so
the two debits race for real at the SQLite engine level rather than being serialized through one
context.

### ⚠ Rollout-ordering caveat — read before deploying this alone

`AdjustChips` now **unconditionally rejects every negative delta**, and — per this task's explicit
instruction — **the three Game-side buy-in call sites (`GameHub.cs:201,1103,1150`) were not
updated to call the new `/debit` endpoint.** If this Identity change is deployed to production by
itself, every buy-in's chip deduction will start failing with `400` instead of the old
clamp-to-zero behaviour. Because `IdentityChipsClient.AddChipsAsync` swallows non-success
responses as a log line only (`IdentityChipsClient.cs:27-30`, `BUG-7`), `GameHub` will not notice
— seats will keep being created with the claimed buy-in amount exactly as before, but **the
Identity-side balance will now never be debited at all** for any buy-in, positive or negative
balance alike. That is strictly worse than the vulnerability this fix targets (previously at least
players with a real, sufficient balance were debited correctly). **This Identity-only change and a
follow-up Game-side change (switching those three call sites to `POST /internal/chips/{userId}/debit`
and rolling back the seat on a non-2xx/409 response) must ship together**, not as this step alone.

### Open questions (F1a)

- Should `AdminOperationsService.AdjustChipsAsync`'s independent clamp-not-reject negative-delta
  path (see "F1a callers" above) get the same atomic-debit treatment in a follow-up? It's a much
  smaller blast radius (admin-only) but the same underlying bug shape.
- The new `/debit` endpoint returns `409` for both "insufficient balance" and "unknown user"
  indistinguishably, per the task's spec (`WHERE UserId == userId AND Chips >= amount`, either
  condition failing yields the same `0`-rows result). If Game ever needs to tell these apart
  (e.g. to decide whether to retry vs. abort), that would need a follow-up two-query design —
  intentionally not done here to keep the debit a single atomic statement.
