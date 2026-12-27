using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SermonPrompter.App;
using SermonPrompter.Core;
using static SermonPrompter.Tests.Samples;

namespace SermonPrompter.Tests;

/// <summary>One UI thread shared by every UI test, as WPF allows only one Application per process.</summary>
public sealed class UiThread
{
    private readonly Dispatcher _dispatcher;

    public UiThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/SermonPrompter;component/Theme.xaml", UriKind.Relative) });
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.Result;
    }

    public void Run(Action action) => _dispatcher.Invoke(action);

    public static void Wait(int milliseconds = 60)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background,
            (s, _) => { ((DispatcherTimer)s!).Stop(); frame.Continue = false; }, Dispatcher.CurrentDispatcher);
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}

[CollectionDefinition("UI")]
public sealed class UiCollection : ICollectionFixture<UiThread>;

[Collection("UI")]
public sealed class UiTests(UiThread ui) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sermon-ui").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private AppPaths Paths => new(Path.Combine(_folder, "Sermons"), Path.Combine(_folder, "settings.json"));

    private static T Named<T>(FrameworkElement root, string name) => (T)root.FindName(name);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void Shoot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SERMON_SHOTS") is not { Length: > 0 } folder) return;
        UiThread.Wait(100);
        var root = (FrameworkElement)window.Content;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }

    private static SermonDocument Sermon()
    {
        var doc = MarkdownReader.Read("""
            # Amazing Grace

            Good morning. Today we look at **grace**, which is *never* <u>earned</u> and ==always given==.

            [SLIDE: John 3:16]

            > For God so loved the world, that he gave his only begotten Son.

            Three things to <mark class="green">notice</mark>, <mark class="pink">remember</mark> and <mark class="blue">share</mark>:

            1. Grace comes first
            2. Grace costs us nothing
                - but it cost him everything
            3. Grace changes us

            Now look up [Slide 4] at the picture on the screen.

            ## The story

            """);
        for (int i = 0; i < 60; i++)
            doc.Blocks.Add(Para($"Paragraph {i}. " + string.Concat(Enumerable.Repeat("The grace of God reaches people where they are. ", 4))));
        return doc.Normalize();
    }

    [Fact]
    public void EditorRoundTripLosesNothing() => ui.Run(() =>
    {
        for (int seed = 0; seed < 400; seed++)
        {
            var original = Random(seed);
            string expected = Describe(original);
            Assert.True(expected == Describe(FlowConverter.FromFlow(FlowConverter.ToFlow(original))), $"seed {seed}\n{expected}");
        }
    });

    [Fact]
    public void EditingAutosavesFindsAndInsertsSlides() => ui.Run(() =>
    {
        string source = Path.Combine(_folder, "Grace.md");
        File.WriteAllText(source, MarkdownWriter.Write(Sermon()));
        var window = new MainWindow(Paths) { ShowActivated = false };
        window.Show();
        window.OpenAtStartup(source);
        UiThread.Wait();
        string saved = Path.Combine(Paths.Sermons, "Grace.md");
        Assert.Equal(File.ReadAllText(source), File.ReadAllText(saved));

        var editor = Named<RichTextBox>(window, "Editor");
        Shoot(window, "editor");

        // The word is split by formatting, so this checks searching across pieces.
        var match = window.Find("is never earned and", editor.Document.ContentStart);
        Assert.Equal("is never earned and", match?.Text);

        editor.CaretPosition = match!.End;
        window.InsertDocument(MarkdownReader.Read("**pasted**"));
        editor.CaretPosition = editor.Document.ContentStart;
        Click(Descendants<Button>(window).First(b => b.Content is "＋ Slide"));
        editor.CaretPosition.InsertTextInRun("Psalm 23");
        UiThread.Wait(2400);
        string text = File.ReadAllText(saved);
        Assert.Contains("[SLIDE: Psalm 23]\n", text);
        Assert.Contains("**pasted**", text);
        Assert.Equal(File.ReadAllText(source), File.ReadAllText(saved + ".bak"));

        while (editor.CanUndo) editor.Undo();
        Assert.Equal(File.ReadAllText(source), MarkdownWriter.Write(FlowConverter.FromFlow(editor.Document)));

        // Importing the same file again must not replace the edited copy.
        window.OpenPath(source);
        Assert.True(File.Exists(Path.Combine(Paths.Sermons, "Grace (2).md")));
        window.Close();
    });

    [Theory]
    [InlineData("Second", false, "First\n\n[SLIDE: ]\n\nSecond para\n\n1. one\n2. two\n    - deep\n3. three\n")]
    [InlineData("Second", true, "First\n\n[SLIDE: Second]\n\nSecond para\n\n1. one\n2. two\n    - deep\n3. three\n")]
    [InlineData("one", true, "First\n\nSecond para\n\n[SLIDE: one]\n\n1. one\n2. two\n    - deep\n3. three\n")]
    [InlineData("deep", true, "First\n\nSecond para\n\n1. one\n\n[SLIDE: deep]\n\n2. two\n    - deep\n3. three\n")]
    public void SlideGoesAboveAndTakesItsNameFromTheSelection(string at, bool select, string expected) => ui.Run(() =>
    {
        const string original = "First\n\nSecond para\n\n1. one\n2. two\n    - deep\n3. three\n";
        string source = Path.Combine(_folder, "Slides.md");
        File.WriteAllText(source, original);
        var window = new MainWindow(Paths) { ShowActivated = false };
        window.Show();
        window.OpenAtStartup(source);
        UiThread.Wait();
        var editor = Named<RichTextBox>(window, "Editor");
        var match = window.Find(at, editor.Document.ContentStart)!;
        if (select) editor.Selection.Select(match.Start, match.End); else editor.CaretPosition = match.End;
        Click(Descendants<Button>(window).First(b => b.Content is "＋ Slide"));
        Assert.Equal(expected, MarkdownWriter.Write(FlowConverter.FromFlow(editor.Document)));
        Assert.Equal("]", editor.CaretPosition.GetTextInRun(LogicalDirection.Forward));
        while (editor.CanUndo) editor.Undo();
        Assert.Equal(original, MarkdownWriter.Write(FlowConverter.FromFlow(editor.Document)));
        window.Close();
    });

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static ReadingWindow Open(SermonDocument doc, AppSettings settings, SermonState state)
    {
        var window = new ReadingWindow(doc, settings, state, () => { }) { ShowActivated = false };
        window.Show();
        UiThread.Wait(150);
        return window;
    }

    [Fact]
    public void ReadingMovesKeepsPlaceAndRemembers() => ui.Run(() =>
    {
        var doc = Sermon();
        var settings = new AppSettings();
        var state = new SermonState { TargetMinutes = 30 };
        var window = Open(doc, settings, state);
        var scroller = Named<ScrollViewer>(window, "Scroller");
        Assert.Equal(0, window.Offset);
        var guide = Named<System.Windows.Shapes.Rectangle>(window, "Guide");
        double line = settings.FontSize * settings.LineSpacing;
        Assert.Equal(3 * line, guide.ActualHeight, 0);
        Assert.Equal(Named<StackPanel>(window, "Content1").Margin.Top - line, guide.Margin.Top, 0);
        Assert.Empty(Descendants<TextBox>(scroller));
        Assert.Empty(Descendants<RichTextBox>(scroller));

        var right = new Point(scroller.ActualWidth - 20, 300);
        window.Tap(right);
        window.Tap(new Point(20, 300));
        UiThread.Wait(450);
        Assert.Equal(0, window.Offset);
        Assert.Equal(Visibility.Collapsed, Named<Border>(window, "Controls").Visibility);
        window.MovePage(1);
        UiThread.Wait(450);
        Assert.Equal(scroller.ViewportHeight * 0.8, window.Offset, 0);

        // Down arrow moves two lines.
        double beforeArrow = window.Offset;
        window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Down) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        UiThread.Wait(450);
        Assert.Equal(beforeArrow + 2 * settings.FontSize * settings.LineSpacing, window.Offset, 0);

        // Dragging with a mouse, or a touchscreen acting as one, follows the pointer and isn't a tap.
        double beforeDrag = window.Offset;
        window.PressStarted(-1, new Point(right.X, 500));
        for (int y = 490; y >= 300; y -= 10) window.MouseDragged(new Point(right.X, y));
        window.PressEnded(-1, new Point(right.X, 300));
        UiThread.Wait(450);
        Assert.Equal(beforeDrag + 200, window.Offset, 0);
        for (int i = 0; i < 6; i++) window.MovePage(1);
        UiThread.Wait(450);

        // Bigger text and narrower columns move everything, but not the reader's place.
        var before = window.Anchor;
        double fraction = window.Fraction;
        window.Tap(new Point(scroller.ActualWidth / 2, 300));
        Assert.Equal(Visibility.Visible, Named<Border>(window, "Controls").Visibility);
        foreach (string label in new[] { "A+", "A+", "A+", "A−" }) { Click(Descendants<Button>(window).First(b => b.Content is string s && s == label)); UiThread.Wait(80); }
        Assert.Equal(40, settings.FontSize);
        Assert.Equal(before.Block, window.Anchor.Block);
        Assert.Equal(before.Fraction, window.Anchor.Fraction, 1);
        Assert.Equal(fraction, window.Fraction, 2);

        // A tap while the controls are open closes them without turning the page.
        double offset = window.Offset;
        window.Tap(right);
        UiThread.Wait(350);
        Assert.Equal(offset, window.Offset);
        window.Close();

        var again = Open(doc, settings, state);
        Assert.Equal(Visibility.Visible, Named<Grid>(again, "ResumePrompt").Visibility);
        Assert.Equal(before.Block, again.Anchor.Block);
        Shoot(again, "resume");
        for (int i = 0; i < 80; i++) again.MovePage(1);
        UiThread.Wait(450);
        Assert.Equal(1, again.Fraction, 2);
        again.Close();
    });

    [Fact]
    public void ReadingControlsFreeShow() => ui.Run(() =>
    {
        var plain = Open(Sermon(), new AppSettings(), new SermonState());
        Assert.Equal(Visibility.Collapsed, Named<DockPanel>(plain, "SlideBar").Visibility);
        plain.Close();

        using var server = new FakeFreeShow();
        var state = new SermonState { TargetMinutes = 30, Timer = new SermonTimer { Accumulated = TimeSpan.FromMinutes(5) } };
        var window = Open(Sermon(), new AppSettings { FreeShowAddress = server.Address }, state);
        Named<Grid>(window, "ResumePrompt").Visibility = Visibility.Collapsed;
        var next = Named<Button>(window, "NextSlide");
        var text = Named<TextBlock>(window, "SlideText");
        UiThread.Wait(600);
        Assert.StartsWith("Slide 1", text.Text);

        double offset = window.Offset;
        Click(next);
        Assert.False(next.IsEnabled);
        UiThread.Wait(700);
        Assert.True(next.IsEnabled);
        Assert.Equal("Slide 2  ·  that saved a wretch", text.Text);
        Click(Named<Button>(window, "BackSlide"));
        UiThread.Wait(700);
        Assert.StartsWith("Slide 1", text.Text);
        Assert.Equal(offset, window.Offset);
        Shoot(window, "freeshow");

        server.Locked = true;
        Click(next);
        UiThread.Wait(1300);
        Assert.EndsWith("(didn't change)", text.Text);

        // Someone at the other computer moves the slides.
        server.Index = 2;
        UiThread.Wait(2600);
        Assert.Equal("Slide 3", text.Text);

        server.DropMoves = true;
        Click(next);
        UiThread.Wait(500);
        Assert.Contains("before pressing again", text.Text);
        Assert.True(next.IsEnabled);
        Assert.Equal(4, server.Moves);
        window.Close();
        UiThread.Wait(300);
    });

    [Fact]
    public void FreeShowSetupTestsAndSaves() => ui.Run(() =>
    {
        using var server = new FakeFreeShow();
        var settings = new AppSettings();
        var window = new FreeShowWindow(settings) { ShowActivated = false };
        window.Show();
        var result = Named<TextBlock>(window, "Result");
        Click(Named<Button>(window, "TestButton"));
        Assert.StartsWith("Enter a computer", result.Text);
        Named<TextBox>(window, "AddressBox").Text = server.Address;
        Click(Named<Button>(window, "TestButton"));
        UiThread.Wait(700);
        Assert.StartsWith("Connected. Now showing: Slide 1", result.Text);
        Shoot(window, "freeshow-setup");
        window.Close();
        Assert.Equal("", settings.FreeShowAddress);
    });

    [Fact]
    public void EveryThemeRenders() => ui.Run(() =>
    {
        var custom = new ReadingTheme("Mine", "#1B2A3A", "#D8E6C8");
        foreach (var theme in ReadingTheme.Presets.Append(custom))
        {
            var settings = new AppSettings { Theme = theme, FontSize = 30, CustomThemes = [custom] };
            // 60% of the time gone, near the start: well behind.
            var state = new SermonState { TargetMinutes = 30, Timer = new SermonTimer { Accumulated = TimeSpan.FromMinutes(18) } };
            var window = Open(Sermon(), settings, state);
            Named<Grid>(window, "ResumePrompt").Visibility = Visibility.Collapsed;
            Assert.Contains("behind", Named<TextBlock>(window, "PaceText").Text);
            if (theme == custom)
            {
                window.ToggleControls();
                Click(Descendants<Button>(window).First(b => b.Content is "Colours & text"));
            }
            if (theme != custom) window.MovePage(1);
            UiThread.Wait(400);
            Shoot(window, "theme-" + theme.Name.Replace(' ', '-'));
            window.Close();
        }
    });
}
