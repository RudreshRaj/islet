using Islet.Core.Audio;
using Islet.Core.Media;
using Islet.Core.Rules;

namespace Islet.Core.Island;

public sealed class IslandController
{
    public static readonly TimeSpan HudDuration = TimeSpan.FromMilliseconds(1500);
    public static readonly TimeSpan CollapseDelay = TimeSpan.FromMilliseconds(250);

    private Spring _width;
    private Spring _height;
    private Spring _radius;
    private Spring _expansion = new(0f, 300f, 32f);
    private TimeSpan? _lastUpdate;
    private TimeSpan? _hudUntil;
    private TimeSpan? _hoverUntil;
    private bool _hovered;
    private bool _occluded;
    private bool _slim;
    private bool _pinned;
    private bool _autoHide;
    private bool _agentActive;
    private bool _timerActive;
    private bool _recording;
    private bool _inCall;
    private bool _chatTab;
    private bool _chatLive;

    public IslandController()
    {
        var shape = IslandLayout.For(IslandMode.Idle);
        _width = new Spring(shape.Width);
        _height = new Spring(shape.Height);
        _radius = new Spring(shape.CornerRadius);
    }

    public IslandMode Mode { get; private set; } = IslandMode.Idle;
    public MediaInfo? Media { get; private set; }
    public HudState? Hud { get; private set; }
    public PrivacyState Privacy { get; private set; }
    public IslandPanel Panel { get; private set; }
    public bool IsPinned => _pinned;
    public bool AgentActive => _agentActive;
    public bool TimerActive => _timerActive;
    public bool Recording => _recording;
    public bool ChatTab => _chatTab;
    public bool ChatLive => _chatLive;

    public float Width => Math.Max(0f, _width.Value);
    public float Height => Math.Max(0f, _height.Value);
    public float CornerRadius => Math.Max(0f, Math.Min(_radius.Value, Height / 2f));
    public float Expansion => _expansion.Value;

    // Content that moves on its own (equaliser, progress bar) needs redraws even when the shape is at rest.
    public TimeSpan? LiveFrameInterval => Mode switch
    {
        IslandMode.Compact when Media is { IsPlaying: true } || _agentActive => TimeSpan.FromMilliseconds(33),
        IslandMode.Compact when _timerActive || _recording => TimeSpan.FromMilliseconds(250),
        IslandMode.Expanded when Panel == IslandPanel.Call => TimeSpan.FromMilliseconds(33),
        IslandMode.Expanded when Panel == IslandPanel.Controls && _recording => TimeSpan.FromMilliseconds(500),
        IslandMode.Expanded when Panel == IslandPanel.Today => TimeSpan.FromMilliseconds(500),
        IslandMode.Expanded when Panel == IslandPanel.Focus => TimeSpan.FromMilliseconds(100),
        IslandMode.Expanded when Media is { IsPlaying: true, Timeline.IsKnown: true } => TimeSpan.FromMilliseconds(100),
        _ => null,
    };

    public bool IsAnimating =>
        !_width.IsSettled || !_height.IsSettled || !_radius.IsSettled || !_expansion.IsSettled;

    public void SetHovered(bool hovered, TimeSpan now)
    {
        if (hovered)
        {
            _hovered = true;
            _hoverUntil = null;
        }
        else if (_hovered)
        {
            _hovered = false;
            _hoverUntil = now + CollapseDelay;
        }
        Resolve(now);
    }

    public void SetMedia(MediaInfo? media, TimeSpan now)
    {
        Media = media is { HasContent: true } ? media : null;
        Resolve(now);
    }

    public void ShowHud(HudState hud, TimeSpan now, TimeSpan? duration = null)
    {
        Hud = hud;
        _hudUntil = now + (duration ?? HudDuration);
        Resolve(now);
    }

    public void SetPrivacy(PrivacyState privacy) => Privacy = privacy;

    public void ShowPanel(IslandPanel panel, TimeSpan now)
    {
        Panel = panel;
        ApplyShape();
        Resolve(now);
    }

    // A pinned panel stays open without the pointer over it (opened by hotkey or by dragging files in).
    public void Pin(IslandPanel panel, TimeSpan now)
    {
        _pinned = true;
        ShowPanel(panel, now);
    }

    public void Unpin(TimeSpan now)
    {
        _pinned = false;
        Resolve(now);
    }

