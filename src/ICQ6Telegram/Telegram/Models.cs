using System.Text.Json.Serialization;

namespace ICQ6Telegram.Telegram;

public sealed record UserDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("first_name")] string FirstName,
    [property: JsonPropertyName("last_name")] string LastName,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("bio")] string Bio,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("avatar_url")] string AvatarUrl,
    [property: JsonPropertyName("emoji_status_doc_id")] string? EmojiStatusDocId = null,
    [property: JsonPropertyName("emoji_status_title")] string? EmojiStatusTitle = null
);

public sealed record AuthStateDto(
    [property: JsonPropertyName("state")] string State, // disconnected | waiting_phone | waiting_code | waiting_password | waiting_qr | authorized
    [property: JsonPropertyName("meta")] Dictionary<string, object?> Meta,
    [property: JsonPropertyName("me")] UserDto? Me
);

public sealed record FolderDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("emoticon")] string Emoticon = ""
);

public sealed record LastMessageDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("sender_name")] string SenderName,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("out")] bool Out
);

public sealed record DialogDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind, // user | bot | saved | group | supergroup | forum | channel
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("last_seen")] string? LastSeen,
    [property: JsonPropertyName("pinned")] bool Pinned,
    [property: JsonPropertyName("archived")] bool Archived,
    [property: JsonPropertyName("unread_count")] int UnreadCount,
    [property: JsonPropertyName("unread_mentions_count")] int UnreadMentionsCount,
    [property: JsonPropertyName("muted")] bool Muted,
    [property: JsonPropertyName("verified")] bool Verified,
    [property: JsonPropertyName("scam")] bool Scam,
    [property: JsonPropertyName("is_contact")] bool IsContact,
    [property: JsonPropertyName("is_mutual_contact")] bool IsMutualContact,
    [property: JsonPropertyName("participants_count")] int? ParticipantsCount,
    [property: JsonPropertyName("can_send")] bool CanSend,
    [property: JsonPropertyName("avatar_url")] string AvatarUrl,
    [property: JsonPropertyName("last_message")] LastMessageDto? LastMessage,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("folder_ids")] List<string> FolderIds,
    [property: JsonPropertyName("read_inbox_max_id")] int ReadInboxMaxId = 0,
    [property: JsonPropertyName("top_message_id")] int TopMessageId = 0,
    [property: JsonPropertyName("emoji_status_doc_id")] string? EmojiStatusDocId = null,
    [property: JsonPropertyName("emoji_status_title")] string? EmojiStatusTitle = null
);

public sealed record EntityDto(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("length")] int Length,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("language")] string? Language = null,
    [property: JsonPropertyName("user_id")] string? UserId = null
);

public sealed record ReplyInfoDto(
    [property: JsonPropertyName("msg_id")] int MsgId,
    [property: JsonPropertyName("sender_name")] string SenderName,
    [property: JsonPropertyName("text")] string Text
);

public sealed record ReactionDto(
    [property: JsonPropertyName("emoji")] string Emoji,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("chosen")] bool Chosen
);

public sealed record KeyboardButtonDto(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("kind")] string Kind, // callback | url | copy | webview | switch_inline | reply | disabled
    [property: JsonPropertyName("data_b64")] string? DataB64 = null,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("copy_text")] string? CopyText = null,
    [property: JsonPropertyName("style_kind")] string StyleKind = "default", // default | primary | success | danger
    [property: JsonPropertyName("icon_doc_id")] string? IconEmojiDocId = null
);

public sealed record ReplyMarkupDto(
    [property: JsonPropertyName("is_inline")] bool IsInline,
    [property: JsonPropertyName("rows")] List<List<KeyboardButtonDto>> Rows
);

public sealed record RichBlockDto(
    [property: JsonPropertyName("kind")] string Kind, // title | subtitle | header | paragraph | quote | code | photo | video | document | divider | list | button_row | unsupported
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("media_id")] string? MediaId = null,
    [property: JsonPropertyName("is_photo")] bool IsPhoto = false,
    [property: JsonPropertyName("buttons")] List<KeyboardButtonDto>? Buttons = null
);

public sealed record TodoItemDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("completed")] bool Completed
);

public sealed record PollOptionDto(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("option_b64")] string OptionB64,
    [property: JsonPropertyName("voters")] int Voters,
    [property: JsonPropertyName("chosen")] bool Chosen
);

public sealed record MediaDto(
    [property: JsonPropertyName("kind")] string Kind, // photo | video | gif | voice | video_note | audio | document | sticker_webp | sticker_tgs | sticker_webm | poll | geo | contact | webpage
    [property: JsonPropertyName("mime")] string? Mime = null,
    [property: JsonPropertyName("filename")] string? Filename = null,
    [property: JsonPropertyName("size")] long? Size = null,
    [property: JsonPropertyName("duration")] int? Duration = null,
    [property: JsonPropertyName("width")] int? Width = null,
    [property: JsonPropertyName("height")] int? Height = null,
    [property: JsonPropertyName("alt")] string? Alt = null,
    [property: JsonPropertyName("url")] string? Url = null,
    [property: JsonPropertyName("thumb_url")] string? ThumbUrl = null,
    [property: JsonPropertyName("stripped_thumb")] string? StrippedThumb = null,
    [property: JsonPropertyName("doc_id")] string? DocId = null,
    [property: JsonPropertyName("question")] string? Question = null,
    [property: JsonPropertyName("closed")] bool? Closed = null,
    [property: JsonPropertyName("multiple_choice")] bool? MultipleChoice = null,
    [property: JsonPropertyName("quiz")] bool? Quiz = null,
    [property: JsonPropertyName("total_voters")] int? TotalVoters = null,
    [property: JsonPropertyName("options")] List<PollOptionDto>? Options = null,
    [property: JsonPropertyName("lat")] double? Lat = null,
    [property: JsonPropertyName("lon")] double? Lon = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("phone")] string? Phone = null,
    [property: JsonPropertyName("site_name")] string? SiteName = null,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("has_preview_media")] bool HasPreviewMedia = false,
    [property: JsonPropertyName("stars_amount")] long? StarsAmount = null,
    [property: JsonPropertyName("todo_items")] List<TodoItemDto>? TodoItems = null
);

