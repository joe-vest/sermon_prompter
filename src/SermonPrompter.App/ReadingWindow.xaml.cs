using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SermonPrompter.Core;
using Block = SermonPrompter.Core.Block;

namespace SermonPrompter.App;

/// <summary>Full-screen, read-only view. Its text is plain TextBlocks, so there is nothing to select or edit.</summary>
public partial class ReadingWindow : Window
{
    private const double GuideHeight = 0.3, PageStep = 0.8, ArrowLines = 2, GuideLines = 3, EdgeZone = 0.18;
    private const double TapDistance = 14;
    private static readonly TimeSpan TapTime = TimeSpan.FromMilliseconds(450), GlideGap = TimeSpan.FromMilliseconds(120);
    private static readonly string[] Fonts = ["Segoe UI", "Calibri", "Verdana", "Tahoma", "Arial", "Georgia", "Cambria", "Constantia", "Times New Roman"];

    private readonly SermonDocument _document;
    private readonly AppSettings _settings;
    private readonly SermonState _state;
    private readonly Action _save;
    private readonly List<(FrameworkElement Element, TextBlock[] Texts, double Scale, int Words)> _blocks = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _slidePoll = new();
    private readonly ISlideRemote? _remote;
    private readonly Dictionary<string, (byte[] File, ImageSource Image)> _pictures = [];
    private SlideState? _slide;
    private int _slideTurn;
    private bool _slideBusy;
    private ScreenAwake? _awake;
    private ReadingLayout? _layout;
    private ReadingAnchor _anchor;
    private bool _updatingControls, _editingText;
    private int _ticks;

