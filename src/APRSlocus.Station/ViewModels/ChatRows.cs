using APRSlocus.Core.Messaging;
using APRSlocus.Core.Stations;
using APRSlocusStation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace APRSlocusStation.ViewModels;

public sealed class ChatMessageRow : ObservableObject
{
    private MessageDelivery _delivery;
    private string _deliveryText = "";

    public ChatMessageRow(ChatMessage message)
    {
        Message = message;
        _delivery = message.Delivery;
        UpdateDeliveryText();
    }

    public ChatMessage Message { get; }

    public string Id => Message.Id;
    public string Peer => Message.Peer;
    public string From => Message.From;
    public string To => Message.To;
    public string Text => Message.Text;
    public bool IsMine => Message.Direction == MessageDirection.Outgoing;
    public bool IsSystem => Message.Direction == MessageDirection.System;
    public MessageDelivery Delivery => _delivery;
    public string DeliveryText => _deliveryText;
    public string TimeText => Message.Time.ToLocalTime().ToString("HH:mm:ss");
    public string DayText => Message.Time.ToLocalTime().ToString("MM-dd");
    public bool HasId => !string.IsNullOrEmpty(Message.Id);

    public void Refresh()
    {
        if (_delivery != Message.Delivery)
        {
            _delivery = Message.Delivery;
            OnPropertyChanged(nameof(Delivery));
            UpdateDeliveryText();
        }
    }

    public void RefreshLanguage()
    {
        UpdateDeliveryText();
        OnPropertyChanged(string.Empty);
    }

    private void UpdateDeliveryText()
    {
        _deliveryText = Loc.T(_delivery switch
        {
            MessageDelivery.Pending => "发送中…",
            MessageDelivery.Acked => "✓ 已送达",
            MessageDelivery.Failed => "未确认",
            MessageDelivery.Rejected => "被拒绝",
            _ => ""
        });
        OnPropertyChanged(nameof(DeliveryText));
    }
}

public sealed class ChatThreadRow : ObservableObject
{
    private string _lastText = "";
    private string _timeText = "";
    private int _unread;
    private bool _online;
    private string _statusText = "";
    private ChatMessage? _lastMessage;
    private Station? _station;

    public ChatThreadRow(string peer)
    {
        Peer = peer.ToUpperInvariant();
        Initials = Peer.Length <= 2 ? Peer : Peer[..2];
    }

    public string Peer { get; }
    public string Initials { get; }
    public string LastText { get => _lastText; private set => SetProperty(ref _lastText, value); }
    public string TimeText { get => _timeText; private set => SetProperty(ref _timeText, value); }
    public int Unread { get => _unread; set { if (SetProperty(ref _unread, value)) OnPropertyChanged(nameof(HasUnread)); } }
    public bool HasUnread => Unread > 0;
    public bool Online { get => _online; private set => SetProperty(ref _online, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public DateTime LastTime { get; private set; }

    public void Update(ChatMessage m)
    {
        _lastMessage = m;
        UpdateLastText();
        LastTime = m.Time;
        TimeText = m.Time.ToLocalTime().ToString("HH:mm");
    }

    public void UpdateStation(Station? station)
    {
        _station = station;
        RefreshLanguage();
    }

    public void RefreshLanguage()
    {
        UpdateLastText();
        Online = _station?.IsOnline ?? false;
        StatusText = _station is null ? Loc.T("无位置") :
            _station.IsOnline
                ? $"{Loc.T(_station.TypeGroupLabel)} · {Loc.T(_station.LastSeenText)}"
                : Loc.T("离线");
        OnPropertyChanged(string.Empty);
    }

    private void UpdateLastText()
    {
        if (_lastMessage is null) return;
        LastText = _lastMessage.Direction == MessageDirection.Outgoing
            ? (Loc.IsEnglish ? "Me: " : "我: ") + _lastMessage.Text
            : _lastMessage.Text;
    }

    public override string ToString() => Peer;
}