public sealed record ServiceActionDto(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("video")] bool Video = false,
    [property: JsonPropertyName("duration")] int? Duration = null
);

public sealed record MessageDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("chat_id")] string ChatId,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("edit_date")] string? EditDate,
    [property: JsonPropertyName("out")] bool Out,
    [property: JsonPropertyName("sender_id")] string? SenderId,
    [property: JsonPropertyName("sender_name")] string SenderName,
    [property: JsonPropertyName("sender_avatar_url")] string? SenderAvatarUrl,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("entities")] List<EntityDto> Entities,
    [property: JsonPropertyName("reply_to")] ReplyInfoDto? ReplyTo,
    [property: JsonPropertyName("forward_from")] string? ForwardFrom,
    [property: JsonPropertyName("pinned")] bool Pinned,
    [property: JsonPropertyName("views")] int? Views,
    [property: JsonPropertyName("forwards")] int? Forwards,
    [property: JsonPropertyName("grouped_id")] string? GroupedId,
    [property: JsonPropertyName("reactions")] List<ReactionDto> Reactions,
    [property: JsonPropertyName("media")] MediaDto? Media,
    [property: JsonPropertyName("service_action")] ServiceActionDto? ServiceAction,
    [property: JsonPropertyName("reply_markup")] ReplyMarkupDto? ReplyMarkup = null,
    [property: JsonPropertyName("rich_blocks")] List<RichBlockDto>? RichBlocks = null
);

public sealed record ForumTopicDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("unread_count")] int UnreadCount,
    [property: JsonPropertyName("pinned")] bool Pinned,
    [property: JsonPropertyName("closed")] bool Closed,
    [property: JsonPropertyName("icon_color")] string IconColor
);

public sealed record MemberDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("last_seen")] string? LastSeen,
    [property: JsonPropertyName("avatar_url")] string AvatarUrl
);

public sealed record ChatInfoDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("username")] string Username,
    [property: JsonPropertyName("phone")] string Phone,
    [property: JsonPropertyName("verified")] bool Verified,
    [property: JsonPropertyName("can_send")] bool CanSend,
    [property: JsonPropertyName("avatar_url")] string AvatarUrl,
    [property: JsonPropertyName("bio")] string Bio,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("last_seen")] string? LastSeen,
    [property: JsonPropertyName("participants_count")] int? ParticipantsCount,
    [property: JsonPropertyName("is_contact")] bool IsContact,
    [property: JsonPropertyName("blocked")] bool Blocked,
    [property: JsonPropertyName("active_call")] bool ActiveCall,
    [property: JsonPropertyName("members")] List<MemberDto> Members,
    [property: JsonPropertyName("topics")] List<ForumTopicDto> Topics
);

public sealed record MessagesPageDto(
    [property: JsonPropertyName("chat_id")] string ChatId,
    [property: JsonPropertyName("messages")] List<MessageDto> Messages,
    [property: JsonPropertyName("pinned_message")] MessageDto? PinnedMessage,
    [property: JsonPropertyName("has_more")] bool HasMore,
    [property: JsonPropertyName("read_inbox_max_id")] int ReadInboxMaxId = 0,
    [property: JsonPropertyName("has_more_newer")] bool HasMoreNewer = false,
    [property: JsonPropertyName("anchored_at_unread")] bool AnchoredAtUnread = false
);

public sealed record StickerItemDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("set_id")] string SetId,
    [property: JsonPropertyName("access_hash")] string AccessHash,
    [property: JsonPropertyName("file_reference")] string FileReference,
    [property: JsonPropertyName("alt")] string Alt,
    [property: JsonPropertyName("kind")] string Kind, // webp | tgs | webm
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("thumb_url")] string ThumbUrl,
    [property: JsonPropertyName("stripped_thumb")] string? StrippedThumb = null
);

public sealed record StickerSetSummaryDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("access_hash")] string AccessHash,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("short_name")] string ShortName,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("is_animated")] bool IsAnimated,
    [property: JsonPropertyName("is_video")] bool IsVideo,
    [property: JsonPropertyName("thumb_url")] string? ThumbUrl
);

public sealed record GifItemDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("access_hash")] string AccessHash,
    [property: JsonPropertyName("file_reference")] string FileReference,
    [property: JsonPropertyName("mime")] string Mime,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("stripped_thumb")] string? StrippedThumb = null
);

public sealed record CallDto(
    [property: JsonPropertyName("call_id")] string CallId,
    [property: JsonPropertyName("peer_id")] string PeerId,
    [property: JsonPropertyName("peer_name")] string PeerName,
    [property: JsonPropertyName("peer_avatar")] string PeerAvatar,
    [property: JsonPropertyName("video")] bool Video,
    [property: JsonPropertyName("outgoing")] bool Outgoing,
    [property: JsonPropertyName("state")] string State, // requesting | ringing | connecting | active | ended
    [property: JsonPropertyName("emoji_fingerprint")] List<string> EmojiFingerprint,
    [property: JsonPropertyName("started_at")] double? StartedAt,
    [property: JsonPropertyName("reason")] string? Reason = null
);
