# Todoly Sync Protocol v1 & Self-Hosted Backend Architecture

This document is the public contract for syncing **Todoly** with any server. It is written for
users and developers who want to run or build their own compatible backend (any language, any
database, hosted or self-hosted). The official backend brief lives in
`docs/BACKEND_SYNC_INSTRUCTIONS.md`; this document is the vendor-neutral protocol and reference
architecture. Where the two disagree, this document defines the wire contract.

Normative keywords **MUST**, **SHOULD**, and **MAY** are used as in RFC 2119.

---

## 1. What a Todoly backend is (and is not)

Todoly is an **offline-first** cross-platform to-do client (Avalonia/.NET: desktop, Android, iOS,
browser WASM, TUI/CLI, plus an MCP server). Every client owns a complete local SQLite database
(`Todoly.Data/Services/SqliteStateRepository.cs`, schema v4) and is fully usable with no server.
The backend is an optional **sync relay + durable per-user store** that lets a user's devices
converge.

A Todoly backend:

- Stores each user's todo data (list groups, lists, tasks with nested steps/attachments metadata)
  as opaque versioned entity payloads.
- Accepts idempotent batches of changes from clients (`push`) and serves incremental changes since
  a cursor (`pull`).
- Resolves conflicts deterministically so all devices converge regardless of push order.
- Authenticates users with a username/password pair and issues short-lived JWTs.
- Keeps users isolated from one another.

It does **not** need to:

- Render HTML, host a web UI, send email/reminders, run task logic, or know what a "My Day" is.
- Push realtime updates (no WebSockets/SSE). Clients poll when launched, focused, on network
  regain, or when the user presses "Sync now".
- Store files/binaries (background images, attachment contents) in v1.
- Manage registration/signup flows, sharing, teams, or organizations.
- Be the source of truth for the UI. It can be offline for days; clients keep working locally.

### Minimal compatible backend

A single small HTTP service plus one durable database is enough for personal use (a Raspberry Pi
with SQLite is plenty). No queue, cache, object store, or additional service is required.

---

## 2. Reference architecture

```
 +--------------------------------------------------------------------------+
 |  Todoly client (Desktop / Android / iOS / Browser / TUI / CLI)          |
 |                                                                          |
 |  UI & app logic                                                          |
 |      | read/write                                                        |
 |      v                                                                   |
 |  Local SQLite  <--- SyncOutbox (changeId, entityType, entityId,          |
 |    (source of truth)      operation, changedAtUtc, payload, syncedAt)    |
 |      |                            |                                      |
 |      |                            v                                      |
 |  Sync worker (background)  --- pull changes ---> apply to local DB       |
 |      |  settings: server URL, username, password (only these three)      |
 +------|-------------------------------------------------------------------+
        | HTTPS, ONE URL, JSON body
        | HTTP methods: POST (login, push), QUERY (status, pull), [DELETE]
        v
 +--------------------------------------------------------------------------+
 |  Sync backend (stateless app + database)                                 |
 |                                                                          |
 |  +----------------+   +----------------------------------------------+   |
 |  | Auth endpoint  |   | Protocol handler (single URL, dispatch by     |   |
 |  | POST op=login  |   | HTTP method + body.op + apiVersion)           |   |
 |  +-------+--------+   +-------+----------------------+---------------+   |
 |          |                    |                      |                   |
 |          v                    v                      v                   |
 |  Password hashing     Sync engine                 Validation            |
 |  JWT issue/verify     - idempotency (changeId)    - envelope/size       |
 |  token_version        - conflict resolution       - entity types        |
 |                       - parent/cascade rules                            |
 |                       - per-user sequence/cursor                        |
 |                              |                                           |
 |                              v                                           |
 |  +--------------------------------------------------------------------+  |
 |  | Durable DB: users, entities (live + tombstones, latest state),     |  |
 |  | processed_changes, user_seq, optional change_log                   |  |
 |  +--------------------------------------------------------------------+  |
 |                                                                          |
 |  Operator tooling: create user, reset password, disable/delete, backup   |
 +--------------------------------------------------------------------------+
```

### Components

1. **Auth service** — validates credentials, hashes/verifies passwords, mints and verifies JWTs,
   tracks `token_version`.
2. **Protocol handler** — one endpoint. Reads the HTTP method and the JSON `op` field, enforces
   content-type, body limits, `apiVersion`, method restrictions, and returns errors in a uniform
   shape.
3. **Sync engine** — applies a push batch in a single per-user-serialized transaction: validates
   each change, checks `processed_changes` for retries, runs the deterministic version comparison,
   applies parent/cascade rules, allocates per-user `seq` values, and records results. Pull reads
   latest entities by `server_seq`.
4. **Storage** — any ACID database. Suggested schema in §9.
5. **Operator tooling** — provisioning users, password reset (bumps `token_version`), disable or
   delete accounts, DB backup. Not part of the protocol.

### Request lifecycle (push / pull sync loop)

```
client wakes (launch / focus / online / manual)
  -> if no valid JWT: POST {op:"login"} -> store JWT in memory
  -> read pending SyncOutbox rows (in order)
  -> POST  {op:"push", deviceId, changes:[...]}      (retry-safe, idempotent)
       <- results[] (applied / ignored + authoritative / rejected)
       -> mark outbox rows synced only for applied/ignored/rejected-as-final
  -> QUERY {op:"pull", since: cursor, limit: 500}    (repeat while hasMore)
       <- changes[] with latest state, cursor, hasMore
       -> apply entities to local DB, save cursor after each page is applied
  -> done (UI updates reactively; failures leave local data untouched)
```

