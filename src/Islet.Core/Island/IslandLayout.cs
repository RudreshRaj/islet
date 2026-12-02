using Islet.Core.Geometry;

namespace Islet.Core.Island;

public enum IslandPanel
{
    Media,
    Clipboard,
    Shelf,
    Controls,
    Stats,
    Agents,
    Today,
    Notifications,
    Notes,
    Call,
    Chat,

    // The focus timer's own view, opened from the Today tab's timer card; it has no tab of its own.
    Focus,
}

public enum HitKind
{
    Media,
    Tab,
    ClipRow,
    ClipPin,
    ShelfTile,
    ShelfCopyAll,
    ShelfClear,
    Tile,
    AgentRow,
    TimerButton,
    NotificationRow,
    NotificationsClear,
    AgentAllow,
    AgentDeny,
    NoteInput,
    NoteRow,
    NoteDone,
    CallButton,
    AskOption,
    AskNext,
    AskTerminal,
    ShelfShare,
    ShelfRemove,
    TimerCard,
    FocusBack,
    FocusRing,
    FocusStep,
    FocusChip,
    FocusControl,
    FocusTask,
}

public readonly record struct IslandHit(HitKind Kind, int Index = 0, MediaHit Media = default, IslandPanel Panel = IslandPanel.Media);

public static class IslandLayout
{
    public const float CanvasWidth = 460f;
    public const float CanvasHeight = 330f;
    public const float TopMargin = 6f;

    public const float RowHeight = 38f;
    public const int ShelfColumns = 5;

    private const float Padding = 18f;
    private const float ArtworkSize = 60f;
    private const float ButtonSize = 32f;
    private const float ListTop = 46f;
    private const float TabSize = 26f;

    private static readonly MediaAction[] Buttons = [MediaAction.Previous, MediaAction.PlayPause, MediaAction.Next];
    private static readonly IslandPanel[] Panels = [IslandPanel.Media, IslandPanel.Notifications, IslandPanel.Today, IslandPanel.Notes, IslandPanel.Clipboard, IslandPanel.Shelf, IslandPanel.Controls, IslandPanel.Stats, IslandPanel.Agents, IslandPanel.Call];
    private static readonly IslandPanel[] PanelsWithChat = [IslandPanel.Media, IslandPanel.Chat, .. Panels[1..]];

    // The tab row keeps the width of ten tabs; an extra tab makes them all slightly smaller instead of reaching the title.
    private const float TabStep = TabSize + 3f;
    private const float TabRowWidth = 10 * TabStep;
    private const int TileColumns = 4;
    private const int TileCount = 12;

    public readonly record struct Shape(float Width, float Height, float CornerRadius);

    public static Shape For(IslandMode mode, IslandPanel panel = IslandPanel.Media) => mode switch
    {
        IslandMode.Compact => new(280f, 34f, 17f),
        IslandMode.Expanded => panel switch
        {
            IslandPanel.Clipboard => new(420f, 318f, 30f),
            IslandPanel.Shelf => new(420f, 236f, 30f),
            IslandPanel.Controls => new(420f, 322f, 30f),
            IslandPanel.Stats => new(420f, 232f, 30f),
            IslandPanel.Agents => new(420f, 252f, 30f),
            IslandPanel.Today => new(420f, 196f, 30f),
            IslandPanel.Notifications => new(420f, 296f, 30f),
            IslandPanel.Notes => new(420f, 250f, 30f),
            IslandPanel.Call => new(420f, 236f, 30f),
            IslandPanel.Chat => new(420f, 296f, 30f),
            IslandPanel.Focus => new(420f, 290f, 30f),
            _ => new(420f, 156f, 34f),
        },
        IslandMode.Hud => new(300f, 40f, 20f),
        IslandMode.Slim => new(120f, 20f, 10f),
        IslandMode.Tucked => new(160f, 0f, 0f),
        _ => new(200f, 32f, 16f),
    };

    public static RectF IslandRect(float width, float height) =>
        new((CanvasWidth - width) / 2f, TopMargin, width, Math.Max(0f, height));

    // While tucked away the island is invisible; this strip along the screen edge brings it back on hover.
    public static RectF RevealZone => new((CanvasWidth - 240f) / 2f, 0f, 240f, TopMargin + 1f);

    // The Chat tab is only there while a stream chat is set up.
    public static IReadOnlyList<IslandPanel> Tabs(bool chat) => chat ? PanelsWithChat : Panels;

