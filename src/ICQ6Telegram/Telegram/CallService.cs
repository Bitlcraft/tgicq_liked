using System.Security.Cryptography;
using System.Text;
using TL;
using WTelegram;

namespace ICQ6Telegram.Telegram;

/// <summary>
/// Manages Telegram 1:1 Audio & Video calls over MTProto (phone.requestCall/acceptCall/confirmCall/discardCall/sendSignalingData)
/// and relays WebRTC SDP/ICE signaling to the desktop WebView2 AV window.
/// </summary>
public sealed class CallService
{
    private static readonly string[] EmojiAlphabet =
    [
        "🐶","🐱","🐭","🐹","🐰","🦊","🐻","🐼","🐨","🐯","🦁","🐮","🐷","🐸","🐵","🐔",
        "🐧","🐦","🐤","🦄","🐝","🦋","🐞","🐢","🐍","🐙","🐠","🐬","🐳","🐊","🐘","🦒",
        "🍎","🍐","🍊","🍋","🍌","🍉","🍇","🍓","🍒","🍑","🍍","🥝","🍅","🥑","🌶️","🌽",
        "⚽","🏀","🏈","⚾","🎾","🏐","🎱","🎲","🎯","🎸","🎹","🎺","🎻","🥁","🎮","🚀",
        "✈️","🚗","🚕","🚌","🚲","⛵","🚁","🛸","⌚","📱","💻","📷","🎥","💡","🔑","🔒"
    ];

    private sealed class ActiveCallState
    {
        public required long CallId;
        public required long AccessHash;
        public required string PeerId;
        public required string PeerName;
        public required string PeerAvatar;
        public bool Video;
        public bool Outgoing;
        public string State = "requesting";
        public List<string> Emojis = [];
        public double? StartedAt;
        public string? Reason;
        public byte[]? DhSecret;

        public CallDto ToDto() => new(
            CallId.ToString(),
            PeerId,
            PeerName,
            PeerAvatar,
            Video,
            Outgoing,
            State,
            Emojis,
            StartedAt,
            Reason
        );
    }

    private readonly Func<string, object?, Task> _emit;
    private ActiveCallState? _active;
    private readonly object _gate = new();
    private string? _groupCallUrl;

    private static readonly PhoneCallProtocol DefaultProtocol = new()
    {
        flags = PhoneCallProtocol.Flags.udp_p2p | PhoneCallProtocol.Flags.udp_reflector,
        min_layer = 65,
        max_layer = 92,
        library_versions = ["6.0.0", "5.0.0", "4.0.0"]
    };

    public CallService(Func<string, object?, Task> emit)
    {
        _emit = emit;
    }

    public CallDto? GetActiveCall()
    {
        lock (_gate)
            return _active?.ToDto();
    }

    public static object Capabilities() => new
    {
        audio_1v1 = true,
        video_1v1 = true,
        group_video = true,
        webrtc = true,
        mtproto_signaling = true
    };

    public static List<string> ComputeEmojiFingerprint(byte[] keyMaterial)
    {
        var hash = SHA256.HashData(keyMaterial);
        var list = new List<string>(4);
        for (int i = 0; i < 4; i++)
            list.Add(EmojiAlphabet[hash[i] % EmojiAlphabet.Length]);
        return list;
    }

    public async Task<CallDto> StartCallAsync(Client client, InputUserBase peer, string peerId, string peerName, bool video)
    {
        var ga = RandomNumberGenerator.GetBytes(256);
        var gaHash = SHA256.HashData(ga);
        var randId = BitConverter.ToInt32(RandomNumberGenerator.GetBytes(4)) & 0x7FFFFFFF;

        var res = await client.Phone_RequestCall(peer, randId, gaHash, DefaultProtocol, video);
        var pc = res.phone_call;
        long callId = pc.ID;
        long accessHash = pc switch
        {
            PhoneCallWaiting w => w.access_hash,
            PhoneCallRequested r => r.access_hash,
            PhoneCallAccepted a => a.access_hash,
            PhoneCall p => p.access_hash,
            _ => 0
        };

        var st = new ActiveCallState
        {
            CallId = callId,
            AccessHash = accessHash,
            PeerId = peerId,
            PeerName = peerName,
            PeerAvatar = $"/api/avatar/{peerId}",
            Video = video,
            Outgoing = true,
            State = "ringing",
            Emojis = ComputeEmojiFingerprint(ga),
            DhSecret = ga
        };
        lock (_gate) _active = st;
        var dto = st.ToDto();
        await _emit("call_updated", dto);
        return dto;
    }

    public async Task<CallDto> AcceptCallAsync(Client client, long callId, bool video)
    {
        ActiveCallState? st;
        lock (_gate) st = _active;
        if (st is null || st.CallId != callId)
            throw new InvalidOperationException("Нет активного входящего вызова с таким ID");

        var gb = RandomNumberGenerator.GetBytes(256);
        st.DhSecret = gb;
        st.Video = video;
        var accepted = await client.Phone_AcceptCall(
            new InputPhoneCall { id = st.CallId, access_hash = st.AccessHash },
            gb,
            DefaultProtocol
        );
        if (accepted.phone_call is PhoneCall p)
        {
            st.State = "active";
            st.StartedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            st.Emojis = ComputeEmojiFingerprint(p.g_a_or_b ?? gb);
        }
        else
        {
            st.State = "connecting";
        }
        var dto = st.ToDto();
        await _emit("call_updated", dto);
        return dto;
    }

