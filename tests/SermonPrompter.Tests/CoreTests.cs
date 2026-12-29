using SermonPrompter.Core;
using static SermonPrompter.Tests.Samples;

namespace SermonPrompter.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sermon-tests").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Theory]
    [InlineData(0.45, 18, 30.0, PaceState.Behind)]
    [InlineData(0.60, 18, 30.0, PaceState.OnPace)]
    [InlineData(0.56, 18, 30.0, PaceState.OnPace)]
    [InlineData(0.80, 18, 30.0, PaceState.Ahead)]
    [InlineData(0.00, 1.9, 30.0, PaceState.TooEarly)]
    [InlineData(0.90, 40, 30.0, PaceState.Behind)]
    [InlineData(1.00, 40, 30.0, PaceState.OnPace)]
    [InlineData(0.50, 18, null, PaceState.NoTarget)]
    public void JudgesPace(double fraction, double elapsed, double? target, PaceState expected)
    {
        var pace = Pace.Evaluate(fraction, Min(elapsed), target is { } t ? Min(t) : null);
        Assert.Equal(expected, pace.State);
        Assert.InRange(pace.Expected, 0, 1);
    }

    [Fact]
    public void DescribesDrift()
    {
        Assert.Equal("5 min behind", Pace.Evaluate(0.45, Min(18.5), Min(30)).Label);
        Assert.Equal("6 min ahead", Pace.Evaluate(0.80, Min(18), Min(30)).Label);
    }

    [Fact]
    public void TimerPausesResumesAndSurvivesRestart()
    {
        var now = DateTimeOffset.UtcNow;
        var settings = new AppSettings();
        var timer = settings.For("a.md").Timer;
        timer.Start(now);
        timer.Pause(now + Min(3));
        Assert.Equal(Min(3), timer.Elapsed(now + Min(10)));
        timer.Start(now + Min(10));

        string path = Path.Combine(_folder, "settings.json");
        settings.Save(path);
        var restored = AppSettings.Load(path).For("A.MD").Timer;
        Assert.True(restored.IsRunning);
        Assert.Equal(Min(5), restored.Elapsed(now + Min(12)));
    }

    [Fact]
    public void CustomThemesPersistAndReplaceByName()
    {
        string path = Path.Combine(_folder, "settings.json");
        var settings = new AppSettings();
        settings.SaveTheme(new("Mine", "#112233", "#FFFFFF"));
        settings.SaveTheme(new("mine", "#445566", "#FFFFFF"));
        settings.Save(path);
        var loaded = AppSettings.Load(path);
        Assert.Equal("#445566", Assert.Single(loaded.CustomThemes).Background);
        Assert.Equal(loaded.Theme, loaded.CustomThemes[0]);
    }

    [Theory]
    [InlineData("{\"FreeShowAddress\":\"booth\"}", SlideApp.FreeShow)]
    [InlineData("{}", SlideApp.Off)]
    [InlineData("{\"FreeShowAddress\":\"booth\",\"Slides\":\"Off\"}", SlideApp.Off)]
    [InlineData("{\"FreeShowAddress\":\"booth\",\"Slides\":\"ChurchSlides\"}", SlideApp.ChurchSlides)]
    public void AnOldFreeShowSetupCarriesOver(string json, SlideApp expected)
    {
        string path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, json);
        AppSettings.Load(path).Save(path);
        Assert.Equal(expected, AppSettings.Load(path).Slides);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"Theme\":{\"Name\":\"x\",\"Background\":\"zzz\",\"Text\":\"#000000\"}}")]
    [InlineData("{\"Sermons\":null}")]
    public void DamagedSettingsFallBackToDefaults(string json)
    {
        string path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, json);
        Assert.Equal(36, AppSettings.Load(path).FontSize);
        Assert.True(File.Exists(path + ".damaged"));
    }

    [Fact]
    public void ContrastMatchesWcag()
    {
        Assert.Equal(21, Rgb.Contrast(new(0, 0, 0), new(255, 255, 255)), 3);
        Assert.True(new ReadingTheme("x", "#777777", "#888888").IsLowContrast);
    }

    [Fact]
    public void EveryPresetKeepsEverythingReadable()
    {
        foreach (var theme in ReadingTheme.Presets)
        {
            var palette = new AccentPalette(theme);
            var background = Rgb.Parse(theme.Background);
            Assert.False(theme.IsLowContrast, theme.Name);
            Assert.True(Rgb.Contrast(palette.GuideBand, Rgb.Parse(theme.Text)) >= 7, theme.Name);
            Assert.True(Rgb.Contrast(palette.SlideBackground, palette.SlideText) >= 4.5, theme.Name);
            foreach (var accent in new[] { palette.SlideBackground, palette.Guide, palette.PaceNeutral, palette.PaceBehind, palette.PaceAhead })
                Assert.True(Rgb.Contrast(accent, background) >= 3, $"{theme.Name} {accent}");
            foreach (var color in Enum.GetValues<HighlightColor>().Skip(1))
                Assert.True(Rgb.Contrast(palette.Highlight(color), palette.TextOn(palette.Highlight(color))) >= 4.5, $"{theme.Name} {color}");
        }
        Assert.True(new AccentPalette(ReadingTheme.Presets[1]).IsLight);
        Assert.False(new AccentPalette(ReadingTheme.Presets[4]).IsLight);
    }

    [Fact]
    public void LayoutCountsWordsNotHeight()
    {
        // The 500-high middle block has no words, like a slide bar.
        var layout = new ReadingLayout([(0, 100, 50), (110, 500, 0), (620, 100, 50)]);
        Assert.Equal(0, layout.FractionAt(0));
        Assert.Equal(0.25, layout.FractionAt(50), 3);
        Assert.Equal(0.5, layout.FractionAt(300), 3);
        Assert.Equal(1, layout.FractionAt(720), 3);
        Assert.Equal(670, layout.PositionOf(layout.AnchorAt(670)), 3);
    }

    [Fact]
    public void PositionIsFoundAgainAfterEdits()
    {
        var doc = new SermonDocument();
        doc.Blocks.AddRange([Para("one"), Para("two"), Para("three")]);
        var state = new SermonState();
        state.Remember(doc, new(2, 0.5));
        doc.Blocks.Insert(0, Para("new opening"));
        Assert.Equal(new ReadingAnchor(3, 0.5), state.Locate(doc));
    }

    [Fact]
    public void ImportNeverOverwritesAndSavingKeepsBackup()
    {
        var store = new SermonStore(_folder);
        string first = store.UniquePath("Grace: part 1");
        SermonStore.WriteSafely(first, "old", backup: true);
        SermonStore.WriteSafely(first, "new", backup: true);
        Assert.Equal("new", File.ReadAllText(first));
        Assert.Equal("old", File.ReadAllText(first + ".bak"));
        Assert.EndsWith("(2).md", store.UniquePath("Grace: part 1"));
        Assert.False(File.Exists(first + ".tmp"));
    }
}