    // Tabs sit in the top-right corner of every expanded panel.
    public static RectF Tab(RectF island, IslandPanel panel, bool chat = false)
    {
        var tabs = chat ? PanelsWithChat : Panels;
        var index = Array.IndexOf(tabs, panel);
        var step = TabRowWidth / tabs.Length;
        var size = Math.Min(TabSize, step - 3f);
        var x = island.Right - Padding - (tabs.Length - index) * step + 3f;
        return new RectF(x, island.Y + 12f + (TabSize - size) / 2f, size, size);
    }

    // Chat panel: one row per message (author over text), newest at the bottom, and a status line.
    public const float ChatRowHeight = 36f;

    public static int ChatRows(RectF island) => Math.Max(1, (int)((island.Height - ListTop - 34f) / ChatRowHeight));

    public static RectF ChatRow(RectF island, int visibleIndex) =>
        new(island.X + 12f, island.Y + ListTop + visibleIndex * ChatRowHeight, island.Width - 24f, ChatRowHeight - 2f);

    public static RectF ChatStatus(RectF island) => new(island.X + Padding, island.Bottom - 30f, island.Width - 2 * Padding, 20f);

    // Two by two cards under the panel title: CPU, GPU, memory, network.
    public static RectF StatCard(RectF island, int index)
    {
        const float gap = 10f;
        var width = (island.Width - 2 * Padding - gap) / 2f;
        var top = island.Y + 52f;
        var height = (island.Bottom - Padding - top - gap) / 2f;
        return new RectF(island.X + Padding + (index % 2) * (width + gap), top + (index / 2) * (height + gap), width, height);
    }

    // Notifications panel: two-line rows with the app icon, and a footer with the count and "Clear all".
    public const float NotificationRowHeight = 58f;

    public static int NotificationRows(RectF island) => Math.Max(1, (int)((island.Height - ListTop - 44f) / NotificationRowHeight));

    public static RectF NotificationRow(RectF island, int visibleIndex) =>
        new(island.X + 12f, island.Y + ListTop + visibleIndex * NotificationRowHeight, island.Width - 24f, NotificationRowHeight - 4f);

    public static RectF NotificationsClear(RectF island) => new(island.CenterX + 24f, island.Bottom - 38f, 84f, 26f);

    // Notes panel: an input line, then one row per note with a "done" circle on the left.
    public static RectF NoteInput(RectF island) => new(island.X + 12f, island.Y + ListTop, island.Width - 24f, 34f);

    public static int NoteRows(RectF island) => Math.Max(0, (int)((island.Height - ListTop - 40f - 10f) / RowHeight));

    public static RectF NoteRow(RectF island, int visibleIndex) =>
        new(island.X + 12f, island.Y + ListTop + 40f + visibleIndex * RowHeight, island.Width - 24f, RowHeight - 4f);

    public static RectF NoteDone(RectF row) => new(row.X + 8f, row.CenterY - 9f, 18f, 18f);

    // Allow / Deny on an agent row whose permission request is waiting on the island.
    public static RectF AgentButton(RectF row, bool deny)
    {
        const float w = 58f;
        var x = deny ? row.Right - 6f - w : row.Right - 6f - 2 * w - 6f;
        return new RectF(x, row.CenterY - 12f, w, 24f);
    }

    // Agents panel while a question waits on the island: the question, its options as a two-column grid, and a footer
    // with the progress, "Next" (multi-select) and "Terminal" (answer in the terminal instead).
    public static RectF AskQuestion(RectF island) => new(island.X + Padding, island.Y + 50f, island.Width - 2 * Padding, 40f);

    public static RectF AskOption(RectF island, int index, int count)
    {
        const float gap = 8f;
        var top = island.Y + 102f;
        var bottom = island.Bottom - 50f;
        var rows = (count + 1) / 2;
        var height = Math.Min(48f, (bottom - top - gap * (rows - 1)) / rows);
        var width = (island.Width - 2 * Padding - gap) / 2f;
        var column = index % 2;
        var row = index / 2;
        // A lone last option spans both columns.
        if (index == count - 1 && count % 2 == 1)
            return new RectF(island.X + Padding, top + row * (height + gap), island.Width - 2 * Padding, height);
        return new RectF(island.X + Padding + column * (width + gap), top + row * (height + gap), width, height);
    }

    public static RectF AskButton(RectF island, bool terminal)
    {
        const float w = 84f;
        var x = terminal ? island.Right - Padding - w : island.Right - Padding - 2 * w - 8f;
        return new RectF(x, island.Bottom - 38f, w, 26f);
    }

