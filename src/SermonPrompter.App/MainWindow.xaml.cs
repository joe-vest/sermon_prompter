using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using SermonPrompter.Core;

namespace SermonPrompter.App;

public partial class MainWindow : Window
{
    private readonly AppPaths _paths;
    private readonly SermonStore _store;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(2) };
    private SlideTagAdorner? _slides;
    private string? _path;
    private bool _dirty, _loading, _backedUp;

    public MainWindow(AppPaths paths)
    {
        _paths = paths;
        _store = new SermonStore(paths.Sermons);
        _settings = AppSettings.Load(paths.Settings);
        InitializeComponent();

        _autosave.Tick += (_, _) => Save();
        Deactivated += (_, _) => Save();
        DataObject.AddPastingHandler(Editor, OnPaste);
        BlockUnsupportedCommands();
        AddShortcut(Key.O, () => Open_Click(this, new()));
        AddShortcut(Key.S, () => Save());
        AddShortcut(Key.F, () => Find_Click(this, new()));
        AddShortcut(Key.L, () => Slide_Click(this, new()));
        AddShortcut(Key.F5, () => Read_Click(this, new()), ModifierKeys.None);
        Loaded += (_, _) =>
        {
            AdornerLayer.GetAdornerLayer(Editor)!.Add(_slides = new SlideTagAdorner(Editor));
            _slides.Refresh();
        };
    }

    private void AddShortcut(Key key, Action action, ModifierKeys modifiers = ModifierKeys.Control)
    {
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != key || Keyboard.Modifiers != modifiers) return;
            e.Handled = true;
            action();
        };
    }

    // These built-in shortcuts would apply formatting that isn't saved.
    private void BlockUnsupportedCommands()
    {
        foreach (var command in new[]
        {
            EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize, EditingCommands.AlignCenter,
            EditingCommands.AlignJustify, EditingCommands.AlignLeft, EditingCommands.AlignRight,
            EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript,
        })
            Editor.CommandBindings.Add(new CommandBinding(command, (_, e) => e.Handled = true,
                (_, e) => { e.CanExecute = false; e.Handled = true; }));
    }

    // ---- Opening and saving ----

    public void OpenAtStartup(string? argument)
    {
        string? path = argument ?? _settings.LastPath;
        if (path != null && File.Exists(path)) OpenPath(path);
        else Show(new SermonDocument(), null);
    }

    internal void OpenPath(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            var (document, notes) = SermonStore.Load(path);
            bool existing = _store.Contains(path) && Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase);
            if (!existing)
            {
                string copy = _store.UniquePath(Path.GetFileNameWithoutExtension(path));
                SermonStore.WriteSafely(copy, MarkdownWriter.Write(document), backup: false);
                path = copy;
            }
            Show(document, path);
            if (notes.Count > 0) Notify($"Imported. Left out or simplified: {string.Join(", ", notes)}.");
            else if (!existing) Notify("Imported a copy. The original file won't be changed.");
        }
        catch (Exception e)
        {
            Log(e);
            Notify($"Couldn't open \"{Path.GetFileName(path)}\": {e.Message}");
            if (_path == null && !_dirty) Show(new SermonDocument(), null);
        }
    }

    private void Show(SermonDocument document, string? path)
    {
        _loading = true;
        Editor.Document = FlowConverter.ToFlow(document);
        Editor.IsUndoEnabled = false;
        Editor.IsUndoEnabled = true;
        _path = path;
        _dirty = _backedUp = false;
        TitleBox.Text = path == null ? "" : Path.GetFileNameWithoutExtension(path);
        TargetBox.Text = path == null ? "" : _settings.For(path).TargetMinutes?.ToString() ?? "";
        _loading = false;
        Notice.Visibility = Visibility.Collapsed;
        Status.Text = path == null ? "New sermon" : "Saved";
        _settings.LastPath = path;
        SaveSettings();
        _slides?.Refresh();
        Editor.Focus();
    }

    /// <summary>Returns false only if there are unsaved changes that could not be written.</summary>
    private bool Save()
    {
        _autosave.Stop();
        if (!_dirty) return true;
        try
        {
            var document = FlowConverter.FromFlow(Editor.Document);
            if (_path == null)
            {
                if (document.Blocks.Count == 0) { _dirty = false; return true; }
                _path = _store.UniquePath(TitleBox.Text);
                _loading = true;
                TitleBox.Text = Path.GetFileNameWithoutExtension(_path);
                _loading = false;
                _settings.LastPath = _path;
                ApplyTarget();
            }
            // The backup is the sermon as it was when opened, so it's taken once rather than on every autosave.
            SermonStore.WriteSafely(_path, MarkdownWriter.Write(document), backup: !_backedUp);
            _backedUp = true;
            _dirty = false;
            Status.Text = $"Saved {DateTime.Now:t}";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log(e);
            Status.Text = "NOT SAVED - will retry";
            Notify($"Couldn't save: {e.Message}");
            _autosave.Start();
            return false;
        }
    }

    private void SaveSettings()
    {
        try { _settings.Save(_paths.Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(e); }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Save() && MessageBox.Show(this, "Your latest changes could not be saved. Close anyway and lose them?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) e.Cancel = true;
        SaveSettings();
        base.OnClosing(e);
    }

    internal void HandleError(Exception error)
    {
        Log(error);
        try { Save(); } catch (Exception e) { Log(e); }
        Notify($"Something went wrong, but the app is still running: {error.Message}");
    }

    private void Log(Exception error)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.Log)!);
            File.AppendAllText(_paths.Log, $"{DateTime.Now:s} {error}\n\n");
        }
        catch (Exception) { }
    }

    private void Notify(string message)
    {
        NoticeText.Text = message;
        Notice.Visibility = Visibility.Visible;
    }

    private void Notice_Click(object sender, RoutedEventArgs e) => Notice.Visibility = Visibility.Collapsed;

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (!Save()) return;
        Directory.CreateDirectory(_store.Folder);
        var dialog = new OpenFileDialog
        {
            Title = "Open a sermon, or import a file",
            Filter = "Sermons and documents|*.md;*.docx;*.txt;*.markdown|All files|*.*",
            InitialDirectory = _store.Folder,
        };
        if (dialog.ShowDialog(this) == true) OpenPath(dialog.FileName);
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (Save()) Show(new SermonDocument(), null);
    }

    private void Title_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Editor.Focus();
    }

    private void Title_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_path == null || !Save()) return;
        string old = Path.GetFileNameWithoutExtension(_path), title = TitleBox.Text.Trim();
        if (title == old) return;
        if (title.Length > 0)
        {
            try
            {
                bool caseOnly = title.Equals(old, StringComparison.OrdinalIgnoreCase);
                string renamed = caseOnly ? Path.Combine(_store.Folder, title + ".md") : _store.UniquePath(title);
                File.Move(_path, renamed);
                if (_settings.Sermons.Remove(_path, out var state)) _settings.Sermons[renamed] = state;
                _path = _settings.LastPath = renamed;
                _backedUp = false;
                SaveSettings();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Log(error);
                Notify($"Couldn't rename: {error.Message}");
            }
        }
        TitleBox.Text = Path.GetFileNameWithoutExtension(_path);
    }

    private void Target_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loading) ApplyTarget();
    }

    private void ApplyTarget()
    {
        if (_path == null) return;
        _settings.For(_path).TargetMinutes = int.TryParse(TargetBox.Text, out int minutes) && minutes is > 0 and < 600 ? minutes : null;
    }

    // ---- Editing ----

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _dirty = true;
        Status.Text = "Editing…";
        _autosave.Stop();
        _autosave.Start();
        _slides?.Refresh();
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Enter at the end of a heading or quote goes back to body text.
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || !Editor.Selection.IsEmpty) return;
        var paragraph = Editor.CaretPosition.Paragraph;
        if (paragraph == null || FlowConverter.KindOf(paragraph).Kind == BlockKind.Paragraph) return;
        if (new TextRange(Editor.CaretPosition, paragraph.ContentEnd).Text.Length > 0) return;
        e.Handled = true;
        EditingCommands.EnterParagraphBreak.Execute(null, Editor);
        if (Editor.CaretPosition.Paragraph is { } next) FlowConverter.Style(next, BlockKind.Paragraph);
    }

    private void Highlight_Click(object sender, RoutedEventArgs e)
    {
        var color = Enum.Parse<HighlightColor>((string)((Button)sender).Tag);
        Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, FlowConverter.HighlightBrush(color));
        Editor.Focus();
    }

    private void Style_Click(object sender, RoutedEventArgs e)
    {
        string tag = (string)((Button)sender).Tag;
        int level = tag.StartsWith("Heading") ? tag[^1] - '0' : 0;
        var kind = level > 0 ? BlockKind.Heading : Enum.Parse<BlockKind>(tag);
        var selection = Editor.Selection;
        Editor.BeginChange();
        try
        {
            foreach (var paragraph in FlowConverter.Paragraphs(Editor.Document.Blocks).ToList())
                if (paragraph.ContentEnd.CompareTo(selection.Start) >= 0 && paragraph.ContentStart.CompareTo(selection.End) <= 0
                    && paragraph.Parent is not ListItem)
                    FlowConverter.Style(paragraph, kind, level);
        }
        finally { Editor.EndChange(); }
        Editor.Focus();
    }

    private void FreeShow_Click(object sender, RoutedEventArgs e)
    {
        if (new FreeShowWindow(_settings) { Owner = this }.ShowDialog() == true) SaveSettings();
    }

    private void Slide_Click(object sender, RoutedEventArgs e)
    {
        string text = SlideTag.Create(Editor.Selection.Text);
        Editor.BeginChange();
        try
        {
            var slide = new Paragraph(new Run(text));
            if (BlockForSlide(Editor.Selection.Start.Paragraph) is { } next) next.SiblingBlocks!.InsertBefore(next, slide);
            else Editor.Document.Blocks.Add(slide);
            Editor.CaretPosition = ((Run)slide.Inlines.FirstInline).ContentStart.GetPositionAtOffset(text.Length - 1)!;
        }
        finally { Editor.EndChange(); }
        Editor.Focus();
    }

    /// <summary>The block a slide tag should go above. Part-way down a list, this splits the list at the current item.</summary>
    private static System.Windows.Documents.Block? BlockForSlide(Paragraph? current)
    {
        System.Windows.Documents.Block? block = current;
        ListItem? item = null;
        while (block?.Parent is ListItem parent) (item, block) = (parent, parent.List);
        if (item?.PreviousListItem == null || block is not List list) return block;

        var moving = list.ListItems.SkipWhile(i => i != item).ToList();
        var rest = new List { MarkerStyle = list.MarkerStyle, StartIndex = list.StartIndex + list.ListItems.Count - moving.Count };
        foreach (var moved in moving)
        {
            list.ListItems.Remove(moved);
            rest.ListItems.Add(moved);
        }
        list.SiblingBlocks!.InsertAfter(list, rest);
        return rest;
    }

    /// <summary>Rich pastes pass through the sermon model, so only supported formatting arrives.</summary>
    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        try
        {
            if (e.SourceDataObject.GetDataPresent(DataFormats.Rtf) && e.SourceDataObject.GetData(DataFormats.Rtf) is string rtf)
            {
                var source = new FlowDocument();
                using (var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(rtf)))
                    new TextRange(source.ContentStart, source.ContentEnd).Load(input, DataFormats.Rtf);
                var clean = FlowConverter.FromFlow(source);
                // A single paragraph is usually a phrase going mid-sentence, where trimmed edge spaces matter,
                // so only multi-paragraph pastes take this route when there is no formatting to keep.
                if (clean.Blocks.Count > 1 || clean.Blocks.Any(b => b.Runs.Any(r => r.Format != default)))
                {
                    InsertDocument(clean);
                    e.CancelCommand();
                    return;
                }
            }
        }
        catch (Exception error) { Log(error); }

        if (e.SourceDataObject.GetData(DataFormats.UnicodeText) is string text)
        {
            e.DataObject = new DataObject(DataFormats.UnicodeText, text);
            e.FormatToApply = DataFormats.UnicodeText;
        }
        else e.CancelCommand();
    }

    internal void InsertDocument(SermonDocument document)
    {
        var flow = FlowConverter.ToFlow(document);
        using var buffer = new MemoryStream();
        new TextRange(flow.ContentStart, flow.ContentEnd).Save(buffer, DataFormats.Xaml);
        buffer.Position = 0;
        Editor.Selection.Load(buffer, DataFormats.Xaml);
        Editor.CaretPosition = Editor.Selection.End;
    }

    // ---- Find ----

    private void Find_Click(object sender, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Visible;
        FindResult.Text = "";
        FindBox.Focus();
        FindBox.SelectAll();
    }

    private void FindClose_Click(object sender, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Collapsed;
        Editor.Focus();
    }

    private void FindBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) FindNext_Click(sender, e);
        else if (e.Key == Key.Escape) FindClose_Click(sender, e);
    }

    private void FindNext_Click(object sender, RoutedEventArgs e)
    {
        if (FindBox.Text.Length == 0) return;
        var match = Find(FindBox.Text, Editor.Selection.End) ?? Find(FindBox.Text, Editor.Document.ContentStart);
        FindResult.Text = match == null ? "Not found" : "";
        if (match == null) return;
        Editor.IsInactiveSelectionHighlightEnabled = true;
        Editor.Selection.Select(match.Start, match.End);
        match.Start.Paragraph?.BringIntoView();
    }

    internal TextRange? Find(string query, TextPointer from)
    {
        foreach (var paragraph in FlowConverter.Paragraphs(Editor.Document.Blocks))
        {
            if (paragraph.ContentEnd.CompareTo(from) <= 0) continue;
            // Map each character to its place in the document, since formatting splits the text into pieces.
            var places = new List<TextPointer>();
            var text = new System.Text.StringBuilder();
            for (var p = paragraph.ContentStart; p != null && p.CompareTo(paragraph.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
            {
                if (p.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) continue;
                string piece = p.GetTextInRun(LogicalDirection.Forward);
                for (int i = 0; i < piece.Length; i++) places.Add(p.GetPositionAtOffset(i)!);
                text.Append(piece);
            }
            string all = text.ToString();
            for (int i = all.IndexOf(query, StringComparison.CurrentCultureIgnoreCase); i >= 0 && i + query.Length <= places.Count;
                 i = i + 1 < all.Length ? all.IndexOf(query, i + 1, StringComparison.CurrentCultureIgnoreCase) : -1)
                if (places[i].CompareTo(from) >= 0)
                    return new TextRange(places[i], places[i + query.Length - 1].GetPositionAtOffset(1)!);
        }
        return null;
    }

    // ---- Reading ----

    private void Read_Click(object sender, RoutedEventArgs e)
    {
        // A failed save must not stop the sermon: reading uses the text on screen.
        Save();
        var document = FlowConverter.FromFlow(Editor.Document);
        if (document.Blocks.Count == 0)
        {
            Notify("There's nothing to read yet. Open or import a sermon first.");
            return;
        }
        var state = _path == null ? new SermonState() : _settings.For(_path);
        new ReadingWindow(document, _settings, state, SaveSettings) { Owner = this }.ShowDialog();
        _loading = true;
        TargetBox.Text = state.TargetMinutes?.ToString() ?? "";
        _loading = false;
        Editor.Focus();
    }
}