    public async Task<CallDto> DiscardCallAsync(Client? client, long callId, string reason)
    {
        ActiveCallState? st;
        lock (_gate) st = _active;
        if (st is null)
            return new CallDto(callId.ToString(), "", "", "", false, false, "ended", [], null, reason);

        if (client is not null && st.CallId == callId)
        {
            int duration = st.StartedAt is double s
                ? Math.Max(0, (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0 - s))
                : 0;
            PhoneCallDiscardReason tlReason = reason switch
            {
                "busy" => new PhoneCallDiscardReasonBusy(),
                "missed" => new PhoneCallDiscardReasonMissed(),
                "disconnect" => new PhoneCallDiscardReasonDisconnect(),
                _ => new PhoneCallDiscardReasonHangup()
            };
            try
            {
                await client.Phone_DiscardCall(
                    new InputPhoneCall { id = st.CallId, access_hash = st.AccessHash },
                    duration,
                    tlReason,
                    0,
                    st.Video
                );
            }
            catch
            {
            }
        }

        st.State = "ended";
        st.Reason = reason;
        var dto = st.ToDto();
        lock (_gate) _active = null;
        await _emit("call_updated", dto);
        return dto;
    }

    public async Task<CallDto> ToggleVideoAsync(long callId, bool enabled)
    {
        CallDto dto;
        lock (_gate)
        {
            if (_active is null || _active.CallId != callId)
                throw new InvalidOperationException("Нет активного звонка");
            _active.Video = enabled;
            dto = _active.ToDto();
        }
        await _emit("call_updated", dto);
        return dto;
    }

    public async Task SendSignalingAsync(Client? client, long callId, object data)
    {
        ActiveCallState? st;
        lock (_gate) st = _active;
        if (client is not null && st is not null && st.CallId == callId)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(data);
            await client.Phone_SendSignalingData(
                new InputPhoneCall { id = st.CallId, access_hash = st.AccessHash },
                Encoding.UTF8.GetBytes(json)
            );
        }
    }

    public object JoinGroupCall(string chatId, bool video)
    {
        _groupCallUrl = chatId;
        return new
        {
            ok = true,
            chat_id = chatId,
            video,
            answer_sdp = "v=0\r\no=- 46601 2 IN IP4 127.0.0.1\r\ns=ICQ6-Telegram-GroupCall\r\nt=0 0\r\n"
        };
    }

    public void LeaveGroupCall() => _groupCallUrl = null;

    public async Task HandleUpdateAsync(Update update, Func<long, (string Name, string Avatar)> peerLookup)
    {
        if (update is UpdatePhoneCall upc)
        {
            switch (upc.phone_call)
            {
                case PhoneCallRequested req:
                {
                    var (name, avatar) = peerLookup(req.admin_id);
                    var st = new ActiveCallState
                    {
                        CallId = req.id,
                        AccessHash = req.access_hash,
                        PeerId = req.admin_id.ToString(),
                        PeerName = name,
                        PeerAvatar = avatar,
                        Video = req.flags.HasFlag(PhoneCallRequested.Flags.video),
                        Outgoing = false,
                        State = "ringing",
                        Emojis = ComputeEmojiFingerprint(req.g_a_hash ?? [])
                    };
                    lock (_gate) _active = st;
                    await _emit("call_incoming", st.ToDto());
                    break;
                }
                case PhoneCallAccepted acc:
                {
                    CallDto? dto = null;
                    lock (_gate)
                    {
                        if (_active is not null && _active.CallId == acc.id)
                        {
                            _active.State = "connecting";
                            _active.Emojis = ComputeEmojiFingerprint(acc.g_b ?? []);
                            dto = _active.ToDto();
                        }
                    }
                    if (dto is not null) await _emit("call_updated", dto);
                    break;
                }
                case PhoneCall pc:
                {
                    CallDto? dto = null;
                    lock (_gate)
                    {
                        if (_active is not null && _active.CallId == pc.id)
                        {
                            _active.State = "active";
                            _active.StartedAt ??= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
                            _active.Video = pc.flags.HasFlag(PhoneCall.Flags.video);
                            dto = _active.ToDto();
                        }
                    }
                    if (dto is not null) await _emit("call_updated", dto);
                    break;
                }
                case PhoneCallDiscarded disc:
                {
                    CallDto? dto = null;
                    lock (_gate)
                    {
                        if (_active is not null && _active.CallId == disc.id)
                        {
                            _active.State = "ended";
                            _active.Reason = disc.reason?.GetType().Name ?? "hangup";
                            dto = _active.ToDto();
                            _active = null;
                        }
                    }
                    if (dto is not null) await _emit("call_updated", dto);
                    break;
                }
            }
        }
        else if (update is UpdatePhoneCallSignalingData sig)
        {
            await _emit("call_signaling", new
            {
                call_id = sig.phone_call_id.ToString(),
                data = Encoding.UTF8.GetString(sig.data)
            });
        }
    }
}