    public static IslandHit? AskHitTest(RectF island, int optionCount, bool multiSelect, float x, float y)
    {
        for (var i = 0; i < optionCount; i++)
        {
            if (AskOption(island, i, optionCount).Contains(x, y))
                return new IslandHit(HitKind.AskOption, i);
        }
        if (AskButton(island, terminal: true).Contains(x, y))
            return new IslandHit(HitKind.AskTerminal);
        if (multiSelect && AskButton(island, terminal: false).Contains(x, y))
            return new IslandHit(HitKind.AskNext);
        return null;
    }

    // Right-click on a shelf tile turns it into two small buttons: Share and Remove.
    public static RectF ShelfMenuButton(RectF tile, bool remove) =>
        new(tile.X + 7f, tile.Y + (remove ? 44f : 14f), tile.Width - 14f, 26f);

    public static IslandHit? ShelfMenuHitTest(RectF island, int tileIndex, float x, float y)
    {
        var tile = ShelfTile(island, tileIndex);
        if (ShelfMenuButton(tile, remove: false).Contains(x, y))
            return new IslandHit(HitKind.ShelfShare, tileIndex);
        if (ShelfMenuButton(tile, remove: true).Contains(x, y))
            return new IslandHit(HitKind.ShelfRemove, tileIndex);
        return null;
    }

    // Today panel: clock and weather on the left, the focus timer card on the right.
    public static RectF TimerCard(RectF island) => new(island.X + 206f, island.Y + 52f, island.Width - 206f - Padding, island.Height - 52f - Padding);

    public static RectF TimerButton(RectF island, int index)
    {
        var card = TimerCard(island);
        var width = (card.Width - 16f - 8f) / 3f;
        return new RectF(card.X + 8f + index * (width + 4f), card.Bottom - 8f - 28f, width, 28f);
    }

    // Focus view: back chevron and title, a big ring on the left with -/+ steppers under it, and on the right the task
    // line, preset chips and today's stats; four controls along the bottom.
    public static RectF FocusBack(RectF island) => new(island.X + 12f, island.Y + 12f, 26f, 26f);

    public static RectF FocusRing(RectF island) => new(island.X + Padding + 8f, island.Y + 56f, 148f, 148f);

    // 0 = minus, 1 = plus.
    public static RectF FocusStep(RectF island, int index)
    {
        var ring = FocusRing(island);
        return new RectF(index == 0 ? ring.X - 4f : ring.Right - 22f, ring.Bottom - 22f, 26f, 26f);
    }

    private static float FocusColumn(RectF island) => FocusRing(island).Right + 22f;

    public static RectF FocusTask(RectF island) => new(FocusColumn(island), island.Y + 54f, island.Right - Padding - FocusColumn(island), 32f);

    public const int FocusChips = 4;

    public static RectF FocusChip(RectF island, int index)
    {
        const float gap = 6f;
        var task = FocusTask(island);
        var width = (task.Width - gap * (FocusChips - 1)) / FocusChips;
        return new RectF(task.X + index * (width + gap), task.Bottom + 10f, width, 26f);
    }

    public static RectF FocusStats(RectF island)
    {
        var chip = FocusChip(island, 0);
        var top = chip.Bottom + 10f;
        return new RectF(chip.X, top, FocusTask(island).Width, FocusControl(island, 0).Y - 12f - top);
    }

    public const int FocusControls = 4;

    // 0 = start / pause / resume, 1 = +5 min, 2 = skip, 3 = reset.
    public static RectF FocusControl(RectF island, int index)
    {
        const float gap = 8f;
        var width = (island.Width - 2 * Padding - gap * (FocusControls - 1)) / FocusControls;
        // The primary button is wider than the others.
        var primary = width + 30f;
        var rest = (island.Width - 2 * Padding - gap * (FocusControls - 1) - primary) / (FocusControls - 1);
        var x = island.X + Padding + (index == 0 ? 0f : primary + gap + (index - 1) * (rest + gap));
        return new RectF(x, island.Bottom - Padding - 30f, index == 0 ? primary : rest, 30f);
    }