`QUERY` is safe/idempotent: it MUST NOT modify user data. Retrying a `push` with the same
`changeId`s MUST NOT duplicate or re-apply changes.

---

## 3. Transport and protocol basics

| Property | Requirement |
|---|---|
| Scheme | HTTPS in production. Plain HTTP only for `localhost` development. |
| Endpoint | **Exactly one URL** (the server URL configured in the client). No other paths. |
| Methods | **Only** `POST`, `QUERY`, `DELETE`. Never `GET`, `HEAD`, `PUT`, `PATCH`. |
| Dispatch | HTTP method + JSON body `op` field. No path/query routing. |
| Request format | `Content-Type: application/json`, UTF-8, JSON object body |
| Response format | `application/json; charset=utf-8` |
| Caching | Every response `Cache-Control: no-store` |
| Size limits | Request body max 5 MB; push batch max 500 changes; pull `limit` max 1000 |

### 3.1 The `QUERY` method

`QUERY` is the IETF HTTP QUERY method (safe + idempotent read with a request body). Todoly uses it
instead of `GET` so that reads can carry structured JSON (cursors, filters) and never put user
data in URLs or query strings. Clients send it with a custom method token (for example .NET
`HttpRequestMessage(new HttpMethod("QUERY"), url)` or `curl -X QUERY`).

Backend developers MUST verify `QUERY` passes their hosting path: application server router,
reverse proxy, load balancer, CDN/WAF, and TLS terminator. Common pitfalls:

- Web frameworks that only expose `GET/POST/PUT/PATCH/DELETE` route builders (register a single
  catch-all handler or raw request handler and dispatch on the method token).
- Proxies/WAFs configured to allow-list methods. Add `QUERY` to the allow-list and ensure request
  bodies are forwarded for it.
- Do not strip/ignore the body on `QUERY` requests.

If the runtime truly cannot accept `QUERY`, that deployment is not v1-compatible; do not
silently turn reads into `POST`.

### 3.2 Envelope rules

Every request body is a JSON object containing `"op"` and optionally `"apiVersion"`:

- `apiVersion` missing => treat as `1`. Servers MUST accept `1`. Unknown/unsupported values =>
  `400` with `error.code = "unsupported_api_version"`.
- Servers MUST ignore unknown fields in request envelopes and MUST NOT require new client fields
  to be added in lockstep. Clients MUST ignore unknown fields in responses.
- JSON field names are camelCase. Unknown `op` or a method/`op` mismatch => `400 invalid_request`.
- A non-allowed HTTP method => `405` with `Allow: QUERY, POST, DELETE`. If a server framework
  auto-answers `HEAD` or `OPTIONS`, make sure it never returns user data. (`OPTIONS` may be
  answered only as browser CORS preflight, see §12.)

### 3.3 Error shape and status codes

```json
{ "error": { "code": "invalid_request", "message": "Human-readable message." } }
```

| HTTP | `error.code` | Meaning |
|---|---|---|
| 400 | `invalid_request`, `unsupported_api_version` | Malformed envelope/op/method mismatch/bad payload |
| 401 | `invalid_credentials` | Login failed (generic; never reveal whether user exists) |
| 401 | `token_missing`, `invalid_token`, `token_expired` | Bearer token problem; client re-logs in once and retries |
| 403 | `forbidden` | Authenticated but not permitted (rare; optional) |
| 404 | `not_found` | Only if you also serve a separate non-protocol path; the protocol itself has one URL |
| 405 | `method_not_allowed` | HTTP method not in `POST`/`QUERY`/`DELETE` |
| 413 | `payload_too_large` | Body > 5 MB or > 500 changes |
| 429 | `rate_limited` | Include `Retry-After` header |
| 500 | `server_error` | Generic message; no stack traces or SQL details |

Per-change failures inside `push` do **not** use HTTP error statuses; they are reported in
`results[]` (see §6.4).

---

## 4. Authentication & account model

### 4.1 Identity and settings

The client is configured with exactly three values: **server URL**, **username**, **password**.
All identity derives from the credential pair; there are no tokens/keys/tenant IDs for the user to
configure. Provisioning of accounts is done by the server operator (CLI/admin endpoint), not via
the sync protocol.

- Username: normalize to lowercase; 1–64 chars, `[a-z0-9._-]`.
- Password: 8–256 chars; stored only as a strong salted hash (Argon2id preferred; bcrypt/scrypt
  acceptable); constant-time verification; dummy hash check for unknown users.
- Never log passwords, Authorization headers, JWTs, or request bodies (task titles/notes are
  private). Never put tokens in URLs.
- Failed logins are rate-limited per IP + username. Generic `invalid_credentials` response.

### 4.2 Login exchange

`POST` to the URL, no Authorization header:

```json
{ "op": "login", "username": "alice", "password": "correct horse battery staple" }
```

Success `200`:

```json
{ "token": "<jwt>", "tokenType": "Bearer", "expiresAtUtc": "2026-12-31T14:22:05Z" }
```

No refresh token is issued. The client keeps username/password in its local config and can
transparently call `login` again whenever the JWT expires or a request returns `401`. Recommended
token lifetime: configurable, 1–24 hours.

### 4.3 JWT requirements

- Signed JWT; HS256 with a strong random secret (>= 256 bits) from environment/config is fine for
  a single service; RS256/EdDSA is preferred for multi-service deployments. Never hardcode or
  commit secrets. Verify with an explicit algorithm allow-list (reject `alg: none` and
  unexpected algorithms).
