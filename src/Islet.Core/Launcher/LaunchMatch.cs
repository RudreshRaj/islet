namespace Islet.Core.Launcher;

// How well a name matches what was typed: prefix > word start > initials > substring > letters in order. 0 = no match.
public static class LaunchMatch
{
    public const int Exact = 1200;
    public const int Prefix = 1000;
    public const int WordStart = 700;
    public const int Initials = 600;
    public const int Substring = 400;
    public const int Words = 350;
    public const int Fuzzy = 100;

    public static int Score(string query, string name)
    {
        query = query.Trim();
        if (query.Length == 0 || name.Length == 0)
            return 0;

        if (name.Equals(query, StringComparison.OrdinalIgnoreCase))
            return Exact;
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return Prefix - Math.Min(name.Length - query.Length, 100);

        var index = name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        while (index > 0)
        {
            if (IsWordStart(name, index))
                return WordStart - Math.Min(index, 100);
            index = name.IndexOf(query, index + 1, StringComparison.OrdinalIgnoreCase);
        }
        if (!query.Contains(' ') && InitialsOf(name).StartsWith(query, StringComparison.OrdinalIgnoreCase) && query.Length > 1)
            return Initials;
        if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
            return Substring;

        // "wifi" for "Wi-Fi settings", "onedrive" for "One Drive": compare without spaces and punctuation.
        var compactQuery = Compact(query);
        var compactName = Compact(name);
        if (compactQuery.Length > 1 && compactName.StartsWith(compactQuery, StringComparison.OrdinalIgnoreCase))
            return WordStart;
        if (compactQuery.Length > 1 && compactName.Contains(compactQuery, StringComparison.OrdinalIgnoreCase))
            return Substring;

        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1)
            return words.All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)) ? Words : 0;

        return Subsequence(query, name);
    }

    private static bool IsWordStart(string name, int index)
    {
        var previous = name[index - 1];
        var current = name[index];
        return !char.IsLetterOrDigit(previous) || (char.IsLower(previous) && char.IsUpper(current));
    }

    private static string Compact(string text) => new([.. text.Where(char.IsLetterOrDigit)]);

    private static string InitialsOf(string name)
    {
        var initials = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsLetterOrDigit(name[i]) && (i == 0 || IsWordStart(name, i)))
                initials.Append(name[i]);
        }
        return initials.ToString();
    }

    // Every typed letter appears in order; tighter runs score higher.
    private static int Subsequence(string query, string name)
    {
        var position = 0;
        var gaps = 0;
        var last = -1;
        foreach (var c in query)
        {
            var found = -1;
            for (var i = position; i < name.Length; i++)
            {
                if (char.ToLowerInvariant(name[i]) == char.ToLowerInvariant(c))
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
                return 0;
            if (last >= 0)
                gaps += found - last - 1;
            last = found;
            position = found + 1;
        }
        return Math.Max(1, Fuzzy - gaps * 5);
    }
}