    // Slim keeps the island out of the way for a specific app: a small bar that still shows HUDs.
    public void SetSlim(bool slim, TimeSpan now)
    {
        _slim = slim;
        Resolve(now);
    }

    // Auto-hide keeps the island tucked into the top edge, live activities included; hover and HUDs bring it out.
    public void SetAutoHide(bool autoHide, TimeSpan now)
    {
        _autoHide = autoHide;
        Resolve(now);
    }

    // A coding agent at work keeps the island out as a compact live activity, like playing media does.
    public void SetAgentActive(bool active, TimeSpan now)
    {
        _agentActive = active;
        Resolve(now);
    }

    public void SetTimerActive(bool active, TimeSpan now)
    {
        _timerActive = active;
        if (Mode != IslandMode.Expanded && !_pinned)
            Panel = DefaultPanel;
        Resolve(now);
    }

    // A recording stays out as a compact live activity even when the island is set to stay hidden: it shows that the
    // screen is being captured (the island itself is excluded from the video). Hovering opens Controls, where Stop is.
    public void SetRecording(bool recording, TimeSpan now)
    {
        _recording = recording;
        if (Mode != IslandMode.Expanded && !_pinned)
            Panel = DefaultPanel;
        Resolve(now);
    }

    // While the microphone or camera is in use the island opens on the Call panel instead of Media.
    public void SetInCall(bool inCall)
    {
        _inCall = inCall;
        if (Mode != IslandMode.Expanded && !_pinned)
            Panel = DefaultPanel;
    }

    // tab: a stream chat is set up, so the Chat tab exists. live: connected, so the chat keeps the island out like media.
    public void SetChat(bool tab, bool live, TimeSpan now)
    {
        _chatTab = tab;
        _chatLive = tab && live;
        if ((!tab && Panel == IslandPanel.Chat) || (Mode != IslandMode.Expanded && !_pinned))
        {
            Panel = DefaultPanel;
            ApplyShape();
        }
        Resolve(now);
    }

    private IslandPanel DefaultPanel => _recording ? IslandPanel.Controls : _inCall ? IslandPanel.Call : _chatLive ? IslandPanel.Chat
        : _timerActive && Media is not { IsPlaying: true } ? IslandPanel.Focus
        : IslandPanel.Media;

    public void SetOccluded(bool occluded, TimeSpan now)
    {
        _occluded = occluded;
        Resolve(now);
    }

    public TimeSpan? NextDeadline()
    {
        if (_hudUntil is { } h && _hoverUntil is { } v)
            return h < v ? h : v;
        return _hudUntil ?? _hoverUntil;
    }

    public bool Update(TimeSpan now)
    {
        var dt = _lastUpdate is { } last ? (float)Math.Clamp((now - last).TotalSeconds, 0d, 0.05d) : 0f;
        _lastUpdate = now;
        Resolve(now);

        _width.Step(dt);
        _height.Step(dt);
        _radius.Step(dt);
        _expansion.Step(dt);
        return IsAnimating;
    }

    private void Resolve(TimeSpan now)
    {
        if (_hudUntil is { } hudUntil && now >= hudUntil)
        {
            _hudUntil = null;
            Hud = null;
        }

        if (_hoverUntil is { } hoverUntil && now >= hoverUntil)
            _hoverUntil = null;

        var expandedByHover = _hovered || _hoverUntil is not null || _pinned;

        var mode = _occluded ? IslandMode.Hidden
            : Hud is not null ? IslandMode.Hud
            : _slim ? IslandMode.Slim
            : expandedByHover ? IslandMode.Expanded
            : _recording ? IslandMode.Compact
            : _autoHide ? IslandMode.Tucked
            : Media is { IsPlaying: true } || _agentActive || _timerActive || _chatLive ? IslandMode.Compact
            : IslandMode.Idle;

        if (mode == Mode)
            return;

        if (Mode == IslandMode.Expanded && mode != IslandMode.Expanded)
            Panel = DefaultPanel;
        Mode = mode;
        if (mode == IslandMode.Hidden)
            return;
        ApplyShape();
    }

    private void ApplyShape()
    {
        if (Mode == IslandMode.Hidden)
            return;
        var shape = IslandLayout.For(Mode, Panel);
        _width.Target = shape.Width;
        _height.Target = shape.Height;
        _radius.Target = shape.CornerRadius;
        _expansion.Target = Mode == IslandMode.Expanded ? 1f : 0f;
    }
}
