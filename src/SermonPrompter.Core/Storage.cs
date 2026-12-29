using System.Text;
using System.Text.Json;

namespace SermonPrompter.Core;

public sealed class SermonStore(string folder)
{
    public string Folder { get; } = folder;

    public string UniquePath(string title)
    {
        Directory.CreateDirectory(Folder);
        foreach (char c in Path.GetInvalidFileNameChars()) title = title.Replace(c, ' ');
        title = title.Trim().TrimEnd('.');
        if (title.Length == 0) title = "Untitled";
        string path = Path.Combine(Folder, title + ".md");
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(Folder, $"{title} ({n}).md");
        return path;
    }

    public bool Contains(string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes to a temporary file first, so a crash or power cut can't leave a half-written sermon.</summary>
    public static void WriteSafely(string path, string content, bool backup)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            stream.Write(new UTF8Encoding(false).GetBytes(content));
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(path)) File.Replace(temp, path, backup ? path + ".bak" : null, ignoreMetadataErrors: true);
        else File.Move(temp, path);
    }

    /// <summary>Loads a sermon or import. Notes list anything a Word import had to leave out.</summary>
    public static (SermonDocument Document, IReadOnlyList<string> Notes) Load(string path)
    {
        if (Path.GetExtension(path).Equals(".docx", StringComparison.OrdinalIgnoreCase)) return DocxImporter.Import(path);
        string text = File.ReadAllText(path);
        bool plain = Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);
        return (plain ? MarkdownReader.ReadPlainText(text) : MarkdownReader.Read(text), []);
    }
}

public sealed class SermonState
{
    public int? TargetMinutes { get; set; }
    public int Block { get; set; }
    public double Fraction { get; set; }
    /// <summary>Start of the block being read, used to find it again after edits.</summary>
    public string BlockText { get; set; } = "";
    public SermonTimer Timer { get; set; } = new();

    public bool HasProgress => Block > 0 || Fraction > 0.01 || Timer.IsStarted;

    public void Remember(SermonDocument document, ReadingAnchor anchor)
    {
        Block = anchor.Block;
        Fraction = anchor.Fraction;
        BlockText = anchor.Block < document.Blocks.Count ? Snippet(document.Blocks[anchor.Block]) : "";
    }

    public ReadingAnchor Locate(SermonDocument document)
    {
        var blocks = document.Blocks;
        int best = Enumerable.Range(0, blocks.Count).Where(i => Snippet(blocks[i]) == BlockText)
            .OrderBy(i => Math.Abs(i - Block)).DefaultIfEmpty(Block).First();
        return new(Math.Clamp(best, 0, Math.Max(0, blocks.Count - 1)), Fraction);
    }

    private static string Snippet(Block block) => block.Text.Length <= 60 ? block.Text : block.Text[..60];
}

public sealed class AppSettings
{
    public string? LastPath { get; set; }
    public string Font { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 36;
    public double LineSpacing { get; set; } = 1.4;
    public double MarginPercent { get; set; } = 10;
    public bool ShowGuide { get; set; } = true;
    /// <summary>-1 (dimmest) to 1 (brightest); 0 is unchanged.</summary>
    public double Brightness { get; set; }
    public ReadingTheme Theme { get; set; } = ReadingTheme.Presets[1];
    public List<ReadingTheme> CustomThemes { get; set; } = [];
    /// <summary>Which app the slide cards control. Null only in settings from before there was a choice.</summary>
    public SlideApp? Slides { get; set; }
    public string FreeShowAddress { get; set; } = "";
    public string FreeShowPassword { get; set; } = "";
    public string ChurchSlidesAddress { get; set; } = "";
    public string ChurchSlidesPassword { get; set; } = "";
    public Dictionary<string, SermonState> Sermons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public SermonState For(string path)
    {
        if (!Sermons.TryGetValue(path, out var state)) Sermons[path] = state = new SermonState();
        return state;
    }

    public void SaveTheme(ReadingTheme theme)
    {
        CustomThemes.RemoveAll(t => t.Name.Equals(theme.Name, StringComparison.OrdinalIgnoreCase));
        CustomThemes.Add(theme);
        Theme = theme;
    }

    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new();
            settings.Sermons = new(settings.Sermons, StringComparer.OrdinalIgnoreCase);
            foreach (var theme in settings.CustomThemes.Append(settings.Theme)) { Rgb.Parse(theme.Background); Rgb.Parse(theme.Text); }
            settings.FreeShowAddress ??= "";
            settings.FreeShowPassword ??= "";
            settings.ChurchSlidesAddress ??= "";
            settings.ChurchSlidesPassword ??= "";
            // Before there was a choice, an address meant FreeShow was in use.
            settings.Slides ??= settings.FreeShowAddress.Length > 0 ? SlideApp.FreeShow : SlideApp.Off;
            settings.FontSize = Math.Clamp(settings.FontSize, 16, 120);
            settings.LineSpacing = Math.Clamp(settings.LineSpacing, 1, 2.5);
            settings.MarginPercent = Math.Clamp(settings.MarginPercent, 2, 30);
            settings.Brightness = Math.Clamp(settings.Brightness, -1, 1);
            return settings;
        }
        catch (Exception e) when (e is JsonException or FormatException or IOException or UnauthorizedAccessException
            or NullReferenceException or ArgumentException)
        {
            // Damaged settings must never stop the app opening. Keep a copy and start fresh.
            try { File.Copy(path, path + ".damaged", overwrite: true); } catch (Exception) { }
            return new();
        }
    }

    public void Save(string path) => SermonStore.WriteSafely(path, JsonSerializer.Serialize(this, Options), backup: false);
}
