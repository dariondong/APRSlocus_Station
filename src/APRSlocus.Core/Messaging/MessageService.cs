using APRSlocus.Core.Aprs;

namespace APRSlocus.Core.Messaging;

public enum MessageDirection { Incoming, Outgoing, System }

public enum MessageDelivery { Pending, Acked, Failed, Received, Rejected }

public sealed class ChatMessage
{
    public string Id { get; set; } = "";
    public string Peer { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.UtcNow;
    public MessageDirection Direction { get; set; }
    public MessageDelivery Delivery { get; set; }
    public AprsChannel Channel { get; set; }
    public string? RawLine { get; set; }
    public bool IsGroup { get; set; }
    public int Retries { get; set; }

    public bool IsOutgoing => Direction == MessageDirection.Outgoing;
}

public sealed class IncomingMessageEventArgs : EventArgs
{
    public required ChatMessage Message { get; init; }
    public bool RequiresAck { get; init; }
    public string? AckId { get; init; }
}

/// <summary>
/// APRS 消息服务：收发、自动 ACK、超时重发（20 秒 × 3）、去重。
///
/// 消息文本上限 67 字符（APRS101）。消息 ID 为 1–5 位字母数字；
/// 带 `_` 后缀的 no-ack 消息不自动回执。
/// </summary>
public sealed class MessageService : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<string, ChatMessage> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Threading.Timer _retryTimer;
    private readonly List<ChatMessage> _history = new();
    private int _nextId = 1;

