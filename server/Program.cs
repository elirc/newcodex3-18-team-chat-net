using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin()));
var app = builder.Build();
app.UseCors();

var users = new[]
{
    new User("u-ada", "Ada Lovelace", "ada@example.com"),
    new User("u-grace", "Grace Hopper", "grace@example.com"),
    new User("u-katherine", "Katherine Johnson", "katherine@example.com")
};

var conversations = new List<Conversation>
{
    new("c-product", "Product", ConversationKind.Channel, users.Select(user => user.Id).ToArray()),
    new("c-dm-ada-grace", "Ada + Grace", ConversationKind.DirectMessage, new[] { "u-ada", "u-grace" })
};

var messages = new List<Message>
{
    new("m-1001", "c-product", "u-ada", "Kickoff notes are in the wiki.", "seed-1", 1001, DateTimeOffset.UtcNow.AddMinutes(-40), MessageStatus.Sent),
    new("m-1002", "c-product", "u-grace", "I will wire the socket lifecycle docs.", "seed-2", 1002, DateTimeOffset.UtcNow.AddMinutes(-25), MessageStatus.Sent),
    new("m-1003", "c-dm-ada-grace", "u-grace", "Can you review the launch copy?", "seed-3", 1003, DateTimeOffset.UtcNow.AddMinutes(-12), MessageStatus.Sent)
};

var readState = new ConcurrentDictionary<string, long>();
var presence = new ConcurrentDictionary<string, PresenceState>();
var typing = new ConcurrentDictionary<string, TypingState>();
var sequence = 1003L;

app.MapGet("/api/bootstrap", () => Results.Ok(new
{
    users,
    conversations,
    presence = users.Select(user => presence.GetOrAdd(user.Id, _ => new PresenceState(user.Id, PresenceStatus.Offline, null, DateTimeOffset.UtcNow)))
}));

app.MapGet("/api/conversations/{conversationId}/messages", (string conversationId, long? before, int? take) =>
{
    var limit = Math.Clamp(take ?? 30, 1, 100);
    var page = messages
        .Where(message => message.ConversationId == conversationId && (!before.HasValue || message.Cursor < before.Value))
        .OrderByDescending(message => message.Cursor)
        .Take(limit + 1)
        .ToList();

    var hasMore = page.Count > limit;
    var items = page.Take(limit).OrderBy(message => message.Cursor).ToArray();
    return Results.Ok(new MessagePage(items, hasMore ? items.FirstOrDefault()?.Cursor : null));
});

app.MapPost("/api/messages", (SendMessageRequest request) =>
{
    if (!conversations.Any(conversation => conversation.Id == request.ConversationId && conversation.MemberIds.Contains(request.AuthorId)))
    {
        return Results.Forbid();
    }

    var existing = messages.FirstOrDefault(message => message.ClientNonce == request.ClientNonce);
    if (existing is not null)
    {
        return Results.Ok(existing);
    }

    var cursor = Interlocked.Increment(ref sequence);
    var message = new Message($"m-{cursor}", request.ConversationId, request.AuthorId, request.Body.Trim(), request.ClientNonce, cursor, DateTimeOffset.UtcNow, MessageStatus.Sent);
    messages.Add(message);
    return Results.Created($"/api/conversations/{request.ConversationId}/messages?before={cursor + 1}", message);
});

app.MapPost("/api/conversations/{conversationId}/read", (string conversationId, MarkReadRequest request) =>
{
    readState[$"{request.UserId}:{conversationId}"] = request.Cursor;
    return Results.Ok(new { conversationId, request.UserId, readThroughCursor = request.Cursor });
});

app.MapGet("/api/users/{userId}/unread", (string userId) =>
{
    var counts = conversations
        .Where(conversation => conversation.MemberIds.Contains(userId))
        .Select(conversation =>
        {
            readState.TryGetValue($"{userId}:{conversation.Id}", out var readThrough);
            var unread = messages.Count(message => message.ConversationId == conversation.Id && message.Cursor > readThrough && message.AuthorId != userId);
            return new { conversation.Id, unread };
        });
    return Results.Ok(counts);
});

app.MapPost("/api/presence/{userId}", (string userId, SetPresenceRequest request) =>
{
    var state = new PresenceState(userId, request.Status, request.ConnectionId, DateTimeOffset.UtcNow);
    presence[userId] = state;
    return Results.Ok(state);
});

app.MapPost("/api/conversations/{conversationId}/typing", (string conversationId, TypingRequest request) =>
{
    var state = new TypingState(conversationId, request.UserId, request.IsTyping, DateTimeOffset.UtcNow.AddSeconds(8));
    typing[$"{conversationId}:{request.UserId}"] = state;
    return Results.Ok(state);
});

app.MapGet("/api/conversations/{conversationId}/typing", (string conversationId) =>
{
    var active = typing.Values
        .Where(state => state.ConversationId == conversationId && state.IsTyping && state.ExpiresAt > DateTimeOffset.UtcNow)
        .ToArray();
    return Results.Ok(active);
});

app.Run();

record User(string Id, string Name, string Email);
record Conversation(string Id, string Name, ConversationKind Kind, string[] MemberIds);
record Message(string Id, string ConversationId, string AuthorId, string Body, string ClientNonce, long Cursor, DateTimeOffset CreatedAt, MessageStatus Status);
record MessagePage(Message[] Items, long? NextBefore);
record SendMessageRequest(string ConversationId, string AuthorId, string Body, string ClientNonce);
record MarkReadRequest(string UserId, long Cursor);
record SetPresenceRequest(PresenceStatus Status, string? ConnectionId);
record TypingRequest(string UserId, bool IsTyping);
record PresenceState(string UserId, PresenceStatus Status, string? ConnectionId, DateTimeOffset LastSeenAt);
record TypingState(string ConversationId, string UserId, bool IsTyping, DateTimeOffset ExpiresAt);
enum ConversationKind { Channel, DirectMessage }
enum MessageStatus { Pending, Sent, Failed }
enum PresenceStatus { Offline, Online, Away }
