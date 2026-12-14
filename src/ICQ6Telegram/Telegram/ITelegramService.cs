namespace ICQ6Telegram.Telegram;

/// <summary>
/// Abstraction for Telegram engine (backed by WTelegramClient in runtime or FakeTelegramService in tests).
/// </summary>
public interface ITelegramService
{
    event Func<string, object?, Task>? OnEvent;

    AuthStateDto GetAuthState();
    Task StartAsync();
    Task StopAsync();
    Task ReconnectWithProxyAsync();

    // Auth & 2FA & QR
    Task<AuthStateDto> SendCodeAsync(string phone);
    Task<AuthStateDto> ResendCodeAsync();
    Task<AuthStateDto> CancelAuthStepAsync();
    Task<AuthStateDto> SignInCodeAsync(string code);
    Task<AuthStateDto> SignInPasswordAsync(string password);
    Task<AuthStateDto> StartQrLoginAsync();
    Task<AuthStateDto> LogoutAsync();
    Task<object> GetSecurityInfoAsync();

    // Profile & Presence
    Task<UserDto> UpdateProfileAsync(string firstName, string lastName, string bio);
    Task SetOnlineStatusAsync(bool online);

    // Dialogs, Search, Folders, Chats & Forums
    Task<(List<FolderDto> Folders, List<DialogDto> Dialogs)> RefreshDialogsAsync(int limit = 2000);
    bool IsChatMuted(string chatId);
    Task<List<DialogDto>> SearchGlobalAsync(string query);
    Task<ChatInfoDto> GetChatInfoAsync(string chatId);
    Task<List<ForumTopicDto>> GetForumTopicsAsync(string chatId);

    // Messages & Actions
    Task<MessagesPageDto> GetMessagesAsync(string chatId, int limit = 50, int offsetId = 0, int? topicId = null, int addOffset = 0, bool jumpToUnread = false);
    Task<List<MessageDto>> SearchMessagesAsync(string chatId, string query, int limit = 40);
    Task<MessageDto> SendMessageAsync(string chatId, string text, int? replyToId = null, int? topicId = null, string? parseMode = null);
    Task<MessageDto> SendFileAsync(string chatId, string filePath, string filename, string caption, int? replyToId, int? topicId, bool voiceNote, bool videoNote, bool forceDocument, string? transferId);
    Task<MessageDto> SendCachedDocumentAsync(string chatId, string docId, string accessHash, string fileReferenceB64, int? replyToId, int? topicId);
    Task<MessageDto> EditMessageAsync(string chatId, int msgId, string text);
    Task DeleteMessagesAsync(string chatId, List<int> msgIds, bool revoke = true);
    Task<List<MessageDto>> ForwardMessagesAsync(string fromChatId, string toChatId, List<int> msgIds);
    Task SendReactionAsync(string chatId, int msgId, string? emoji);
    Task<string?> ClickInlineButtonAsync(string chatId, int msgId, KeyboardButtonDto button);
    Task ToggleTodoItemAsync(string chatId, int msgId, int todoId, bool completed);
    Task<MessageDto> VotePollAsync(string chatId, int msgId, List<string> optionsB64);
    Task PinMessageAsync(string chatId, int msgId, bool unpin = false);
    Task MarkReadAsync(string chatId, int? maxId = null);
    Task SendTypingAsync(string chatId, string action = "typing");

    // Chat management
    Task SetChatPinnedAsync(string chatId, bool pinned);
    Task SetChatMutedAsync(string chatId, bool muted);
    Task SetChatArchivedAsync(string chatId, bool archived);
    Task<(string ChatId, string Title)> CreateGroupAsync(string title, List<string> userIds);
    Task<(string ChatId, string Title)> CreateChannelAsync(string title, string about, bool megagroup);
    Task<(string ChatId, string Title)> JoinChatAsync(string query);
    Task LeaveChatAsync(string chatId);
    Task AddGroupUsersAsync(string chatId, List<string> userIds);
    Task AddContactAsync(string userId, string firstName, string lastName);
    Task SetUserBlockedAsync(string userId, bool blocked);

    // Stickers & GIFs (fast batched)
    Task<List<StickerSetSummaryDto>> GetStickerSetsAsync();
    Task<List<StickerItemDto>> GetStickerSetItemsAsync(string setId, string accessHash);
    Task<List<GifItemDto>> GetSavedGifsAsync();

    // Cached binary resolution
    Task<CachedMedia?> ResolveAvatarAsync(string peerId);
    Task<CachedMedia?> ResolveMessageMediaAsync(string chatId, int msgId, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null);
    Task<CachedMedia?> ResolveStickerFileAsync(string setId, string accessHash, string docId, bool thumb, bool lottieJson);
    Task<CachedMedia?> ResolveGifFileAsync(string docId, bool thumb = false);
    Task<CachedMedia?> ResolveCustomEmojiAsync(long documentId, bool preferLottieJson = false);
    Task<CachedMedia?> ResolveRichMediaAsync(long mediaId, bool isPhoto, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null);

    // Calls
    CallDto? GetActiveCall();
    object GetCallCapabilities();
    Task<CallDto> StartCallAsync(string userId, bool video);
    Task<CallDto> AcceptCallAsync(string callId, bool video);
    Task<CallDto> DiscardCallAsync(string callId, string reason);
    Task<CallDto> ToggleVideoAsync(string callId, bool enabled);
    Task SendSignalingAsync(string callId, object data);
    object JoinGroupCall(string chatId, bool video);
    void LeaveGroupCall();
}