    public MessageService()
    {
        _retryTimer = new System.Threading.Timer(_ => RetryTick(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    public string MyCall { get; set; } = "";
    public string DestinationHeader { get; set; } = "APALOC";
    public bool AutoAck { get; set; } = true;
    public bool AcceptOtherSsid { get; set; } = true;
    public int MaxHistory { get; set; } = 5000;
    public TimeSpan AckTimeout { get; set; } = TimeSpan.FromSeconds(60);
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromSeconds(20);
    public int MaxRetries { get; set; } = 3;

    /// <summary>发送一行 TNC2 文本。返回是否成功交给链路。</summary>
    public Func<string, AprsChannel, CancellationToken, Task<bool>>? SendRawAsync { get; set; }

    public event EventHandler<ChatMessage>? MessageAdded;
    public event EventHandler<ChatMessage>? MessageUpdated;
    public event EventHandler<IncomingMessageEventArgs>? MessageReceived;
    public event EventHandler<string>? Log;

    public IReadOnlyList<ChatMessage> History
    {
        get { lock (_sync) return _history.ToArray(); }
    }

    /// <summary>发送一条 APRS 消息。</summary>
    public async Task<ChatMessage> SendMessageAsync(
        string addressee, string text, AprsChannel channel = AprsChannel.AprsIs,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(MyCall)) throw new InvalidOperationException("未设置本机呼号");
        addressee = addressee.Trim().ToUpperInvariant();
        text = text.Trim();
        if (addressee.Length == 0) throw new ArgumentException("收件人为空", nameof(addressee));
        if (text.Length == 0) throw new ArgumentException("消息内容为空", nameof(text));
        if (text.Length > 67) throw new ArgumentException("APRS 消息最多 67 个字符", nameof(text));

        var id = NextMessageId();
        var line = BuildMessageLine(MyCall, DestinationHeader, addressee, text, id, noAck: false);
        var msg = new ChatMessage
        {
            Id = id,
            Peer = addressee,
            From = MyCall,
            To = addressee,
            Text = text,
            Time = DateTime.UtcNow,
            Direction = MessageDirection.Outgoing,
            Delivery = MessageDelivery.Pending,
            Channel = channel,
            RawLine = line
        };

        lock (_sync)
        {
            _pending[id] = msg;
            AddHistoryNoLock(msg);
        }
        MessageAdded?.Invoke(this, msg);

        var ok = SendRawAsync is not null && await SendRawAsync(line, channel, cancellationToken).ConfigureAwait(false);
        if (!ok)
        {
            msg.Delivery = MessageDelivery.Failed;
            MessageUpdated?.Invoke(this, msg);
        }
        return msg;
    }

    /// <summary>处理收到的报文（消息、ack、rej）。</summary>
    public void ProcessPacket(AprsPacket packet)
    {
        if (packet.Message is not { } m) return;

        if (m.Kind is AprsMessageKind.Ack or AprsMessageKind.Reject)
        {
            HandleAck(packet.Source, m);
            return;
        }

        // 只接收发给本机（或本机其他 SSID）的消息
        if (!IsForMe(m.Addressee))
        {
            // 遥测定义消息通常是发给被描述台站的，不进入私聊
            return;
        }

        var dedupeKey = $"{packet.Source}|{m.Id}|{m.Text}";
        lock (_sync)
        {
            if (m.Id is not null && _seen.TryGetValue(dedupeKey, out var seen) &&
                DateTime.UtcNow - seen < TimeSpan.FromMinutes(10))
                return;
            if (m.Id is not null) _seen[dedupeKey] = DateTime.UtcNow;
            if (_seen.Count > 2000)
            {
                foreach (var old in _seen.Where(kv => DateTime.UtcNow - kv.Value > TimeSpan.FromMinutes(10))
                             .Take(500).Select(kv => kv.Key).ToArray())
                    _seen.Remove(old);
            }
        }

        var msg = new ChatMessage
        {
            Id = m.Id ?? "",
            Peer = packet.Source,
            From = packet.Source,
            To = m.Addressee,
            Text = m.Text,
            Time = packet.ReceivedAt,
            Direction = MessageDirection.Incoming,
            Delivery = MessageDelivery.Received,
            Channel = packet.Channel,
            RawLine = packet.RawLine,
            IsGroup = m.Addressee.StartsWith("BLN", StringComparison.OrdinalIgnoreCase)
        };
        lock (_sync) AddHistoryNoLock(msg);

        MessageAdded?.Invoke(this, msg);
        MessageReceived?.Invoke(this, new IncomingMessageEventArgs
        {
            Message = msg,
            RequiresAck = m.RequiresAck && m.Id is not null,
            AckId = m.RequiresAck ? m.Id : null
        });

        if (AutoAck && m.RequiresAck && m.Id is not null && SendRawAsync is not null)
        {
            _ = SendAckAsync(packet.Source, m.Id, packet.Channel);
        }
    }

    public async Task SendAckAsync(string toCall, string id, AprsChannel channel)
    {
        if (string.IsNullOrWhiteSpace(MyCall)) return;
        var addressee = toCall.PadRight(9)[..9];
        var line = $"{MyCall}>{DestinationHeader}::{addressee}:ack{id}";
        try
        {
            if (SendRawAsync is not null)
                await SendRawAsync(line, channel, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log?.Invoke(this, $"发送 ACK 失败: {ex.Message}");
        }
    }

    /// <summary>构造标准 APRS 消息行。</summary>
    public static string BuildMessageLine(string from, string destHeader, string addressee, string text, string id, bool noAck)
    {
        var to = addressee.Length >= 9 ? addressee[..9] : addressee.PadRight(9);
        var suffix = noAck ? id + "_" : id;
        return $"{from}>{destHeader}::{to}:{text}{{{suffix}";
    }

    private bool IsForMe(string addressee)
    {
        if (string.Equals(addressee, MyCall, StringComparison.OrdinalIgnoreCase)) return true;
        if (!AcceptOtherSsid) return false;
        var mine = MyCall.Split('-')[0];
        var theirs = addressee.Split('-')[0];
        return string.Equals(mine, theirs, StringComparison.OrdinalIgnoreCase);
    }

    private void HandleAck(string from, AprsMessageInfo m)
    {
        var id = m.AckId?.Trim();
        if (string.IsNullOrEmpty(id)) return;

        ChatMessage? msg;
        lock (_sync)
        {
            if (!_pending.Remove(id, out msg)) return;
            msg.Delivery = m.Kind == AprsMessageKind.Ack ? MessageDelivery.Acked : MessageDelivery.Rejected;
        }
        Log?.Invoke(this, $"{from} {(m.Kind == AprsMessageKind.Ack ? "确认" : "拒绝")}消息 {id}");
        MessageUpdated?.Invoke(this, msg);
    }

    private void RetryTick()
    {
        if (SendRawAsync is null) return;
        List<ChatMessage> resend = new();
        List<ChatMessage> failed = new();
        var now = DateTime.UtcNow;
        lock (_sync)
        {
            foreach (var kv in _pending.ToArray())
            {
                var msg = kv.Value;
                if (now - msg.Time < RetryInterval) continue;
                if (msg.Retries >= MaxRetries || now - msg.Time > AckTimeout)
                {
                    _pending.Remove(kv.Key);
                    msg.Delivery = MessageDelivery.Failed;
                    failed.Add(msg);
                }
                else
                {
                    msg.Retries++;
                    msg.Time = now;
                    resend.Add(msg);
                }
            }
        }

        foreach (var msg in resend)
        {
            MessageUpdated?.Invoke(this, msg);
            _ = SendRawAsync(msg.RawLine ?? "", msg.Channel, CancellationToken.None)
                .ContinueWith(t =>
                {
                    if (t.IsFaulted) Log?.Invoke(this, $"重发失败: {t.Exception?.GetBaseException().Message}");
                }, TaskScheduler.Default);
        }
        foreach (var msg in failed) MessageUpdated?.Invoke(this, msg);
    }

    private void AddHistoryNoLock(ChatMessage msg)
    {
        _history.Add(msg);
        if (_history.Count > MaxHistory)
            _history.RemoveRange(0, _history.Count - MaxHistory);
    }

    private string NextMessageId()
    {
        // 1-5 位大写字母数字，循环使用
        for (var attempt = 0; attempt < 100000; attempt++)
        {
            var n = Interlocked.Increment(ref _nextId);
            var id = ToBase36(n % 60_466_176); // 36^5
            if (!_pending.ContainsKey(id)) return id;
        }
        return Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
    }

    private static string ToBase36(int value)
    {
        const string alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        if (value == 0) return "0";
        Span<char> buf = stackalloc char[8];
        var i = buf.Length;
        while (value > 0 && i > 0)
        {
            buf[--i] = alphabet[value % 36];
            value /= 36;
        }
        return new string(buf[i..]);
    }

    public void LoadHistory(IEnumerable<ChatMessage> messages)
    {
        lock (_sync)
        {
            _history.Clear();
            foreach (var m in messages.OrderBy(m => m.Time)) AddHistoryNoLock(m);
        }
    }

    public void Dispose() => _retryTimer.Dispose();
}
