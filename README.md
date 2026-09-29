# 18. Real-Time Team Chat (.NET + React)

Learning clone of the team chat project using ASP.NET Core and React TypeScript. It is designed as an enterprise-ready reference scaffold, not a runnable production service.

## What is inside

- ASP.NET Core minimal API with channels, DMs, cursor pagination, unread tracking, typing state, and presence.
- React TypeScript client that models optimistic messages being reconciled with server truth.
- Documentation focused on WebSocket lifecycle, Redis-backed presence, and Postgres message persistence.

## Production architecture

- Use SignalR or raw WebSockets at the edge for message, typing, and presence fanout.
- Persist messages in Postgres with a monotonic cursor column and channel membership checks.
- Store presence and typing indicators in Redis with short TTL keys.
- Reconcile optimistic client messages by `clientNonce` so duplicate sends do not create duplicate UI rows.

## Suggested next steps

1. Replace in-memory stores with EF Core entities and migrations.
2. Add SignalR hubs for `JoinConversation`, `SendMessage`, `Typing`, and `PresenceChanged`.
3. Add JWT auth and conversation membership authorization.
4. Add integration tests for cursor pagination and unread count behavior.