- Claims: `sub` = stable internal user ID (string), `username`, `iat`, `exp`, and `tv` (token
  version matching `users.token_version`). Verify signature, `exp`, user existence, and `tv` on
  every authenticated request. Bumping `token_version` (on password reset/change or disable)
  immediately invalidates all previously issued tokens.
- Transport: `Authorization: Bearer <jwt>`. No cookies, no Basic auth, no sessions.
- The verified `sub` is the **only** source of user identity. Any `userId`/`username` in
  `pull`/`push` bodies MUST be ignored or rejected. A user can never access another user's data.

### 4.4 Account lifecycle (operator side)

| Action | Effect |
|---|---|
| Create user | Insert `users` row with password hash, `token_version = 1` |
| Reset/change password | New hash, `token_version += 1` (old JWTs stop working) |
| Disable/delete user | Mark disabled or delete rows; bump `token_version` |
| Provisioning | CLI/admin command documented in your README |

Deleted account cleanup may be immediate or eventually; no protocol operation is required.

---

## 5. Data model

### 5.1 Entity types (v1)

`entityType` values are case-sensitive:

| `entityType` | Purpose | Payload schema |
|---|---|---|
| `ListGroup` | Group heading in the sidebar | `{ "id": string, "name": string, "sortOrder": int, "isCollapsed": bool, "createdAt": string, "updatedAtUtc": string }` |
| `List` | Todo list | `{ "id": string, "name": string, "groupId": string, "sortOrder": int, "colorKey": string, "iconKey": string, "backgroundImagePath": string, "createdAt": string, "updatedAtUtc": string }` |
| `Task` | Task with nested children | `{ "id": string, "listId": string, "groupName": string, "priority": int 0..3, "title": string, "notes": string, "isCompleted": bool, "isImportant": bool, "isMyDay": bool, "dueDate": string|null, "reminder": string|null, "completedAt": string|null, "createdAt": string, "updatedAtUtc": string, "repeatKey": string, "steps": Step[], "attachments": Attachment[] }` |

`Step` = `{ "id": string, "title": string, "isCompleted": bool }` (array order is significant).
`Attachment` = `{ "id": string, "fileName": string, "sizeText": string }` (metadata only; array
order is significant).

Field notes:

- IDs are client-generated lowercase 32-char hex GUIDs (`Guid.NewGuid().ToString("N")`). Servers
  MUST accept client IDs and MUST NOT reassign them. Uniqueness is per user.
- `priority`: 0=No priority, 1=Low, 2=Medium, 3=High.
- `repeatKey`: `"none"`, `"daily"`, `"weekdays"`, `"weekly"`, `"monthly"`, `"yearly"`.
- `steps` and `attachments` belong to the `Task` aggregate. There are no separate step/attachment
  entities. A Task upsert replaces both arrays wholesale; deleting the Task deletes them.
- `backgroundImagePath` is device-local (local file path). Ignore/blank it on sync; v1 does not
  transfer images or attachment bytes.
- `List.groupId` is a soft reference; empty or dangling group IDs are valid.
- Tasks reference lists via `listId`; see the relationship rules in §7.

### 5.2 Timestamps

- `updatedAtUtc` (in payloads) and `changedAtUtc` (in change envelopes) are **UTC instants**:
  ISO-8601 / RFC 3339 with `Z` and up to 7 fractional digits, e.g.
  `2026-12-30T14:22:05.1234567Z`. Servers MUST parse them as UTC, compare them as instants (do not
  lose precision), and when emitting produce RFC 3339 UTC. For deterministic ordering, normalize
  to a fixed canonical representation internally (e.g. 100 ns ticks as 64-bit int, or fixed-width
  UTC text such as `YYYY-MM-DDTHH:MM:SS.fffffffZ`) so tuple comparisons are exact.
- Every other date inside `payload` (`createdAt`, `dueDate`, `reminder`, `completedAt`) is an
  **opaque local wall-clock string** produced by the client. Servers MUST store and return those
  values byte-for-byte and MUST NOT parse, timezone-convert, or reformat them.
- Server-received timestamps (`receivedAt`) MAY be stored for audit; they MUST NOT affect conflict
  resolution.

### 5.3 Payload opacity and forward compatibility

Once validated as a JSON object (type, size, required envelope fields), `payload` is an **opaque
JSON object**: servers MUST store it without transformation and return it identically on pull,
preserving unknown extra fields, key order irrelevant, numeric values unchanged. This lets future
clients add fields without server migrations.

Validation limits: envelope `entityType` must be one of the three types (otherwise per-change
`rejected: unsupported_entity_type`); `entityId` must be 32 lowercase hex chars; payloads must be
JSON objects of bounded size (e.g. <= 1 MB each); optional schema checks (required `id` matching
`entityId`) SHOULD return per-change `invalid_payload` rather than crashing.

### 5.4 Not synced in v1

`AppSettings` (theme, tray, notifications, last-opened date, profile fields),
`SmartListAppearances`, seed/sample data, background images, and attachment files are device-local.
New accounts start empty; a backend MUST NOT seed sample lists or tasks.

---

## 6. Protocol operations (all on the one URL)

### 6.1 Operation matrix

| Method | `op` | Auth | Body (besides `op`) | Response |
|---|---|---|---|---|
| `POST` | `login` | none | `username`, `password` | `token`, `tokenType`, `expiresAtUtc` |
| `QUERY` | `status` | Bearer | optional `apiVersion` | `username`, `cursor`, `serverTimeUtc` |
| `QUERY` | `pull` | Bearer | `since`, `limit?` | `cursor`, `hasMore`, `changes[]` |
| `POST` | `push` | Bearer | `deviceId`, `changes[]` | `results[]` |
| `DELETE` | (optional admin) | Bearer | implementation-defined | implementation-defined |

