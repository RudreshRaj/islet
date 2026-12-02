using Islet.App.Services;
using Islet.App.Settings;
using Islet.Core.Audio;
using Islet.Core.Island;
using Islet.Core.Notes;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    // While typing, the panel stays open even if the pointer wanders off, until the keyboard goes quiet.
    private static readonly TimeSpan TypingIdle = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CaretBlink = TimeSpan.FromMilliseconds(530);
    private static readonly string NotesFile = Path.Combine(SettingsStore.Folder, "notes.json");
    private const int MaxNoteLength = 200;

    private readonly NoteBook _notes = new();
    private string? _noteDraft;
    private bool _inputHovered;

    private void StartNote() => Change(() =>
    {
        _noteDraft ??= "";
        _openedByKeyboard = false;
        _island.Pin(IslandPanel.Notes, Now);
        _pinDeadline = _pointerInside ? null : Now + TypingIdle;
    });

    private bool OnNoteKey(HookedKey key)
    {
        switch (key)
        {
            case HookedKey.Escape:
                EndNote();
                return true;
            case HookedKey.Enter:
                if (_notes.Add(_noteDraft!, DateTimeOffset.Now) is not null)
                    SaveNotes();
                EndNote();
                return true;
            case HookedKey.Backspace:
                if (_noteDraft!.Length > 0)
                    Change(() => _noteDraft = _noteDraft[..^1]);
                KeepTyping();
                return true;
            default:
                return false;
        }
    }

    private void OnNoteChar(char c)
    {
        if (_noteDraft!.Length < MaxNoteLength)
            Change(() => _noteDraft += c);
        KeepTyping();
    }

    private void KeepTyping()
    {
        if (!_pointerInside)
            _pinDeadline = Now + TypingIdle;
    }

    private void EndNote() => Change(() =>
    {
        _noteDraft = null;
        if (!_pointerInside)
            _pinDeadline = Now + TimeSpan.FromSeconds(1.5);
    });

    private void RemoveNote(int index)
    {
        Change(() => _notes.Remove(index));
        SaveNotes();
    }

    private void CheckReminders()
    {
        var due = _notes.TakeDue(DateTimeOffset.Now);
        if (due.Count == 0)
            return;
        SaveNotes();
        System.Media.SystemSounds.Asterisk.Play();
        foreach (var note in due)
            OwnToast.Show(Strings.Notes_ReminderToast, note.Text);
        Change(() => _island.ShowHud(HudState.Timer(Loc.F(Strings.Notes_ReminderHud, due[^1].Text)), Now, TimeSpan.FromSeconds(6)));
    }

    private void SaveNotes() => WriteJson(NotesFile, _notes.Notes);

    private void LoadNotes()
    {
        if (ReadJson<List<Note>>(NotesFile) is { } notes)
            _notes.Restore(notes);
    }
}
