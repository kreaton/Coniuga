using System.Net;
using System.Text;

namespace Coniuga.DataExport;

public readonly record struct ParsedForm(string Value, string? Note, bool Negative);

/// <summary>
/// Splits one raw Wiktionary cell such as
///   "siamo, (truncated apocopic form) siam - (archaic or regional) semo"
///   "abbandona, non abbandonare"
/// into separate variants, each with an optional usage note.
/// </summary>
public static class FormParser
{
    public static List<ParsedForm> Parse(string raw)
    {
        var result = new List<ParsedForm>();
        var text = WebUtility.HtmlDecode(raw).Replace('\n', ' ').Trim();
        if (text.Length == 0 || text is "—" or "-" or "–")
            return result; // defective slot (e.g. impersonal verbs) or imperative s1

        foreach (var piece in SplitTopLevel(text))
        {
            var s = piece.Trim().TrimEnd('-', ' ').Trim();
            string? note = null;

            // Leading "(archaic) fusti" -> note "archaic"
            while (s.StartsWith('('))
            {
                var close = s.IndexOf(')');
                if (close < 0) break;
                var label = s[1..close].Trim();
                note = note is null ? label : $"{note}; {label}";
                s = s[(close + 1)..].Trim();
            }

            if (s.Length == 0 || s is "—" or "-") continue;
            var negative = s.StartsWith("non ", StringComparison.Ordinal);
            result.Add(new ParsedForm(s, note, negative));
        }
        return result;
    }

    // Splits on ", " and " - " but not inside parentheses
    // ("(archaic or regional, truncated apocopic form) sem" stays one piece).
    private static IEnumerable<string> SplitTopLevel(string text)
    {
        var sb = new StringBuilder();
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);

            if (depth == 0 && c == ',')
            {
                yield return sb.ToString(); sb.Clear(); continue;
            }
            if (depth == 0 && c == '-' && i > 0 && text[i - 1] == ' ' && (i + 1 == text.Length || text[i + 1] == ' '))
            {
                yield return sb.ToString(); sb.Clear(); continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    /// <summary>Normalises the free-text auxiliary cell to "avere", "essere", "avere|essere" or null.</summary>
    public static string? NormalizeAuxiliary(string raw)
    {
        var s = raw.ToLowerInvariant();
        var avere = s.Contains("avere") || s.Contains("avare") || s.Contains("evere") || s.Contains("avate");
        var essere = s.Contains("essere");
        return (avere, essere) switch
        {
            (true, true) => "avere|essere",
            (true, false) => "avere",
            (false, true) => "essere",
            _ => null,
        };
    }
}