### 6.2 `status`

Request: `QUERY` `{ "op": "status", "apiVersion": 1 }`

Response `200`:
```json
{ "username": "alice", "cursor": 250, "serverTimeUtc": "2026-12-30T14:22:05.1234567Z" }
```
`cursor` = the user's current maximum `seq` (0 if the account has no changes). Used for connection
tests and diagnostics; MUST be read-only and MUST NOT allocate a seq.

### 6.3 `pull`

Request: `QUERY` `{ "op": "pull", "since": 0, "limit": 500 }`

- `since` (integer >= 0, exclusive): last cursor the client fully applied; `0` requests full state.
- `limit`: default 500, max 1000 (larger => clamp or `400 invalid_request`; document choice).

Response `200`:
```json
{
  "cursor": 250,
  "hasMore": false,
  "changes": [
    { "seq": 248, "entityType": "List", "entityId": "9f2c...", "operation": "upsert",
      "changedAtUtc": "2026-12-30T14:20:01.0000000Z", "payload": { "...": "..." } },
    { "seq": 249, "entityType": "Task", "entityId": "1a7b...", "operation": "delete",
      "changedAtUtc": "2026-12-30T14:21:00.0000000Z", "payload": null }
  ]
}
```

Normative rules:

1. Include every entity whose stored state changed at `seq > since`, in ascending `seq`.
2. An entity with multiple changes after `since` MAY be collapsed to one entry carrying its
   **latest** state and latest `seq`. Any collapsing MUST preserve the cursor invariant: after
   the client pages until `hasMore == false`, it has the latest state of every entity changed after
   its original `since`.
3. `cursor` = highest seq consumed on this page, or echo `since` when `changes` is empty.
   `hasMore` = true iff another page exists with entries after `cursor`.
4. `operation` is `"upsert"` with a non-null `payload`, or `"delete"` with `payload: null`.
   Deleted entities are tombstones and MUST keep appearing for clients with older cursors.
5. Pull returns the caller's own pushed changes too; clients apply them idempotently.
6. Pull MUST be read-only, repeatable, and MUST NOT allocate seqs.
7. Pages must be consistent: never return a higher `seq` while an earlier committed change is
   missing (per-user commit order must match `seq` order; see §9 for locking).

### 6.4 `push`

Request: `POST`
```json
{
  "op": "push",
  "deviceId": "6c3e...32hex...",
  "changes": [
    { "changeId": "c01d...32hex...", "entityType": "Task", "entityId": "1a7b...",
      "operation": "upsert", "changedAtUtc": "2026-12-30T14:22:05.1234567Z", "payload": { "...": "..." } },
    { "changeId": "c02e...32hex...", "entityType": "Task", "entityId": "1a7b...",
      "operation": "delete", "changedAtUtc": "2026-12-30T14:23:00.0000000Z" }
  ]
}
```

- `deviceId`: the client's stable per-install 32-hex ID (`SyncMetadata.device_id`), for audit /
  origin tracking; optional but recommended in requests.
- `changes`: 0–500 entries; body <= 5 MB. Too many/too large => `413 payload_too_large`.
  Empty `changes` is valid and returns `{ "results": [] }`.
- Each change: `changeId` (unique ID for this change, reused on every retry), `entityType`,
  `entityId`, `operation` (`"upsert"|"delete"`), `changedAtUtc` (version timestamp), `payload`
  (object for upsert; omitted/null for delete). `changedAtUtc` on the envelope is the version;
  `payload.updatedAtUtc` is informational.

Response `200`:
```json
{
  "results": [
    { "changeId": "c01d...", "status": "applied", "serverSeq": 251 },
    { "changeId": "c02e...", "status": "ignored", "serverSeq": 251,
      "authoritative": {
        "entityType": "Task", "entityId": "1a7b...", "operation": "upsert",
        "changedAtUtc": "2026-12-30T14:24:00.0000000Z", "payload": { "...": "..." }
      } },
    { "changeId": "c03f...", "status": "rejected",
      "error": { "code": "invalid_payload", "message": "payload must be a JSON object" } }
  ]
}
```

`results` are in request order, exactly one per change:

| `status` | Meaning | Extra fields |
|---|---|---|
| `applied` | Change won and was stored; new seq allocated | `serverSeq` |
| `ignored` | Lost conflict/staleness, or task under deleted/missing list; no state change | `authoritative` (current stored record, or `null` if entity never existed) |
| `rejected` | Malformed/unsupported change; no state change; batch continues | `error: { code, message }` |

Rejection codes: `invalid_change`, `unsupported_entity_type`, `invalid_payload`, `parent_missing`.

`authoritative` shape: `{ entityType, entityId, operation, changedAtUtc, payload }` where a
deleted entity has `operation: "delete"`, `payload: null`.

Batch rules:

1. **All-or-nothing envelope:** malformed request JSON, missing/invalid `changes` array, too
   many changes/too large body => `400`/`413`, nothing applied.
2. **Idempotency by `changeId`:** per user, once a `changeId` has been processed, any retry MUST
   return the stored original result and MUST NOT re-apply anything. Retain records at least 30
   days (indefinitely recommended). Duplicate `changeId` within the same batch also returns the
   first result.