    public static IslandHit? FocusHitTest(RectF island, float x, float y)
    {
        if (FocusBack(island).Inflate(4f).Contains(x, y))
            return new IslandHit(HitKind.FocusBack);
        for (var i = 0; i < 2; i++)
        {
            if (FocusStep(island, i).Inflate(3f).Contains(x, y))
                return new IslandHit(HitKind.FocusStep, i);
        }
        for (var i = 0; i < FocusControls; i++)
        {
            if (FocusControl(island, i).Contains(x, y))
                return new IslandHit(HitKind.FocusControl, i);
        }
        for (var i = 0; i < FocusChips; i++)
        {
            if (FocusChip(island, i).Contains(x, y))
                return new IslandHit(HitKind.FocusChip, i);
        }
        if (FocusTask(island).Contains(x, y))
            return new IslandHit(HitKind.FocusTask);
        var ring = FocusRing(island);
        var dx = x - ring.CenterX;
        var dy = y - ring.CenterY;
        if (dx * dx + dy * dy <= ring.Width * ring.Width / 4f)
            return new IslandHit(HitKind.FocusRing);
        return null;
    }

    public static RectF Artwork(RectF island) => new(island.X + Padding, island.Y + Padding, ArtworkSize, ArtworkSize);

    public static RectF TitleArea(RectF island)
    {
        // Below the tab row, so the title gets the full width beside the artwork.
        var art = Artwork(island);
        return new(art.Right + 14f, art.Y + 22f, island.Right - Padding - art.Right - 14f, 22f);
    }

    public static RectF ArtistArea(RectF island)
    {
        var art = Artwork(island);
        var title = TitleArea(island);
        return new(title.X, title.Bottom + 1f, island.Right - Padding - art.Right - 14f, 18f);
    }

    // The seek bar sits between the elapsed and remaining time labels.
    public static RectF ProgressBar(RectF island)
    {
        const float labelWidth = 44f;
        var y = Artwork(island).Bottom + 16f;
        return new(island.X + Padding + labelWidth, y, island.Width - 2 * (Padding + labelWidth), 4f);
    }

    public static RectF ButtonRect(RectF island, MediaAction action)
    {
        const float gap = 22f;
        var y = island.Bottom - ButtonSize - 10f;
        var x = action switch
        {
            MediaAction.Previous => island.CenterX - ButtonSize * 1.5f - gap,
            MediaAction.Next => island.CenterX + ButtonSize / 2f + gap,
            _ => island.CenterX - ButtonSize / 2f,
        };
        return new RectF(x, y, ButtonSize, ButtonSize);
    }

    public static int VisibleRows(RectF island) => Math.Max(0, (int)((island.Height - ListTop - 12f) / RowHeight));

    public static RectF ClipRow(RectF island, int visibleIndex) =>
        new(island.X + 12f, island.Y + ListTop + visibleIndex * RowHeight, island.Width - 24f, RowHeight - 4f);

    public static RectF ClipPin(RectF row) => new(row.Right - 34f, row.Y + (row.Height - 26f) / 2f, 26f, 26f);

    public static RectF ShelfTile(RectF island, int index)
    {
        var width = (island.Width - 24f) / ShelfColumns;
        var column = index % ShelfColumns;
        var row = index / ShelfColumns;
        return new RectF(island.X + 12f + column * width, island.Y + ListTop + row * 88f, width, 84f);
    }

    public static RectF ShelfButton(RectF island, bool clear)
    {
        const float w = 86f;
        var x = clear ? island.Right - Padding - w : island.Right - Padding - 2 * w - 8f;
        return new RectF(x, island.Bottom - 38f, w, 26f);
    }

    public static RectF TileRect(RectF island, int index)
    {
        var width = (island.Width - 24f) / TileColumns;
        return new RectF(island.X + 12f + index % TileColumns * width + 4f, island.Y + ListTop + index / TileColumns * 82f, width - 8f, 74f);
    }

    // Call panel: camera preview on the left (4:3), microphone and speaker details on the right, two buttons below them.
    public static RectF CallPreview(RectF island) => new(island.X + Padding, island.Y + 50f, 216f, 162f);

    public static RectF CallDetails(RectF island)
    {
        var preview = CallPreview(island);
        return new RectF(preview.Right + 16f, preview.Y, island.Right - Padding - preview.Right - 16f, preview.Height);
    }

    // 0 = mute microphone, 1 = camera preview on/off.
    public static RectF CallButton(RectF island, int index)
    {
        var details = CallDetails(island);
        var width = (details.Width - 8f) / 2f;
        return new RectF(details.X + index * (width + 8f), details.Bottom - 32f, width, 32f);
    }

    public static int ShelfCapacity(RectF island) => ShelfColumns * Math.Max(1, (int)((island.Height - ListTop - 44f) / 88f));