    public ReadingWindow(SermonDocument document, AppSettings settings, SermonState state, Action save, ISlideRemote? remote = null)
    {
        (_document, _settings, _state, _save) = (document, settings, state, save);
        InitializeComponent();
        foreach (var block in document.Blocks) AddBlock(block);

        foreach (string font in Fonts.Where(f => System.Windows.Media.Fonts.SystemFontFamilies.Any(s => s.Source == f)))
            FontBox.Items.Add(new ComboBoxItem { Content = font, FontFamily = new FontFamily(font), Padding = new Thickness(8) });

        // A timer left running from an earlier service shouldn't count towards this one.
        if (state.Timer.Elapsed(DateTimeOffset.Now) > SermonTimer.StaleAfter) state.Timer.Reset();
        if (state.HasProgress)
        {
            _anchor = state.Locate(document);
            ResumePrompt.Visibility = Visibility.Visible;
        }

        _remote = remote ?? SlideRemote.Create(settings);
        if (_remote != null)
        {
            SlideBar.Visibility = Visibility.Visible;
            StatusPanel.Orientation = Orientation.Vertical;
            PaceText.Margin = new Thickness(0, 0, 0, 6);
            ShowSlideStatus($"Connecting to {settings.Slides}…");
            ShowCards();
            _slidePoll.Interval = _remote.PollInterval;
            _slidePoll.Tick += PollSlide;
        }

        ApplyTheme();
        ApplyText();
        ApplyBrightness();
        RefreshControls();

        _clock.Tick += (_, _) =>
        {
            UpdateStatus();
            if (++_ticks % 10 == 0) SaveProgress();
        };
        Loaded += (_, _) =>
        {
            WindowState = WindowState.Maximized;
            _awake = new ScreenAwake();
            _clock.Start();
            if (_remote != null) { _slidePoll.Start(); PollSlide(null, EventArgs.Empty); }
            if (_state.HasProgress) ResumeText.Text = DescribeProgress();
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            _slidePoll.Stop();
            _slideTurn++;
            _remote?.Dispose();
            _awake?.Dispose();
            StopAnimation();
            SaveProgress();
        };

        // Stops the whole window shifting when a drag reaches the end of the text.
        ManipulationBoundaryFeedback += (_, e) => e.Handled = true;
        Scroller.PreviewTouchDown += (_, e) => PressStarted(e.TouchDevice.Id, e.GetTouchPoint(Scroller).Position);
        Scroller.PreviewTouchUp += (_, e) => PressEnded(e.TouchDevice.Id, e.GetTouchPoint(Scroller).Position);
        // A mouse or pen can drag too. This also covers touchscreens that Windows reports as a mouse.
        Scroller.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (IsTouch(e)) return;
            PressStarted(MouseId, e.GetPosition(Scroller));
            Scroller.CaptureMouse();
        };
        Scroller.PreviewMouseMove += (_, e) => { if (!IsTouch(e)) MouseDragged(e.GetPosition(Scroller)); };
        Scroller.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (IsTouch(e)) return;
            PressEnded(MouseId, e.GetPosition(Scroller));
            Scroller.ReleaseMouseCapture();
        };
        Scroller.LostMouseCapture += (_, _) => _presses.Remove(MouseId);
        Scroller.PreviewMouseWheel += (_, _) => StopAnimation();
        PreviewKeyDown += OnKey;
    }

    // ---- Building the text ----

    private void AddBlock(Block block)
    {
        if (SlideTag.Standalone(block) is { } label)
        {
            var text = new TextBlock { Text = SlideTag.Display(label), FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.ForegroundProperty, "SlideText");
            var bar = new Border { Child = text, Padding = new Thickness(18, 6, 18, 8), CornerRadius = new CornerRadius(4) };
            bar.SetResourceReference(Border.BackgroundProperty, "SlideBackground");
            Add(bar, [text], 0.8, 0);
            return;
        }

        var body = new TextBlock { TextWrapping = TextWrapping.Wrap };
        foreach (var run in block.Runs) AddRun(body.Inlines, run);
        switch (block.Kind)
        {
            case BlockKind.Heading:
                body.FontWeight = FontWeights.Bold;
                Add(body, [body], block.Level switch { 1 => 1.4, 2 => 1.2, _ => 1.08 }, block.WordCount);
                break;
            case BlockKind.Quote:
                var edge = new Border { Child = body, BorderThickness = new Thickness(5, 0, 0, 0), Padding = new Thickness(20, 0, 0, 0) };
                edge.SetResourceReference(Border.BorderBrushProperty, "Guide");
                Add(edge, [body], 1, block.WordCount);
                break;
            case BlockKind.ListItem:
                var marker = new TextBlock { Text = block.Ordered ? $"{block.Number}." : "•", Margin = new Thickness(0, 0, 16, 0) };
                var row = new DockPanel { Tag = block.Level };
                DockPanel.SetDock(marker, Dock.Left);
                row.Children.Add(marker);
                row.Children.Add(body);
                Add(row, [body, marker], 1, block.WordCount);
                break;
            default:
                Add(body, [body], 1, block.WordCount);
                break;
        }
    }

    private void Add(FrameworkElement element, TextBlock[] texts, double scale, int words)
    {
        _blocks.Add((element, texts, scale, words));
        Content1.Children.Add(element);
    }

    private static void AddRun(InlineCollection inlines, TextRun run)
    {
        int position = 0;
        foreach (System.Text.RegularExpressions.Match tag in SlideTag.Pattern().Matches(run.Text))
        {
            AddText(inlines, run.Text[position..tag.Index], run.Format);
            var chip = new Run($"\u00A0{SlideTag.Display(tag.Groups[1].Value)}\u00A0") { FontWeight = FontWeights.Bold };
            chip.SetResourceReference(TextElement.BackgroundProperty, "SlideBackground");
            chip.SetResourceReference(TextElement.ForegroundProperty, "SlideText");
            inlines.Add(chip);
            position = tag.Index + tag.Length;
        }
        AddText(inlines, run.Text[position..], run.Format);
    }

    private static void AddText(InlineCollection inlines, string text, TextFormat format)
    {
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) inlines.Add(new LineBreak());
            if (lines[i].Length == 0) continue;
            var run = new Run(lines[i]);
            if (format.Bold) run.FontWeight = FontWeights.Bold;
            if (format.Italic) run.FontStyle = FontStyles.Italic;
            if (format.Underline) run.TextDecorations = TextDecorations.Underline;
            if (format.Highlight != HighlightColor.None)
            {
                run.SetResourceReference(TextElement.BackgroundProperty, $"{format.Highlight}Highlight");
                run.SetResourceReference(TextElement.ForegroundProperty, $"{format.Highlight}HighlightText");
            }
            inlines.Add(run);
        }
    }

    // ---- Appearance ----

    private void ApplyTheme()
    {
        var theme = _settings.Theme;
        var palette = new AccentPalette(theme);
        Resources["Page"] = Rgb.Parse(theme.Background).Brush();
        Resources["Ink"] = Rgb.Parse(theme.Text).Brush();
        Resources["SlideBackground"] = palette.SlideBackground.Brush();
        Resources["SlideText"] = palette.SlideText.Brush();
        Resources["Guide"] = palette.Guide.Brush();
        Resources["GuideBand"] = palette.GuideBand.Brush();
        Resources["PaceNeutral"] = palette.PaceNeutral.Brush();
        Resources["PaceBehind"] = palette.PaceBehind.Brush();
        Resources["PaceAhead"] = palette.PaceAhead.Brush();
        foreach (var color in Enum.GetValues<HighlightColor>().Where(c => c != HighlightColor.None))
        {
            var background = palette.Highlight(color);
            Resources[$"{color}Highlight"] = background.Brush();
            Resources[$"{color}HighlightText"] = palette.TextOn(background).Brush();
        }
        Content1.SetResourceReference(TextElement.ForegroundProperty, "Ink");
        ContrastWarning.Visibility = theme.IsLowContrast ? Visibility.Visible : Visibility.Hidden;
    }

    private void ApplyText()
    {
        TextElement.SetFontFamily(Content1, new FontFamily(_settings.Font));
        bool first = true;
        foreach (var (element, texts, scale, _) in _blocks)
        {
            double size = _settings.FontSize * scale;
            foreach (var text in texts)
            {
                text.FontSize = size;
                text.LineHeight = size * _settings.LineSpacing;
                text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            }
            double indent = element.Tag is int level ? _settings.FontSize * (0.6 + level * 1.2) : 0;
            element.Margin = new Thickness(indent, first ? 0 : _settings.FontSize * 0.55, 0, 0);
            first = false;
        }
        ApplyMargins();
    }

    private double GuideY => Math.Round(Scroller.ActualHeight * GuideHeight);

    private void ApplyMargins()
    {
        // Padding lets the first and last lines reach the guide. It also means the scroll offset
        // equals the distance into the text at the guide, which the position code relies on.
        double side = Math.Max(24, Scroller.ActualWidth * _settings.MarginPercent / 100);
        Content1.Margin = new Thickness(side, GuideY, side, Math.Max(0, Scroller.ActualHeight - GuideY));
        // The line at the guide is the middle one of the band, so the first and last lines both land inside it.
        double line = _settings.FontSize * _settings.LineSpacing;
        Guide.Height = line * GuideLines;
        Guide.Margin = new Thickness(0, GuideY + (line - Guide.Height) / 2, 0, 0);
        Guide.Visibility = _settings.ShowGuide ? Visibility.Visible : Visibility.Collapsed;
        Appearance.MaxHeight = Math.Max(120, Scroller.ActualHeight - Controls.ActualHeight - 8);
    }

    private void ApplyBrightness()
    {
        double b = _settings.Brightness;
        Dimmer.Fill = b < 0 ? Brushes.Black : Brushes.White;
        Dimmer.Opacity = b < 0 ? -b * 0.7 : b * 0.25;
    }

    private void Changed(Action apply)
    {
        apply();
        RefreshControls();
    }

    private void RefreshControls()
    {
        _updatingControls = true;
        BrightnessSlider.Value = _settings.Brightness;
        FontBox.SelectedItem = FontBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Content == _settings.Font);
        GuideButton.Content = _settings.ShowGuide ? "Hide guide" : "Show guide";
        TargetText.Text = _state.TargetMinutes is { } m ? $"Target {m} min" : "No target";
        TimerButton.Content = _state.Timer.IsRunning ? "Pause timer" : _state.Timer.IsStarted ? "Resume timer" : "Start timer";
        EditBackground.FontWeight = _editingText ? FontWeights.Normal : FontWeights.Bold;
        EditText.FontWeight = _editingText ? FontWeights.Bold : FontWeights.Normal;
        DeleteTheme.IsEnabled = _settings.CustomThemes.Contains(_settings.Theme);

        Swatches.Children.Clear();
        foreach (var theme in ReadingTheme.Presets.Concat(_settings.CustomThemes))
        {
            var swatch = new Button
            {
                Content = theme.Name,
                Background = Rgb.Parse(theme.Background).Brush(),
                Foreground = Rgb.Parse(theme.Text).Brush(),
                MinWidth = 120,
                MinHeight = 52,
                BorderThickness = new Thickness(theme == _settings.Theme ? 4 : 1),
            };
            if (theme == _settings.Theme) swatch.BorderBrush = Rgb.Parse("#1F5FA8").Brush();
            swatch.Click += (_, _) => Changed(() => { _settings.Theme = theme; ApplyTheme(); LoadColorSliders(); });
            Swatches.Children.Add(swatch);
        }
        _updatingControls = false;
        UpdateStatus();
    }

    private void LoadColorSliders()
    {
        bool was = _updatingControls;
        _updatingControls = true;
        (Hue.Value, Strength.Value, Lightness.Value) = Rgb.Parse(_editingText ? _settings.Theme.Text : _settings.Theme.Background).ToHsl();
        ThemeName.Text = ReadingTheme.Presets.Contains(_settings.Theme) || _settings.Theme.Name.Length == 0
            ? $"My colours {_settings.CustomThemes.Count + 1}" : _settings.Theme.Name;
        _updatingControls = was;
    }

    private void Color_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingControls || !IsInitialized) return;
        string color = Rgb.FromHsl(Hue.Value, Strength.Value, Lightness.Value).ToString();
        // An empty name marks colours that haven't been saved as a named theme.
        _settings.Theme = _editingText ? _settings.Theme with { Name = "", Text = color } : _settings.Theme with { Name = "", Background = color };
        ApplyTheme();
        DeleteTheme.IsEnabled = false;
    }

    private void EditTarget_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _editingText = (string)((Button)sender).Tag == "Text";
        LoadColorSliders();
    });

    private void SaveTheme_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        string name = ThemeName.Text.Trim();
        if (name.Length == 0 || ReadingTheme.Presets.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            name = $"My colours {_settings.CustomThemes.Count + 1}";
        _settings.SaveTheme(_settings.Theme with { Name = name });
        ThemeName.Text = name;
        ReleaseTyping();
    });

    private void DeleteTheme_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _settings.CustomThemes.Remove(_settings.Theme);
        _settings.Theme = _settings.Theme with { Name = "" };
        LoadColorSliders();
    });

    private void Size_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _settings.FontSize = Math.Clamp(_settings.FontSize + Step(sender), 16, 120);
        ApplyText();
    });

    private void Spacing_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _settings.LineSpacing = Math.Clamp(Math.Round(_settings.LineSpacing + Step(sender), 1), 1, 2.5);
        ApplyText();
    });

    private void Margin_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _settings.MarginPercent = Math.Clamp(_settings.MarginPercent + Step(sender), 2, 30);
        ApplyMargins();
    });

    private void Guide_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _settings.ShowGuide = !_settings.ShowGuide;
        ApplyMargins();
    });

    private void Font_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingControls || FontBox.SelectedItem is not ComboBoxItem { Content: string font }) return;
        _settings.Font = font;
        ApplyText();
    }

    private void Brightness_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingControls || !IsInitialized) return;
        // Snap to neutral near the middle, so it's easy to get back to normal.
        _settings.Brightness = Math.Abs(e.NewValue) < 0.06 ? 0 : e.NewValue;
        ApplyBrightness();
    }

    private static double Step(object sender) => double.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture);

    private void Appearance_Click(object sender, RoutedEventArgs e)
    {
        bool open = Appearance.Visibility != Visibility.Visible;
        if (open) { LoadColorSliders(); ApplyMargins(); }
        Appearance.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ToggleControls()
    {
        bool show = Controls.Visibility != Visibility.Visible;
        Controls.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) RefreshControls();
        else
        {
            Appearance.Visibility = Visibility.Collapsed;
            ReleaseTyping();
        }
    }

    private void ReleaseTyping()
    {
        Keyboard.ClearFocus();
        Focus();
    }

    // ---- Position and movement ----

    internal double Offset => Scroller.VerticalOffset;
    internal ReadingAnchor Anchor => _anchor;
    internal double Fraction => Layout.FractionAt(Scroller.VerticalOffset);

    private ReadingLayout Layout => _layout ??= new ReadingLayout(_blocks
        .Select(b => (b.Element.TranslatePoint(default, Content1).Y, b.Element.ActualHeight, b.Words)).ToList());

    private void Scroller_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyMargins();

    private void Scroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange != 0 || e.ExtentWidthChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
        {
            // The text was laid out again (new size, font or window), so return to the same words.
            StopAnimation();
            _layout = null;
            Scroller.ScrollToVerticalOffset(Layout.PositionOf(_anchor));
        }
        else
        {
            _anchor = Layout.AnchorAt(Scroller.VerticalOffset);
            _lastMoved = Stopwatch.GetTimestamp();
        }
        UpdateStatus();
    }

    private readonly Dictionary<int, (Point Start, long Time, bool CanTap)> _presses = [];
    private long _lastMoved;

    private const int MouseId = -1;
    private double _dragOffset;

    // Touches also arrive as mouse events; those are already handled as touches.
    private static bool IsTouch(MouseEventArgs e) => e.StylusDevice?.TabletDevice?.Type == TabletDeviceType.Touch;

    internal void MouseDragged(Point position)
    {
        if (!_presses.TryGetValue(MouseId, out var press)) return;
        double moved = position.Y - press.Start.Y;
        if (press.CanTap && Math.Abs(moved) <= TapDistance) return;
        _presses[MouseId] = press with { CanTap = false };
        Scroller.ScrollToVerticalOffset(_dragOffset - moved);
    }

    internal void PressStarted(int id, Point position)
    {
        if (id == MouseId) _dragOffset = Scroller.VerticalOffset;
        // Touching the screen to stop a glide must not count as a tap, and nor must a second finger.
        bool gliding = _animating || (_lastMoved != 0 && Stopwatch.GetElapsedTime(_lastMoved) < GlideGap);
        StopAnimation();
        bool alone = _presses.Count == 0;
        if (!alone)
            foreach (int other in _presses.Keys.ToList()) _presses[other] = _presses[other] with { CanTap = false };
        _presses[id] = (position, Stopwatch.GetTimestamp(), alone && (!gliding || id == MouseId));
    }

    internal void PressEnded(int id, Point position)
    {
        if (!_presses.Remove(id, out var press) || !press.CanTap) return;
        if ((position - press.Start).Length > TapDistance || Stopwatch.GetElapsedTime(press.Time) > TapTime) return;
        Tap(position);
    }

    internal void Tap(Point position)
    {
        double across = position.X / Scroller.ActualWidth;
        // Hands rest and start drags near the edges, so a touch there never opens the controls.
        if (Controls.Visibility == Visibility.Visible || across is >= EdgeZone and <= 1 - EdgeZone) ToggleControls();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox)
        {
            if (e.Key is Key.Enter or Key.Escape) { ReleaseTyping(); e.Handled = true; }
            return;
        }
        if (e.Key == Key.System) return;
        e.Handled = true;
        if (ResumePrompt.Visibility == Visibility.Visible) return;
        double lines = ArrowLines * _settings.FontSize * _settings.LineSpacing;
        if (e.Key is Key.Down or Key.Up)
        {
            MoveBy(e.Key == Key.Down ? lines : -lines);
            return;
        }
        if (e.IsRepeat) return;
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        switch (e.Key)
        {
            case Key.Space when shift: MovePage(-1); break;
            case Key.PageDown or Key.Right or Key.Space or Key.Enter: MovePage(1); break;
            case Key.PageUp or Key.Left or Key.Back: MovePage(-1); break;
            case Key.Escape: ToggleControls(); break;
        }
    }

    private bool _animating;
    private double _from, _to;
    private long _began;

    internal void MovePage(int direction) => MoveBy(direction * Scroller.ViewportHeight * PageStep);

    private void MoveBy(double distance)
    {
        double start = _animating ? _to : Scroller.VerticalOffset;
        _from = Scroller.VerticalOffset;
        _to = Math.Clamp(start + distance, 0, Scroller.ScrollableHeight);
        _began = Stopwatch.GetTimestamp();
        if (_animating) return;
        _animating = true;
        CompositionTarget.Rendering += Animate;
    }

    private void Animate(object? sender, EventArgs e)
    {
        double t = Math.Min(1, Stopwatch.GetElapsedTime(_began).TotalMilliseconds / 280);
        Scroller.ScrollToVerticalOffset(_from + (_to - _from) * (1 - Math.Pow(1 - t, 3)));
        if (t >= 1) StopAnimation();
    }

    private void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= Animate;
    }

    // ---- Slides ----

    private async void Slide_Click(object sender, RoutedEventArgs e)
    {
        // Each press is one turn. A newer press, or closing the window, makes older replies irrelevant.
        int turn = ++_slideTurn;
        var before = _slide;
        _slideBusy = true;
        ShowCards();
        try
        {
            var now = await _remote!.MoveAsync(next: sender == NextSlide);
            if (turn != _slideTurn) return;
            ShowSlide(now);
            if (now.Key == before?.Key)
                ShowSlideStatus(now.MoveHint.Length > 0 ? now.MoveHint : $"{SlideText.Text}\n(didn't change)".Trim());
        }
        catch (SlideRemoteException error)
        {
            // The step may still have arrived, so never send it again without being asked.
            if (turn == _slideTurn) ShowSlideStatus($"{error.Message}. Check the slide before pressing again.", problem: true);
        }
        finally
        {
            if (turn == _slideTurn)
            {
                _slideBusy = false;
                ShowCards();
                // Leave the result on screen for a full interval.
                if (IsLoaded) { _slidePoll.Stop(); _slidePoll.Start(); }
            }
        }
    }

    private async void PollSlide(object? sender, EventArgs e)
    {
        if (_slideBusy) return;
        int turn = _slideTurn;
        _slidePoll.Stop();
        try
        {
            var now = await _remote!.GetStateAsync();
            if (turn == _slideTurn) ShowSlide(now);
        }
        catch (SlideRemoteException error)
        {
            if (turn == _slideTurn) ShowSlideStatus(error.Message, problem: true);
        }
        if (turn == _slideTurn) _slidePoll.Start();
    }

    private void ShowSlide(SlideState state)
    {
        _slide = state;
        ShowSlideStatus($"{state.Notice}\n{state.Label}".Trim());
        ShowCards();
        foreach (var card in new[] { state.Next, state.Current, state.Previous })
            if (card != null) LoadPicture(card);
    }

    private void ShowCards()
    {
        Show(BackSlide, "◀", _slide?.Previous, _slide?.CanGoBack != false);
        Show(CurrentSlide, "", _slide?.Current, true);
        Show(NextSlide, "▶", _slide?.Next, _slide?.CanGoNext != false);

        void Show(Button button, string arrow, SlideCard? card, bool works)
        {
            button.IsEnabled = button == CurrentSlide || works && !_slideBusy;
            var picture = card != null && _pictures.TryGetValue(card.Id, out var known) ? known.Image : null;
            var view = SlideCardView.Of(card, arrow, picture);
            if (!view.Equals(button.Content)) button.Content = view;
        }
    }

    private async void LoadPicture(SlideCard card)
    {
        var file = await _remote!.GetPictureAsync(card);
        if (file == null ? !_pictures.Remove(card.Id) : _pictures.TryGetValue(card.Id, out var known) && known.File == file) return;
        if (file != null)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = new MemoryStream(file);
                image.EndInit();
                image.Freeze();
                _pictures[card.Id] = (file, image);
            }
            // The card's words are shown instead of a picture that can't be read.
            catch (Exception e) when (e is NotSupportedException or IOException or FormatException or ArgumentException
                or System.Runtime.InteropServices.COMException) { return; }
        }
        ShowCards();
    }

    private void ShowSlideStatus(string text, bool problem = false)
    {
        SlideText.Text = text;
        SlideText.SetResourceReference(TextBlock.ForegroundProperty, problem ? "PaceBehind" : "PaceNeutral");
    }

    // ---- Timer and pace ----

    private void UpdateStatus()
    {
        if (!IsInitialized) return;
        var elapsed = _state.Timer.Elapsed(DateTimeOffset.Now);
        TimeSpan? target = _state.TargetMinutes is { } m ? TimeSpan.FromMinutes(m) : null;
        ClockText.Text = DateTime.Now.ToString("t");
        QuickStart.Visibility = _state.Timer.IsStarted ? Visibility.Collapsed : Visibility.Visible;
        ElapsedText.Visibility = _state.Timer.IsStarted ? Visibility.Visible : Visibility.Collapsed;
        ElapsedText.Text = Format(elapsed) + (target is { } t ? $" / {Format(t)}" : "") + (_state.Timer.IsRunning ? "" : " (paused)");

        bool pacing = target != null && _state.Timer.IsStarted;
        PaceBar.Visibility = pacing ? Visibility.Visible : Visibility.Hidden;
        PaceText.Text = "";
        if (!pacing || !IsLoaded) return;
        double fraction = Fraction;
        var pace = Pace.Evaluate(fraction, elapsed, target);
        PaceText.Text = pace.Label;
        string color = pace.State switch { PaceState.Behind => "PaceBehind", PaceState.Ahead => "PaceAhead", _ => "PaceNeutral" };
        PaceFill.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, color);
        PaceText.SetResourceReference(TextBlock.ForegroundProperty, color);
        double width = PaceBar.ActualWidth;
        PaceFill.Width = width * fraction;
        PaceTick.Margin = new Thickness(Math.Max(0, width - PaceTick.Width) * pace.Expected, 0, 0, 0);
    }

    private static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time.Minutes}:{time.Seconds:00}";

    private void Timer_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        if (_state.Timer.IsRunning) _state.Timer.Pause(DateTimeOffset.Now); else _state.Timer.Start(DateTimeOffset.Now);
        SaveProgress();
    });

    private void Reset_Held(object? sender, EventArgs e) => Changed(_state.Timer.Reset);

    private void Target_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        int minutes = _state.TargetMinutes is { } m ? m + (int)Step(sender) : Step(sender) > 0 ? 25 : 0;
        _state.TargetMinutes = minutes > 0 ? minutes : null;
    });

    private void SaveProgress()
    {
        _state.Remember(_document, _anchor);
        _save();
    }

    private string DescribeProgress()
    {
        string text = $"About {Math.Round(Layout.FractionAt(Layout.PositionOf(_anchor)) * 100)}% through";
        return _state.Timer.IsStarted ? $"{text}, timer at {Format(_state.Timer.Elapsed(DateTimeOffset.Now))}" : text;
    }

    private void Resume_Click(object sender, RoutedEventArgs e) => ResumePrompt.Visibility = Visibility.Collapsed;

    private void Restart_Click(object sender, RoutedEventArgs e) => Changed(() =>
    {
        _state.Timer.Reset();
        Scroller.ScrollToVerticalOffset(0);
        ResumePrompt.Visibility = Visibility.Collapsed;
    });

    private void Exit_Held(object? sender, EventArgs e) => Close();
}

/// <summary>What one slide card shows: a picture or the slide's words, or just an arrow when the slide isn't known.</summary>
public sealed record SlideCardView(string Arrow, string Heading, string Words, bool Leaving, ImageSource? Picture)
{
    public static SlideCardView Of(SlideCard? card, string arrow, ImageSource? picture)
    {
        if (card == null) return new(arrow, "", "", false, null);
        bool leaving = card.OtherShow.Length > 0;
        string heading = leaving ? card.OtherShow : card.Heading;
        heading = arrow switch { "◀" => $"◀  {heading}", "▶" => $"{heading}  ▶", _ => heading };
        return new("", heading, picture == null ? card.Text : "", leaving, picture);
    }
}
