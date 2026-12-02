using System.Globalization;
using System.Text.RegularExpressions;

namespace Islet.Core.Notes;

public sealed record Note(string Text, DateTimeOffset Created, DateTimeOffset? RemindAt = null, bool Reminded = false);

// Notes typed into the island, newest first. A note with a time in it ("in 10m", "at 5pm") becomes a reminder.
public sealed class NoteBook
{
    public const int MaxNotes = 50;

    private readonly List<Note> _notes = [];

    public IReadOnlyList<Note> Notes => _notes;

    public Note? Add(string input, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;
        var (text, at) = ReminderParser.Parse(input, now);
        var note = new Note(text, now, at);
        _notes.Insert(0, note);
        if (_notes.Count > MaxNotes)
            _notes.RemoveAt(_notes.Count - 1);
        return note;
    }

    public void Remove(int index)
    {
        if ((uint)index < (uint)_notes.Count)
            _notes.RemoveAt(index);
    }

    public void Restore(IEnumerable<Note> notes)
    {
        _notes.Clear();
        _notes.AddRange(notes.Take(MaxNotes));
    }

    // Reminders that have come due since the last call; each one fires once.
    public IReadOnlyList<Note> TakeDue(DateTimeOffset now)
    {
        var due = new List<Note>();
        for (var i = 0; i < _notes.Count; i++)
        {
            if (_notes[i] is { RemindAt: { } at, Reminded: false } note && at <= now)
            {
                _notes[i] = note with { Reminded = true };
                due.Add(note);
            }
        }
        return due;
    }

    public DateTimeOffset? NextReminder => _notes.Where(n => !n.Reminded && n.RemindAt is not null).Min(n => n.RemindAt);
}

public static partial class ReminderParser
{
    public static (string Text, DateTimeOffset? At) Parse(string input, DateTimeOffset now)
    {
        var text = input.Trim();
        if (Relative().Match(text) is { Success: true } rel)
        {
            var span = TimeSpan.Zero;
            foreach (Capture part in rel.Groups["part"].Captures)
            {
                var m = Part().Match(part.Value);
                var amount = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
                span += char.ToLowerInvariant(m.Groups["unit"].Value[0]) switch
                {
                    'h' => TimeSpan.FromHours(amount),
                    'd' => TimeSpan.FromDays(amount),
                    's' => TimeSpan.FromSeconds(amount),
                    _ => TimeSpan.FromMinutes(amount),
                };
            }
            if (span > TimeSpan.Zero)
                return (Rest(text, rel), now + span);
        }

        if (Absolute().Match(text) is { Success: true } abs)
        {
            var hour = int.Parse(abs.Groups["h"].Value, CultureInfo.InvariantCulture);
            var minute = abs.Groups["m"].Success ? int.Parse(abs.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
            var meridiem = abs.Groups["ampm"].Value.ToLowerInvariant();
            if (meridiem == "pm" && hour < 12)
                hour += 12;
            else if (meridiem == "am" && hour == 12)
                hour = 0;
            var explicitTime = meridiem.Length > 0 || abs.Groups["m"].Success || abs.Index + abs.Length == text.Length;
            if (explicitTime && hour < 24 && minute < 60)
            {
                var day = abs.Groups["tomorrow"].Success ? now.Date.AddDays(1) : now.Date;
                var at = new DateTimeOffset(day.Year, day.Month, day.Day, hour, minute, 0, now.Offset);
                // "at 5" in the afternoon means 5 pm, not 5 am tomorrow.
                if (at <= now && meridiem.Length == 0 && hour < 12 && at.AddHours(12) > now && !abs.Groups["tomorrow"].Success)
                    at = at.AddHours(12);
                else if (at <= now && !abs.Groups["tomorrow"].Success)
                    at = at.AddDays(1);
                return (Rest(text, abs), at);
            }
        }
        return (text, null);
    }

    private static string Rest(string text, Match match)
    {
        var rest = (text[..match.Index] + " " + text[(match.Index + match.Length)..]).Trim();
        rest = Spaces().Replace(rest, " ").Trim(' ', ',', '-', ':');
        return rest.Length > 0 ? rest : UiText.Get("Notes_Reminder", "Reminder");
    }

    [GeneratedRegex(@"\bin\s+(?<part>\d+\s*(?:h|hr|hrs|hours?|m|min|mins|minutes?|s|sec|secs|seconds?|d|days?)(?=\d|\b)\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    [GeneratedRegex(@"(?<n>\d+)\s*(?<unit>[a-z]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Part();

    [GeneratedRegex(@"(?:\b(?<tomorrow>tomorrow)\s+)?\bat\s+(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ampm>am|pm)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Absolute();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}
