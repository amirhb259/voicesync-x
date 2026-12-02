using System.Text;

namespace VoiceSyncX.Update;

/// <summary>Turns the Markdown notes of a manifest into a few short bullets for the update overlay.</summary>
public static class ReleaseNotes
{
    public const string Fallback = "Fehlerbehebungen und Verbesserungen.";

    /// <summary>
    /// Returns up to <paramref name="max"/> bullets. Wrapped list items (indented continuation lines)
    /// are joined to their bullet; headings and Markdown emphasis are dropped.
    /// </summary>
    public static List<string> Summarize(string? notes, int max = 3)
    {
        var bullets = new List<StringBuilder>();
        if (!string.IsNullOrWhiteSpace(notes))
        {
            foreach (var raw in notes.Replace("\r", "").Split('\n'))
            {
                var trimmed = raw.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
                bool continuation = char.IsWhiteSpace(raw[0]) && !(trimmed.StartsWith("- ") || trimmed.StartsWith("* "));
                var text = Clean(trimmed);
                if (text.Length == 0) continue;
                if (continuation && bullets.Count > 0)
                {
                    bullets[^1].Append(' ').Append(text);
                    continue;
                }
                if (bullets.Count == max) break;
                bullets.Add(new StringBuilder(text));
            }
        }
        var result = bullets.Select(b => b.ToString()).ToList();
        return result.Count > 0 ? result : new List<string> { Fallback };
    }

    private static string Clean(string line) =>
        line.TrimStart('-', '*', ' ').Replace("**", "").Replace("`", "").Trim();
}