3. **Transaction:** apply the batch in one DB transaction, serialized per user. Either a change
   applies and its entity/log update commits, or nothing for it does. One rejected change does
   not roll back accepted siblings.
4. **Process in request order.** For an applied change allocate `seq = ++user_seq` and update the
   entity's stored state to that seq. Ignored/rejected changes allocate no seq and change nothing.
5. **No server-generated IDs or payload mutation** (except cascade tombstones, §7.3).
6. **Version storage:** the winning change's `(changedAtUtc, operation, changeId)` tuple is stored
   as the entity's current version for future comparisons.

### 6.5 Optional `DELETE` operations

`DELETE` is not needed for sync. A backend MAY implement admin ops (e.g. `op: "purgeTombstones"`,
`op: "deleteAccount"`) delivered with HTTP method `DELETE` to the same URL, authenticated with
Bearer token, strictly scoped to the JWT user, documented in its README. Such ops MUST NOT let a
user modify another user's data and MUST NOT violate sync semantics for other clients (e.g.
tombstone enumeration via pull is not data access outside the user's own namespace).

---

## 7. Conflict resolution and merge semantics (normative)

### 7.1 Version tuple

Every change has a version tuple:

```
version = (changedAtUtc instant, operationRank, changeId)
operationRank = 1 for "delete", 0 for "upsert"
```

Compare lexicographically; **higher wins**. That means:

1. Later `changedAtUtc` wins.
2. Same instant: `delete` beats `upsert`.
3. Same instant and same operation: lexicographically greater `changeId` wins.

Per entity `(user, entityType, entityId)`, the server keeps the version tuple of the change that
currently wins. An incoming change applies iff its tuple is **strictly greater** than the stored
tuple (or no entity exists yet); otherwise it is `ignored` with `authoritative` = current stored
record (`null` if none). An ignored change never updates the stored tuple or state.

Properties this MUST guarantee:

- **Order independence:** applying the same set of changes in any arrival order yields identical
  final server state.
- **Convergence:** all clients that pull to the same cursor get identical state.
- **LWW with deletion priority:** a stale offline edit after a newer delete is ignored; an upsert
  with a strictly newer `changedAtUtc` resurrects a tombstoned entity (intended, e.g. restore).
- **Idempotent retries:** duplicate `changeId` is caught before comparison.

### 7.2 Relationship rules (`Task` -> `List`)

- A `Task` upsert requires its `listId` to refer to a live `List` at apply time, or a `List`
  created earlier in the same push batch (batch changes are processed in order). Missing list =>
  `rejected` with `parent_missing`.
- If the list is a **tombstone**, the task upsert is `ignored` with `authoritative` set to the
  task's own tombstone if one exists, otherwise `null`. Never store a live task under a deleted
  list.
- Changing `task.listId` (moving a task) is an ordinary upsert; validate the target list the same
  way.
- `List.groupId` is never required to exist; `ListGroup` deletes do not cascade to lists.
- Deleting a list does not require the client to send task deletes separately (but clients
  normally do). See cascade below.

### 7.3 Cascade on list delete

When a `List` delete wins (applies):

1. Store the list tombstone at seq `s`.
2. For every currently live `Task` whose `listId` is that list, create a tombstone at the same
   `changedAtUtc` with deterministic server-generated change IDs (e.g. hash of list
   `changeId` + task id), one new seq each, in a deterministic order (e.g. sorted task id). These
   are served through pull; do not add extra `results` entries for them in the push response.
3. Cascaded tombstones must be idempotent across retries (dedupe via the original `changeId`
   processed record and deterministic change IDs).

Because the task tombstone has the list delete's `changedAtUtc`, a later task upsert only applies
if its timestamp is strictly newer; older edits stay dead and equal-timestamp edits lose to the
delete.

### 7.4 Clock skew

Version timestamps are client-generated UTC wall-clock values. Server clocks are not used for
ordering (only for audit fields). Reject only absurd timestamps outside years 2000–2100 as
`invalid_change`. Clients SHOULD use NTP-synced UTC; this is the inherent tradeoff of offline LWW.

---

## 8. Worked examples

### 8.1 Login, push, pull (curl)

```bash
URL="https://sync.example.com/"
TOKEN=$(curl -sS -X POST "$URL" -H 'Content-Type: application/json' \
  -d '{"op":"login","username":"alice","password":"correct horse battery staple"}' \
  | jq -r .token)

curl -sS -X POST "$URL" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' -d '{
  "op":"push","apiVersion":1,"deviceId":"0123456789abcdef0123456789abcdef",
  "changes":[
    {"changeId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","entityType":"List","entityId":"11111111111111111111111111111111",
     "operation":"upsert","changedAtUtc":"2026-12-30T10:00:00.0000000Z",
     "payload":{"id":"11111111111111111111111111111111","name":"Work","groupId":"","sortOrder":0,"colorKey":"blue","iconKey":"work","backgroundImagePath":"","createdAt":"2026-12-30T10:00:00","updatedAtUtc":"2026-12-30T10:00:00.0000000Z"}},
    {"changeId":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","entityType":"Task","entityId":"22222222222222222222222222222222",
     "operation":"upsert","changedAtUtc":"2026-12-30T10:00:01.0000000Z",
     "payload":{"id":"22222222222222222222222222222222","listId":"11111111111111111111111111111111","groupName":"","priority":1,"title":"Write spec","notes":"","isCompleted":false,"isImportant":false,"isMyDay":false,"dueDate":null,"reminder":null,"completedAt":null,"createdAt":"2026-12-30T10:00:01","updatedAtUtc":"2026-12-30T10:00:01.0000000Z","repeatKey":"none","steps":[],"attachments":[]}}
  ]}' | jq .

curl -sS -X QUERY "$URL" -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"op":"pull","apiVersion":1,"since":0,"limit":500}' | jq .
```

