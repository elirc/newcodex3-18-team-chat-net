# Real-Time Team Chat Upskill Notes

## Core patterns

- Use WebSockets or SignalR for live delivery, but keep message persistence in normal HTTP-backed application services.
- Store message history in Postgres with cursor pagination. Avoid offset pagination because active conversations mutate constantly.
- Track presence in Redis with connection IDs and short TTLs so disconnected clients disappear without manual cleanup.
- Treat typing indicators as ephemeral events with expiry timestamps.
- Reconcile optimistic messages using an idempotent `clientNonce`.

## Production checklist

- Authorize every conversation read/write against membership.
- Deduplicate sends by unique `(conversation_id, client_nonce)`.
- Persist read cursors per user and conversation.
- Fan out socket events only after the database commit succeeds.
- Add backpressure and reconnect logic on the client.

## Interview prompts

- How do you prevent duplicate messages when the client retries?
- Why is cursor pagination a better fit than offset pagination for chat?
- What belongs in Redis versus Postgres?
- How would you rebuild unread counts after a bug?