    public static IslandHit? HitTest(RectF island, IslandPanel panel, float x, float y, bool canSeek, int itemCount, int scroll, bool chat = false)
    {
        foreach (var tab in Tabs(chat))
        {
            if (Tab(island, tab, chat).Inflate(chat ? 1f : 3f).Contains(x, y))
                return new IslandHit(HitKind.Tab, Panel: tab);
        }

        switch (panel)
        {
            case IslandPanel.Media:
                return HitTestMedia(island, x, y, canSeek) is { } media ? new IslandHit(HitKind.Media, Media: media) : null;

            case IslandPanel.Controls:
                for (var i = 0; i < TileCount; i++)
                {
                    if (TileRect(island, i).Contains(x, y))
                        return new IslandHit(HitKind.Tile, i);
                }
                return null;

            case IslandPanel.Notifications:
                if (itemCount > 0 && NotificationsClear(island).Inflate(2f).Contains(x, y))
                    return new IslandHit(HitKind.NotificationsClear);
                for (var row = 0; row < NotificationRows(island); row++)
                {
                    var index = scroll + row;
                    if (index >= itemCount)
                        break;
                    if (NotificationRow(island, row).Contains(x, y))
                        return new IslandHit(HitKind.NotificationRow, index);
                }
                return null;

            case IslandPanel.Chat:
                return null;

            case IslandPanel.Call:
                for (var i = 0; i < 2; i++)
                {
                    if (CallButton(island, i).Contains(x, y))
                        return new IslandHit(HitKind.CallButton, i);
                }
                return null;

            case IslandPanel.Today:
                for (var i = 0; i < 3; i++)
                {
                    if (TimerButton(island, i).Contains(x, y))
                        return new IslandHit(HitKind.TimerButton, i);
                }
                return TimerCard(island).Contains(x, y) ? new IslandHit(HitKind.TimerCard) : null;

            case IslandPanel.Focus:
                return FocusHitTest(island, x, y);

            case IslandPanel.Agents:
                for (var row = 0; row < Math.Min(itemCount, VisibleRows(island)); row++)
                {
                    var rect = ClipRow(island, row);
                    if (!rect.Contains(x, y))
                        continue;
                    if (AgentButton(rect, deny: false).Contains(x, y))
                        return new IslandHit(HitKind.AgentAllow, row);
                    if (AgentButton(rect, deny: true).Contains(x, y))
                        return new IslandHit(HitKind.AgentDeny, row);
                    return new IslandHit(HitKind.AgentRow, row);
                }
                return null;

            case IslandPanel.Notes:
                if (NoteInput(island).Contains(x, y))
                    return new IslandHit(HitKind.NoteInput);
                for (var row = 0; row < NoteRows(island); row++)
                {
                    var index = scroll + row;
                    if (index >= itemCount)
                        break;
                    var rect = NoteRow(island, row);
                    if (rect.Contains(x, y))
                        return new IslandHit(NoteDone(rect).Inflate(5f).Contains(x, y) ? HitKind.NoteDone : HitKind.NoteRow, index);
                }
                return null;

            case IslandPanel.Clipboard:
                for (var row = 0; row < VisibleRows(island); row++)
                {
                    var index = scroll + row;
                    if (index >= itemCount)
                        break;
                    var rect = ClipRow(island, row);
                    if (!rect.Contains(x, y))
                        continue;
                    return new IslandHit(ClipPin(rect).Inflate(4f).Contains(x, y) ? HitKind.ClipPin : HitKind.ClipRow, index);
                }
                return null;

            default:
                if (itemCount > 0 && ShelfButton(island, clear: true).Contains(x, y))
                    return new IslandHit(HitKind.ShelfClear);
                if (itemCount > 0 && ShelfButton(island, clear: false).Contains(x, y))
                    return new IslandHit(HitKind.ShelfCopyAll);
                for (var i = 0; i < Math.Min(itemCount, ShelfCapacity(island)); i++)
                {
                    if (ShelfTile(island, i).Contains(x, y))
                        return new IslandHit(HitKind.ShelfTile, i);
                }
                return null;
        }
    }

    public static MediaHit? HitTestMedia(RectF island, float x, float y, bool canSeek)
    {
        foreach (var action in Buttons)
        {
            if (ButtonRect(island, action).Inflate(6f).Contains(x, y))
                return new MediaHit(action);
        }

        var bar = ProgressBar(island);
        if (canSeek && new RectF(bar.X, bar.Y - 8f, bar.Width, bar.Height + 16f).Contains(x, y))
            return new MediaHit(MediaAction.Seek, Math.Clamp((x - bar.X) / bar.Width, 0f, 1f));

        return null;
    }
}