### 8.2 Conflict walkthrough

| Step | Event | Stored result |
|---|---|---|
| 1 | Device A edits Task T at `10:00:00.000` | live, version `(10:00:00.000, upsert, aA)` |
| 2 | Device B edits T offline at `09:55:00.000` | B pushes later -> `ignored`; `authoritative` = A's record |
| 3 | Device B deletes T offline at `10:05:00.000` | delete wins (newer) -> tombstone `(10:05:00, delete, bD)` |
| 4 | Device A pushes stale upsert at `10:01:00.000` | `ignored`; authoritative = B's tombstone |
| 5 | Device A (user restored) upserts at `10:06:00.000` | strictly newer -> applied; entity revived |

### 8.3 Exact timestamp tie

Both at `12:00:00.0000000Z`: delete beats upsert. Two upserts: larger `changeId` string wins.
Reordering steps 2 and 4 above yields the same end state.

---

## 9. Reference persistence design

Any ACID store works. The contract can be implemented with these tables (names illustrative):

```
users(
  id              TEXT PRIMARY KEY,
  username        TEXT NOT NULL UNIQUE,
  password_hash   TEXT NOT NULL,
  token_version   INTEGER NOT NULL DEFAULT 1,
  disabled        INTEGER NOT NULL DEFAULT 0,
  created_at      TIMESTAMPTZ NOT NULL
)

entities(                                  -- latest state per entity, including tombstones
  user_id         TEXT NOT NULL REFERENCES users(id),
  entity_type     TEXT NOT NULL,           -- ListGroup | List | Task
  entity_id       TEXT NOT NULL,
  deleted         INTEGER NOT NULL,        -- 0 live, 1 tombstone
  payload_json    TEXT NULL,               -- NULL when deleted
  version_at      BIGINT NOT NULL,         -- canonical 100ns UTC ticks (or fixed-width text)
  version_change  TEXT NOT NULL,           -- winning changeId
  version_op      TEXT NOT NULL,           -- upsert | delete
  server_seq      BIGINT NOT NULL,         -- seq of the winning applied change
  received_at     TIMESTAMPTZ NOT NULL,
  PRIMARY KEY (user_id, entity_type, entity_id)
)
CREATE INDEX ix_entities_pull ON entities(user_id, server_seq);

processed_changes(                         -- idempotency + stored push results
  user_id         TEXT NOT NULL,
  change_id       TEXT NOT NULL,
  status          TEXT NOT NULL,           -- applied | ignored | rejected
  result_json     TEXT NOT NULL,
  processed_at    TIMESTAMPTZ NOT NULL,
  PRIMARY KEY (user_id, change_id)
)

user_seq(                                  -- per-user monotonic sequence, serialization point
  user_id         TEXT PRIMARY KEY,
  next_seq        BIGINT NOT NULL DEFAULT 0
)
```

Optional `change_log(user_id, seq, entity_type, entity_id, change_id, operation, changed_at,
origin_device_id)` for audit/history. It is not required for pull if `entities` stores latest
state and `server_seq`; if kept, append one row per applied change (including cascades) and never
use it as the source of truth for current payloads.

### 9.1 Push algorithm

```
handlePush(userId, deviceId, changes):
  BEGIN TRANSACTION (serialize per user, e.g. UPDATE user_seq ... row lock / SQLite IMMEDIATE)
  results = []
  for c in changes (request order):
    if processed_changes has (userId, c.changeId):
        results.add(stored result); continue
    validate envelope -> if invalid: result = rejected; store; continue
    incoming = (ticks(c.changedAtUtc), rank(c.operation), c.changeId)
    if c.entityType == Task:
        list = entities.get(userId, List, c.payload.listId)
        if list is None:
            result = rejected(parent_missing); store; continue
        if list.deleted:
            authoritative = entities.get(userId, Task, c.entityId)  # may be null
            result = ignored(authoritative); store; continue
    stored = entities.get(userId, c.entityType, c.entityId)
    if stored exists and incoming <= stored.version:
        result = ignored(authoritative = publicRecord(stored)); store; continue
    seq = ++user_seq[userId]
    upsert entities row with latest state + incoming version + seq
    if c is List delete:
        for each live Task with listId == c.entityId (sorted by entity_id):
            seq2 = ++user_seq[userId]
            tombstone task with version (c.changedAtUtc, delete, deterministicChangeId)
            # deterministicChangeId e.g. sha256(c.changeId + ":" + task.id) hex prefix
    result = applied(seq)
    store processed_changes(result)
  COMMIT
  return results
```

Important transaction detail: hold the per-user lock until commit so `seq` commit order matches
`seq` order. Then a concurrent pull can never observe seq N+1 committed while seq N is still
uncommitted (which would advance a cursor past N and lose that change forever). Pulls do not need
to take the write lock. Multiple app instances can serve the same DB if the DB provides row
locking/serializable transactions per user row (e.g. `SELECT ... FOR UPDATE` on `user_seq`, or
`BEGIN IMMEDIATE` with SQLite).

### 9.2 Pull algorithm (collapsed latest-state form)

