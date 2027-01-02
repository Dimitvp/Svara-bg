using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Svara.Chat.Application.Dtos;
using Svara.Chat.Application.Helpers;
using Svara.Chat.Application.Repositories;
using Svara.Chat.Application.Services;
using Svara.Chat.Domain;
using Svara.Shared.Infrastructure.Security;

namespace Svara.Chat.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly IGlobalMessageBuffer      _globalBuffer;
    private readonly IChatConnectionTracker   _tracker;
    private readonly IDirectMessageRepository _dmRepository;
    private readonly IBlockService            _blockService;
    private readonly IFriendshipRepository    _friendshipRepo;
    private readonly ITableParticipantsProvider _tableParticipants;
    private readonly TableChatMembers         _tableChatMembers;
    private readonly ILogger<ChatHub>         _logger;

    public ChatHub(
        IGlobalMessageBuffer      globalBuffer,
        IChatConnectionTracker    tracker,
        IDirectMessageRepository  dmRepository,
        IBlockService             blockService,
        IFriendshipRepository     friendshipRepo,
        ITableParticipantsProvider tableParticipants,
        TableChatMembers          tableChatMembers,
        ILogger<ChatHub>          logger)
    {
        _globalBuffer      = globalBuffer;
        _tracker           = tracker;
        _dmRepository      = dmRepository;
        _blockService      = blockService;
        _friendshipRepo    = friendshipRepo;
        _tableParticipants = tableParticipants;
        _tableChatMembers  = tableChatMembers;
        _logger            = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();
        _tracker.Register(userId, Context.ConnectionId);

        var unread = await _dmRepository.GetUnreadCountAsync(userId);
        if (unread > 0)
            await Clients.Caller.SendAsync("UnreadCountUpdated", unread);

        // Notify online friends that this user came online.
        var friends = await _friendshipRepo.GetFriendsAsync(userId);
        foreach (var friend in friends)
        {
            var connId = _tracker.GetConnectionId(friend.FriendId);
            if (connId is not null)
                await Clients.Client(connId).SendAsync("FriendCameOnline", new
                {
                    userId   = userId,
                    userName = GetDisplayName(),
                });
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = GetUserId();

        // A late disconnect of a socket the user has already replaced (automatic reconnect)
        // must not announce them as offline — they are still online on the new connection.
        var isCurrentConnection = _tracker.GetConnectionId(userId) == Context.ConnectionId;
        _tracker.Unregister(Context.ConnectionId);
        _tableChatMembers.RemoveConnection(Context.ConnectionId);

        if (isCurrentConnection)
        {
            var friends = await _friendshipRepo.GetFriendsAsync(userId);
            foreach (var friend in friends)
            {
                var connId = _tracker.GetConnectionId(friend.FriendId);
                if (connId is not null)
                    await Clients.Client(connId).SendAsync("FriendWentOffline", userId);
            }
        }

        await base.OnDisconnectedAsync(exception);
    }

    // ── Global chat ───────────────────────────────────────────────────────────

    public async Task JoinGlobal()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, "global");
        var recent = await _globalBuffer.GetRecentAsync(100);
        await Clients.Caller.SendAsync("RecentGlobalMessages", recent);
    }

    public Task LeaveGlobal()
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, "global");

    public async Task SendGlobal(string content)
    {
        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да пишат в чата — регистрирай се.");
        ValidateChatContent(content, maxLength: 500, allowNewlines: false);

        var message = new GlobalChatMessage
        {
            MessageId  = Guid.NewGuid(),
            SenderId   = GetUserId(),
            SenderName = GetDisplayName(),
            Content    = content,
            SentAt     = DateTimeOffset.UtcNow,
            Channel    = ChatChannel.Global,
        };

        await _globalBuffer.AddAsync(message);
        await Clients.Group("global").SendAsync("GlobalMessage", message);
    }

    // ── Table chat ────────────────────────────────────────────────────────────

    // Only the table's participants (seated players, including those in the disconnect grace
    // period, and approved observers — see ITableParticipantsProvider) may read or write its chat.

    public async Task JoinTable(string tableId)
    {
        var table  = ParseTableId(tableId);
        var userId = GetUserId();
        if (!await IsTableParticipantAsync(table, userId))
            throw new HubException("Чатът на тази маса е само за играчите и кибиците на масата.");

        await Groups.AddToGroupAsync(Context.ConnectionId, TableGroup(table));
        _tableChatMembers.Add(table, Context.ConnectionId, userId);
    }

    public async Task LeaveTable(string tableId)
    {
        var table = ParseTableId(tableId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, TableGroup(table));
        _tableChatMembers.Remove(table, Context.ConnectionId);
    }

    public async Task SendToTable(string tableId, string content)
    {
        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да пишат в чата — регистрирай се.");
        var table = ParseTableId(tableId);
        ValidateChatContent(content, maxLength: 500, allowNewlines: false);
        if (!await IsTableParticipantAsync(table, GetUserId()))
            throw new HubException("Само играчите и кибиците на масата могат да пишат в чата ѝ.");

        await EvictFormerParticipantsAsync(table);

        var message = new GlobalChatMessage
        {
            MessageId  = Guid.NewGuid(),
            SenderId   = GetUserId(),
            SenderName = GetDisplayName(),
            Content    = content,
            SentAt     = DateTimeOffset.UtcNow,
            Channel    = ChatChannel.Table,
        };

        await Clients.Group(TableGroup(table)).SendAsync("TableMessage", message);
    }

    private async Task<bool> IsTableParticipantAsync(Guid tableId, string userId)
    {
        if ((await _tableParticipants.GetParticipantsAsync(tableId)).Contains(userId)) return true;
        // The cached list can predate this user sitting down or being approved — ask Game again.
        return (await _tableParticipants.GetParticipantsAsync(tableId, fresh: true)).Contains(userId);
    }

    /// <summary>
    /// Leaving, a kick, a ban or the table's deletion happen in the Game service, which does not
    /// tell Chat. So before each table message, connections whose user is no longer a participant
    /// are dropped from the group — from then on they stop receiving the table's messages.
    /// </summary>
    private async Task EvictFormerParticipantsAsync(Guid tableId)
    {
        var participants = await _tableParticipants.GetParticipantsAsync(tableId);
        foreach (var (connectionId, userId) in _tableChatMembers.Of(tableId))
        {
            if (participants.Contains(userId)) continue;
            await Groups.RemoveFromGroupAsync(connectionId, TableGroup(tableId));
            _tableChatMembers.Remove(tableId, connectionId);
        }
    }

    private static Guid ParseTableId(string tableId) =>
        Guid.TryParse(tableId, out var id) ? id : throw new HubException("Невалидно ID на маса.");

    private static string TableGroup(Guid tableId) => $"table:{tableId}";

    // ── Direct messages ───────────────────────────────────────────────────────

    public async Task SendDirect(string toUserId, string content)
    {
        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да изпращат съобщения — регистрирай се.");
        if (string.IsNullOrWhiteSpace(toUserId))
            throw new HubException("Невалиден получател.");
        // Direct messages are private, so newlines are allowed (unlike the public channels).
        ValidateChatContent(content, maxLength: 1000, allowNewlines: true);

        var senderId = GetUserId();
        if (senderId == toUserId)
            throw new HubException("Не можете да изпращате съобщения до себе си.");

        // Silent drop — sender must not know they are blocked.
        if (await _blockService.IsBlockedAsync(senderId, toUserId))
            return;

        var entity = new DirectMessage(senderId, GetDisplayName(), toUserId, content);
        await _dmRepository.SaveAsync(entity);

        var dto = ToDto(entity);

        // Deliver to recipient if online.
        var recipientConnId = _tracker.GetConnectionId(toUserId);
        if (recipientConnId is not null)
            await Clients.Client(recipientConnId).SendAsync("DirectMessage", dto);

        // Always echo back to caller so sender UI updates immediately.
        await Clients.Caller.SendAsync("DirectMessage", dto);
    }

    public async Task LoadDirectHistory(
        string withUserId,
        string? cursorSentAt,
        string? cursorId,
        int limit = 30)
    {
        limit = Math.Clamp(limit, 1, 50);

        DateTimeOffset? beforeSentAt = null;
        Guid?           beforeId     = null;

        if (!string.IsNullOrEmpty(cursorSentAt) &&
            DateTimeOffset.TryParse(cursorSentAt, null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var parsedAt))
            beforeSentAt = parsedAt;

        if (!string.IsNullOrEmpty(cursorId) && Guid.TryParse(cursorId, out var parsedId))
            beforeId = parsedId;

        var messages = await _dmRepository.GetConversationAsync(
            GetUserId(), withUserId, beforeSentAt, beforeId, limit + 1);

        var hasMore = messages.Count > limit;
        var page    = hasMore ? messages.Take(limit).ToList() : messages.ToList();

        var nextCursor = hasMore ? ChatCursorHelper.Encode(page[^1].SentAt, page[^1].Id) : null;

        var result = new DirectMessagePageDto
        {
            Messages   = page.Select(ToDto).ToList(),
            NextCursor = nextCursor,
        };

        await Clients.Caller.SendAsync("DirectHistory", result);
    }

    // ── Friends ───────────────────────────────────────────────────────────────

    public async Task SendFriendRequest(string toUserId)
    {
        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да добавят приятели — регистрирай се.");
        if (string.IsNullOrWhiteSpace(toUserId))
            throw new HubException("Невалиден потребител.");

        var callerId   = GetUserId();
        var callerName = GetDisplayName();

        if (callerId == toUserId)
            throw new HubException("Не можете да добавите себе си.");

        var existing = await _friendshipRepo.FindAsync(callerId, toUserId);
        if (existing is not null)
        {
            if (existing.Status == FriendshipStatus.Pending)
                throw new HubException("Вече имате изпратена покана.");
            if (existing.Status == FriendshipStatus.Accepted)
                throw new HubException("Вече сте приятели.");

            // Declined — remove old entry so a fresh request can be created.
            await _friendshipRepo.RemoveAsync(existing);
            await _friendshipRepo.SaveChangesAsync();
        }

        var friendship = new Friendship(callerId, callerName, toUserId);
        await _friendshipRepo.AddAsync(friendship);
        await _friendshipRepo.SaveChangesAsync();

        var recipientConnId = _tracker.GetConnectionId(toUserId);
        if (recipientConnId is not null)
            await Clients.Client(recipientConnId).SendAsync("FriendRequestReceived", new
            {
                requestId     = friendship.Id,
                requesterId   = callerId,
                requesterName = callerName,
                sentAt        = friendship.CreatedAt,
            });

        await Clients.Caller.SendAsync("FriendRequestSent", friendship.Id);
    }

    public async Task AcceptFriendRequest(Guid requestId)
    {
        var callerId   = GetUserId();
        var callerName = GetDisplayName();

        var friendship = await _friendshipRepo.FindByIdAsync(requestId)
            ?? throw new HubException("Поканата не е намерена.");

        if (friendship.AddresseeId != callerId)
            throw new HubException("Нямате право да приемете тази покана.");

        friendship.Accept(callerName);
        await _friendshipRepo.SaveChangesAsync();

        var payload = new
        {
            friendId   = callerId,
            friendName = callerName,
        };

        var requesterConnId = _tracker.GetConnectionId(friendship.RequesterId);
        if (requesterConnId is not null)
            await Clients.Client(requesterConnId).SendAsync("FriendRequestAccepted", new
            {
                friendId   = callerId,
                friendName = callerName,
            });

        await Clients.Caller.SendAsync("FriendRequestAccepted", new
        {
            friendId   = friendship.RequesterId,
            friendName = friendship.RequesterName,
        });
    }

    public async Task DeclineFriendRequest(Guid requestId)
    {
        var callerId = GetUserId();

        var friendship = await _friendshipRepo.FindByIdAsync(requestId)
            ?? throw new HubException("Поканата не е намерена.");

        if (friendship.AddresseeId != callerId)
            throw new HubException("Нямате право да откажете тази покана.");

        friendship.Decline();
        await _friendshipRepo.SaveChangesAsync();

        // Silent decline — requester is NOT notified.
        await Clients.Caller.SendAsync("FriendRequestDeclined", requestId);
    }

    public async Task RemoveFriend(string friendId)
    {
        if (string.IsNullOrWhiteSpace(friendId))
            throw new HubException("Невалиден потребител.");

        var callerId = GetUserId();
        var friendship = await _friendshipRepo.FindAsync(callerId, friendId)
            ?? throw new HubException("Приятелството не е намерено.");

        if (friendship.Status != FriendshipStatus.Accepted)
            throw new HubException("Не сте приятели с този потребител.");

        // Physical delete — unfriending is permanent.
        await _friendshipRepo.RemoveAsync(friendship);
        await _friendshipRepo.SaveChangesAsync();

        var friendConnId = _tracker.GetConnectionId(friendId);
        if (friendConnId is not null)
            await Clients.Client(friendConnId).SendAsync("FriendRemoved", callerId);

        await Clients.Caller.SendAsync("FriendRemoved", friendId);
    }

    public async Task NotifyFriendCreatedTable(string tableId, string tableName, string[] excludePlayerIds)
    {
        ValidateTableNotification(tableId, tableName);
        var callerId   = GetUserId();
        var callerName = GetDisplayName();
        var friends    = await _friendshipRepo.GetFriendsAsync(callerId);
        var excluded   = new HashSet<string>(excludePlayerIds ?? [], StringComparer.OrdinalIgnoreCase);

        foreach (var friend in friends)
        {
            if (excluded.Contains(friend.FriendId)) continue;
            var connId = _tracker.GetConnectionId(friend.FriendId);
            if (connId is not null)
                await Clients.Client(connId).SendAsync("FriendCreatedTable", new
                {
                    fromUserId   = callerId,
                    fromUserName = callerName,
                    tableId      = tableId,
                    tableName    = tableName,
                });
        }
    }

    public async Task NotifyFriendJoinedTable(string tableId, string tableName, string[] excludePlayerIds)
    {
        ValidateTableNotification(tableId, tableName);
        var callerId   = GetUserId();
        var callerName = GetDisplayName();
        var friends    = await _friendshipRepo.GetFriendsAsync(callerId);
        var excluded   = new HashSet<string>(excludePlayerIds ?? [], StringComparer.OrdinalIgnoreCase);

        foreach (var friend in friends)
        {
            if (excluded.Contains(friend.FriendId)) continue;
            var connId = _tracker.GetConnectionId(friend.FriendId);
            if (connId is not null)
                await Clients.Client(connId).SendAsync("FriendJoinedTable", new
                {
                    fromUserId   = callerId,
                    fromUserName = callerName,
                    tableId      = tableId,
                    tableName    = tableName,
                });
        }
    }

    public async Task InviteToTable(string friendId, string tableId)
    {
        if (Context.User.IsGuest())
            throw new HubException("Гостите не могат да канят приятели — регистрирай се.");
        if (string.IsNullOrWhiteSpace(friendId))
            throw new HubException("Невалиден потребител.");
        if (string.IsNullOrWhiteSpace(tableId))
            throw new HubException("Невалидно ID на маса.");

        var callerId = GetUserId();
        var friendship = await _friendshipRepo.FindAsync(callerId, friendId);

        if (friendship is null || friendship.Status != FriendshipStatus.Accepted)
            throw new HubException("Не сте приятели с този потребител.");

        var friendConnId = _tracker.GetConnectionId(friendId)
            ?? throw new HubException("Приятелят е офлайн в момента.");

        await Clients.Client(friendConnId).SendAsync("TableInviteReceived", new
        {
            fromUserId   = callerId,
            fromUserName = GetDisplayName(),
            tableId      = tableId,
        });

        await Clients.Caller.SendAsync("TableInviteSent", friendId);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Shared validation for every outbound chat message: non-empty, within the length
    /// limit, and (for public channels) free of line breaks.
    /// </summary>
    private static void ValidateChatContent(string content, int maxLength, bool allowNewlines)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new HubException("Съобщението не може да е празно.");
        if (content.Length > maxLength)
            throw new HubException($"Съобщението не може да надвишава {maxLength} знака.");
        if (!allowNewlines && (content.Contains('\n') || content.Contains('\r')))
            throw new HubException("Съобщенията не могат да съдържат нови редове.");
    }

    /// <summary>
    /// A friend notification is relayed to other players as-is, so it must name a real table id
    /// and carry a table name no longer than Game allows — never an arbitrary payload.
    /// </summary>
    private static void ValidateTableNotification(string tableId, string tableName)
    {
        if (!Guid.TryParse(tableId, out _))
            throw new HubException("Невалидно ID на маса.");
        if (tableName is null || tableName.Length > ChatLimits.TableNameMaxLength)
            throw new HubException($"Името на масата не може да надвишава {ChatLimits.TableNameMaxLength} знака.");
    }

    private string GetUserId()
        => Context.User.GetSubjectId()
           ?? throw new HubException("Неоторизиран достъп.");

    private string GetDisplayName() => Context.User.GetDisplayName("Потребител");

    private static DirectMessageDto ToDto(DirectMessage m) => new()
    {
        MessageId    = m.Id,
        FromUserId   = m.FromUserId,
        FromUserName = m.FromUserName,
        ToUserId     = m.ToUserId,
        Content      = m.Content,
        SentAt       = m.SentAt,
        IsRead       = m.IsRead,
    };
}
