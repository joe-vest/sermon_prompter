using System.Text.RegularExpressions;

namespace SermonPrompter.Core;

/// <summary>Recognises reminders such as [SLIDE], [Slide 4] and [SLIDE: John 3:16].</summary>
public static partial class SlideTag
{
    [GeneratedRegex(@"\[\s*slide\b\s*[:\-–—]?\s*([^\[\]\n]*?)\s*\]", RegexOptions.IgnoreCase)]
    public static partial Regex Pattern();

    /// <summary>The tag's label if the whole block is one tag; otherwise null. The label may be empty.</summary>
    public static string? Standalone(Block block)
    {
        if (block.Runs.Count == 0 || block.Runs[0].Text.TrimStart() is not ['[', ..]) return null;
        return Standalone(block.Text);
    }

    public static string? Standalone(string text)
    {
        text = text.Trim();
        var match = Pattern().Match(text);
        return match.Success && match.Length == text.Length ? match.Groups[1].Value : null;
    }

    /// <summary>Makes a tag named after some text, tidied to fit on one line. Blank text gives a tag ready to fill in.</summary>
    public static string Create(string text)
    {
        text = ListMarker().Replace(text, "").Replace('[', ' ').Replace(']', ' ');
        return $"[SLIDE: {string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}]";
    }

    // Text selected from a list comes with its bullets or numbers.
    [GeneratedRegex(@"^(?:•|\d+\.)\t", RegexOptions.Multiline)]
    private static partial Regex ListMarker();

    public static string Display(string label) => label.Length == 0 ? "SLIDE" : $"SLIDE  ·  {label}";
}