```
handlePull(userId, since, limit):
  rows = SELECT * FROM entities
         WHERE user_id = ? AND server_seq > ?
         ORDER BY server_seq ASC
         LIMIT ?                          -- clamp limit 1..1000
  cursor = rows.empty ? since : rows.last.server_seq
  hasMore = EXISTS(SELECT 1 FROM entities WHERE user_id=? AND server_seq > cursor)
  return { cursor, hasMore, changes: rows.map(publicRecord) }
```

This naturally collapses repeated changes to one row per entity (latest state + latest seq), and
the cursor advances past all consumed changes because `server_seq` is the entity's latest applied
seq. For `publicRecord`: live => `operation: "upsert"`, `payload: parsed payload_json`; deleted =>
`operation: "delete"`, `payload: null`; `changedAtUtc` from `version_at` formatted with 7
fractional digits; `seq` = `server_seq`.

### 9.3 Tombstone retention

v1 implementations MUST retain tombstones and change history needed to serve any client whose
cursor predates them — in practice, keep tombstones indefinitely. Do not prune tombstones without
adding an epoch/generation mechanism to `status`/`pull` (clients whose stored epoch mismatches
must clear sync state and re-pull from `since = 0`); pruning silently can let old offline devices
miss deletions or resurrect dead entities. Tombstone rows are small (one row per deleted entity).

### 9.4 Capabilities, extensibility, and versioning

- `status`/`pull`/`push` responses MAY include extra fields; clients ignore unknown fields.
- New entity types or operations require an `apiVersion` bump or a capability list advertised by
  the server; do not repurpose existing `entityType` strings.
- Keep the protocol's hard parts stable: single URL, `POST`/`QUERY`/`DELETE`, JWT Bearer,
  envelope shapes, deterministic version tuple, idempotency by `changeId`, per-user seq cursor.

---

## 10. Client integration expectations (for backend authors testing with Todoly)

Clients (the official apps) are expected to:

1. Store server URL, username, password locally (password in OS credential storage or app config
   where no keychain exists). The JWT lives in memory; on `token_expired`/`invalid_token`/
   `token_missing` (401) or no token, call `login` with stored credentials once and retry.
2. Queue local writes in SQLite and record outbox rows with unique `changeId`s and envelope
   fields; timestamps are UTC (`DateTime.UtcNow` on the client). Delete changes carry no payload.
3. Sync loop: push pending outbox (chunk <= 500 changes / <= 5 MB), process results (mark
   applied/ignored/rejected rows done; on `ignored` adopt or pull authoritative later; on
   validation rejections quarantine/retry only if app bug fixed), then pull from stored cursor
   until `hasMore == false`, applying pages and persisting each page's cursor only after the page
   is committed locally. Retry network errors with backoff; never lose outbox rows before a
   result.
4. Never send basic auth, cookies, GET requests, or path-suffixed URLs.
5. First sync with pre-existing local data (offline profile): enqueue existing local entities as
   upserts (one change per entity) and push before/along with pulling `since = 0`; merge per
   server authoritative results and pull. New empty device: pull `since = 0` directly.
6. Ignore server `authoritative` for entities currently pending in the outbox until that pending
   change has been pushed; then pull resolves state.

Backend authors can test with the official client or any HTTP client; a compatible backend must
pass §11 regardless of client.

---

## 11. Conformance checklist

A v1-compatible backend must pass these black-box tests. Automated tests are strongly recommended
in contributed backends.

**Transport & protocol**

1. All operations work on exactly one configured URL; no other paths are needed or documented;
   no route serves data for `GET`/`HEAD`/`PUT`/`PATCH`; method not allowed yields `405` with
   `Allow: QUERY, POST, DELETE`. `QUERY` with JSON body works through the real proxy/LB/CDN path
   and responses are `Cache-Control: no-store`.
2. Unknown `op` or method/`op` mismatch => `400 invalid_request`; unsupported `apiVersion` =>
   `400 unsupported_api_version`; malformed JSON => `400`.
3. Body > 5 MB or > 500 changes => `413 payload_too_large`; invalid envelope => `400` and
   nothing applied.

**Auth**

4. Valid `login` => JWT + `expiresAtUtc`; wrong password or unknown user => identical
   `401 invalid_credentials`; repeated failures rate-limited (`429`, `Retry-After`).
5. Missing token => `401 token_missing`; garbage/tampered/`alg: none` => `401 invalid_token`;
   expired => `401 token_expired`; those requests apply/read nothing.
6. Password reset bumps `token_version` and invalidates old tokens immediately. Disabled users
   cannot authenticate or use tokens.
7. Two users: identical entity IDs are independent; every op is scoped to JWT `sub`; any
   `userId`/`username` inside pull/push bodies is ignored/rejected.

**Sync semantics**

8. Fresh account `pull since=0` => empty changes, cursor 0, `hasMore` false. `status` returns
   username/cursor/time; `QUERY` ops never allocate a seq or mutate data.
9. Push ListGroup + List + Task (with steps/attachments), pull returns all three with byte-exact
   payload preservation, unknown extra payload fields preserved, opaque date strings unmodified.
10. Retrying the same push (same `changeId`s): identical `results`, no duplicate rows, no new
    seqs; duplicate `changeId` in one batch behaves the same.
11. Conflicts: two edits with different `changedAtUtc` converge to the newer one in either push
    order (test both orders on fresh accounts); loser gets `ignored` + `authoritative`.
    Same-timestamp delete beats upsert; same-timestamp upserts tie-break by larger `changeId`.
12. Delete propagates as `operation: "delete"` tombstone on pull; stale older upsert is ignored;
    strictly newer upsert revives the entity.
