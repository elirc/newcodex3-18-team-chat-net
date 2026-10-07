# Real-Time Team Chat .NET Upskill Notes

This is the ASP.NET Core + React twin of [elirc/newcodex3-18-team-chat](https://github.com/elirc/newcodex3-18-team-chat). Despite the name, this version has **no real-time transport**: there is no SignalR hub or WebSocket. Everything is plain HTTP over in-memory collections in one file, [Program.cs](../server/Program.cs) (128 lines). It is still a good place to practise cursor pagination, idempotent sends, and read cursors in C#, and to see what a real-time design would have to add.

## Before You Start

- [TeamChat.Api.csproj](../server/TeamChat.Api.csproj) targets `net8.0` with no package references, so `dotnet run --project server/TeamChat.Api.csproj` should work with the .NET 8 SDK. Not verified here.
- State lives in local collections created at startup ([Program.cs](../server/Program.cs#L8-L31)) and resets on restart. CORS allows any origin.
- There is no authentication. Callers name themselves with `AuthorId` or `UserId` in the request body or route.
- The client's [tsconfig.json](../client/tsconfig.json) extends `../../../tsconfig.base.json` from the parent monorepo [elirc/newcodex3](https://github.com/elirc/newcodex3). The client is a local mock and never calls the API.
- No tests. Every exercise below is checkable by reading, `grep`, or `node -e`.

## Endpoint Map

| Route | Lines | What it does |
| --- | --- | --- |
| `GET /api/bootstrap` | [33-38](../server/Program.cs#L33-L38) | Users, conversations, and presence (creates `Offline` entries on first read) |
| `GET /api/conversations/{id}/messages?before=&take=` | [40-52](../server/Program.cs#L40-L52) | Cursor page, newest `take` rows older than `before`, returned oldest-first |
| `POST /api/messages` | [54-71](../server/Program.cs#L54-L71) | Membership check on the claimed author, nonce dedupe, append with next sequence |
| `POST /api/conversations/{id}/read` | [73-77](../server/Program.cs#L73-L77) | Stores `readThroughCursor` for `UserId:conversationId` |
| `GET /api/users/{userId}/unread` | [79-90](../server/Program.cs#L79-L90) | Per-conversation count of others' messages above the read cursor |
| `POST /api/presence/{userId}` | [92-97](../server/Program.cs#L92-L97) | Overwrites presence state |
| `POST`/`GET /api/conversations/{id}/typing` | [99-112](../server/Program.cs#L99-L112) | Typing state with an 8-second expiry filtered at read time |

## Compared With The TypeScript Twin

| Concern | TS twin | This repo |
| --- | --- | --- |
| Transport | Socket.IO events + HTTP history | HTTP only; clients would have to poll |
| Identity | `x-user-id` header / socket handshake | `AuthorId` / `UserId` in the request, trusted |
| Cursor | Base64 JSON of `{ createdAt, id }` | A single monotonic `long` from `Interlocked.Increment` |
| Idempotency key | Unique per `(senderId, clientNonce)` | Looked up across **all** messages by nonce alone |
| Read cursor | Server time, `lastReadAt` | Client-supplied cursor number |
| Presence / typing | Redis keys with TTL | `ConcurrentDictionary`; typing expiry checked on read, presence never expires |

## Findings From Reading The Code

Items marked *verify* need a running API.

1. **Message history has no access check.** The history route takes no user at all ([line 40](../server/Program.cs#L40)); anyone can read any conversation, including the DM.
2. **Global nonce dedupe leaks messages.** [Line 61](../server/Program.cs#L61) matches on `ClientNonce` only. Send a nonce that someone else already used (the seed nonces are `seed-1`..`seed-3`) and the API returns their message, from any conversation, with 200.
3. **Unsynchronised list.** `messages` is a `List<Message>` appended on line 69 while GET handlers enumerate it. Concurrent requests can throw `InvalidOperationException` ("Collection was modified") or corrupt the list. `sequence` is atomic; the list is not.
4. **Read cursor is unchecked.** [Line 75](../server/Program.cs#L75) accepts any number from any user for any conversation, including moving the cursor backwards.
5. **`Results.Forbid()` without authentication.** No authentication services are registered, so the non-member branch on line 58 likely throws and returns 500 rather than 403. *verify*
6. **No body validation.** `request.Body.Trim()` accepts empty strings and throws `NullReferenceException` for a missing body.
7. **Client/server drift.** The mock uses ids `ada`, `grace`, `katherine` and conversation `product`; the server uses `u-ada` and `c-product`. The client's third message is Katherine in `#product`; the server's is Grace in the DM. After the fake send delay, the client sets `cursor = Math.floor(Date.now() / 100)`, a number far larger than any server cursor.

## Exercises

1. **Map the surface.** Goal: list every endpoint from memory.
   **Check:** `grep -c "app.Map" server/Program.cs` prints `8`. Compare with the endpoint map above.

2. **Page by hand.** Goal: predict the result of `GET /api/conversations/c-product/messages?take=1`, then the next page.
   **Check:** a JavaScript port of lines 42-51 with the seed data prints `{"items":["m-1002"],"nextBefore":1002}` then, with `before=1002`, `{"items":["m-1001"],"nextBefore":null}`:
   `node -e "const m=[{id:'m-1001',c:'c-product',cur:1001},{id:'m-1002',c:'c-product',cur:1002},{id:'m-1003',c:'c-dm-ada-grace',cur:1003}];function page(conv,before,take){const limit=Math.min(Math.max(take??30,1),100);const p=m.filter(x=>x.c===conv&&(before==null||x.cur<before)).sort((a,b)=>b.cur-a.cur).slice(0,limit+1);const hasMore=p.length>limit;const items=p.slice(0,limit).sort((a,b)=>a.cur-b.cur);return {items:items.map(x=>x.id),nextBefore:hasMore?items[0].cur:null}};console.log(JSON.stringify(page('c-product',null,1)),JSON.stringify(page('c-product',1002,1)))"`

3. **Why is one number enough?** Goal: explain why this repo's cursor needs one field while the TS twin needs two.
   **Check:** `Interlocked.Increment(ref sequence)` on [line 67](../server/Program.cs#L67) makes cursors unique and strictly increasing, so there are no ties to break. The TS twin orders by `createdAt`, which can tie, so it adds `id`.

4. **Exploit the nonce.** Goal: describe the request that returns Grace's DM to Katherine.
   **Check:** `grep -n "ClientNonce ==" server/Program.cs` prints line 61. Katherine posts to `c-product` (she is a member) with `ClientNonce = "seed-3"`; the membership check passes, then line 61 finds `m-1003` from the DM and returns it. The fix is to scope the lookup by author (and arguably conversation).

5. **Unread math.** Goal: compute `GET /api/users/u-ada/unread` on a fresh start.
   **Check:** with no read state, `readThrough` is 0 ([line 85](../server/Program.cs#L85)). Product has one message from Grace (1002), the DM has one from Grace (1003); Ada's own 1001 is excluded. Expected: `c-product` 1, `c-dm-ada-grace` 1.

6. **Typing expiry.** Goal: explain how typing "expires" without a timer.
   **Check:** [lines 108-110](../server/Program.cs#L108-L110) filter on `ExpiresAt > UtcNow`. Entries are never removed, only hidden. Compare with Redis `EX` in the TS twin.

## C#/.NET Concepts To Practice

- **Top-level statements and closures:** handlers capture `messages`, `readState`, and `sequence` from the enclosing scope. Ask why `ref sequence` works inside a lambda here.
- **`ConcurrentDictionary` vs `List<T>`:** three stores are concurrent, the most-written one is not.
- **Positional records** for requests, responses, and state, and enums for kinds and statuses.
- **Optional query binding:** `long? before, int? take` bind from the query string automatically.

## What A Real-Time Version Would Add

The README's next steps are a fair list. In order of risk: authentication (finding 1, 2, 4), a lock or concurrent store for messages (finding 3), then a SignalR hub that broadcasts only after the message is stored, and presence with expiry. Write each as a short design note before touching code.

## Interview Prompts

- How do you prevent duplicate messages when the client retries, and what is the right scope for a nonce?
- Why is cursor pagination a better fit than offset pagination for chat?
- What belongs in Redis versus Postgres, and what did this repo put in memory instead?
- How would you rebuild unread counts after a bug, given only messages and read cursors?

## Risk Register

| Risk | Evidence | Fix |
| --- | --- | --- |
| Anyone reads any conversation | [Program.cs](../server/Program.cs#L40-L52) | Authenticate; check membership |
| Nonce collision returns others' messages | [Program.cs](../server/Program.cs#L61) | Scope by author |
| Data race on `messages` | [Program.cs](../server/Program.cs#L21), [L69](../server/Program.cs#L69) | Lock or concurrent collection |
| Client-controlled read cursor | [Program.cs](../server/Program.cs#L75) | Server-side, monotonic |
| No live delivery | whole file | SignalR hub |

## Verification Notes

Re-verified on 2026-10-06 by reading every file in this repo. The grep and `node -e` checks above were executed. No `dotnet` or `npm` commands were run.