13. Task upsert with missing list => `rejected parent_missing`; task upsert on a tombstoned list
    => `ignored` (authoritative task tombstone or null); list delete cascades tombstones to all
    its live tasks (visible via pull), including deterministic idempotent behavior on retry.
14. Pagination: with `limit=1` over many changes, loop cursor until `hasMore=false` yields latest
    state of all changed entities, no gaps/dupes; cursor never skips uncommitted/earlier dirty
    rows. Empty page echoes `since` with `hasMore=false`.
15. Concurrent pushes for one user (same and different entities) produce contiguous unique seqs
    with no lost updates and no ordering anomalies; concurrent pulls stay consistent.

**Security & ops**

16. TLS enforced in production; secrets from env; no sensitive data in logs; parameterized SQL;
    startup fails clearly on missing config/DB; README documents provisioning, password reset,
    backup/restore, and how to point the Todoly client at it (URL, username, password only).
17. No sample data is seeded; new accounts are empty; device-local settings never appear in sync.

---

## 12. Deployment notes for common stacks

| Stack | Single-URL dispatch | Persistence |
|---|---|---|
| Cloudflare Workers + D1 | `fetch` handler: read `request.method` + `await request.json()`; D1 supports transactions via `batch`; use per-user lock pattern / Durable Object if you need strict serialization | D1/SQLite; verify `QUERY` passes Workers (custom method tokens are supported) and route all paths to the Worker |
| ASP.NET Core | Terminal middleware (`app.Run`) or `MapMethods("/", new[]{"QUERY","POST","DELETE"}, ...)`; do not add `MapGet`; `new HttpMethod("QUERY")` on clients | SQLite/Postgres; use `Npgsql` transactions with `SELECT ... FOR UPDATE` on `user_seq` |
| Node (Fastify/Express/raw http) | Raw `http.createServer` or middleware (`app.use`) sees `req.method === "QUERY"`; framework routers may reject unknown methods, so implement a single catch-all | SQLite (`better-sqlite3` `BEGIN IMMEDIATE`) or Postgres |
| Go `net/http` | `http.HandlerFunc` receives any method incl. `QUERY`; dispatch on `r.Method` + JSON body | SQLite/Postgres with transaction + row lock |
| Python (ASGI/FastAPI/Starlette) | ASGI `scope["method"] == "QUERY"`; a single catch-all ASGI app or route without method filtering | SQLite/Postgres; transaction + `FOR UPDATE` |

Reverse proxies: ensure the method allow-list includes `QUERY`, bodies are forwarded for
`QUERY`, `POST`, and `DELETE`, timeouts accommodate 5 MB push batches, and no buffering strips
`Authorization`. Enable CORS only if you support the WASM browser client: answer preflight
`OPTIONS` on the same URL with `Access-Control-Allow-Origin` (specific origin), `Access-Control-
Allow-Headers: Authorization, Content-Type`, `Access-Control-Allow-Methods: QUERY, POST, DELETE`.
`OPTIONS` is browser-generated, not an app operation.

---

## 13. Out of scope for v1 / future extensions

- Attachment binary up/download and list background image storage (requires an object store and a
  new authenticated blob op; must not add new URL paths unless `apiVersion` changes the contract).
- Realtime push (WebSockets/SSE), server-side reminders/notifications, email.
- Sharing/collaboration, organizations, roles, invitations, public links.
- Registration/self-service signup UI, OAuth/OIDC/social login, refresh-token flows, cookies.
- Syncing device-local preferences (`AppSettings`, `SmartListAppearances`).
- Server-side task logic, recurring-task generation, search, or validation of business fields
  beyond the envelope and parent rules.

Future additions should bump `apiVersion` (or advertise capabilities in `status`) and preserve
the v1 semantics for existing clients: offline-first, single URL, `POST`/`QUERY`/`DELETE`, JWT
Bearer, deterministic order-independent merge, idempotent push, stable cursors, retained
tombstones.

---

## Appendix A — Glossary

- **Change / outbox row:** one local mutation (upsert or delete) with a unique `changeId`.
- **Entity:** one `ListGroup`, `List`, or `Task` identified by `(user, entityType, entityId)`.
- **Version tuple:** `(changedAtUtc, operationRank, changeId)` used for conflict resolution.
- **`seq`:** per-user monotonically increasing integer assigned to each applied change; drives
  pull ordering/cursors.
- **Cursor:** last `seq` a client has fully applied locally.
- **Tombstone:** stored deleted entity (`operation: "delete"`, `payload: null`) retained so other
  devices learn of deletions.
- **Authoritative record:** the server's current winning record returned when a push change is
  ignored.

## Appendix B — Minimal protocol summary (quick reference)

```
POST  URL {op:"login", username, password}
   -> 200 {token, tokenType:"Bearer", expiresAtUtc} | 401 invalid_credentials
QUERY URL {op:"status", apiVersion:1}                [Authorization: Bearer]
   -> 200 {username, cursor, serverTimeUtc}
QUERY URL {op:"pull", apiVersion:1, since, limit}    [Authorization: Bearer]
   -> 200 {cursor, hasMore, changes:[{seq,entityType,entityId,operation,changedAtUtc,payload}]}
POST  URL {op:"push", apiVersion:1, deviceId, changes:[...]}  [Authorization: Bearer]
   -> 200 {results:[{changeId,status:"applied",serverSeq}
                   |{changeId,status:"ignored",authoritative}
                   |{changeId,status:"rejected",error}]}
Conflict winner: max (changedAtUtc, delete>upsert, changeId).
Errors: {error:{code,message}}; all responses Cache-Control: no-store.
```