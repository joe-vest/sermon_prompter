using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SermonPrompter.Core;

namespace SermonPrompter.App;

/// <summary>Tints slide tags in the editor without touching the document, so undo history stays clean.</summary>
public sealed class SlideTagAdorner : Adorner
{
    private static readonly Brush Tint = new SolidColorBrush(Color.FromArgb(45, 179, 38, 30));
    private static readonly Brush Stripe = new SolidColorBrush(Color.FromRgb(179, 38, 30));
    private readonly RichTextBox _editor;
    private List<Paragraph> _slides = [];

    public SlideTagAdorner(RichTextBox editor) : base(editor)
    {
        _editor = editor;
        IsHitTestVisible = false;
        ClipToBounds = true;
        editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => InvalidateVisual()));
        editor.SizeChanged += (_, _) => InvalidateVisual();
        editor.LayoutUpdated += (_, _) => { if (_pending) { _pending = false; InvalidateVisual(); } };
    }

    private bool _pending;

    public void Refresh()
    {
        _slides = FlowConverter.Paragraphs(_editor.Document.Blocks)
            .Where(p => SlideTag.Standalone(new TextRange(p.ContentStart, p.ContentEnd).Text) != null).ToList();
        _pending = true;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        foreach (var paragraph in _slides)
        {
            var top = paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            var bottom = paragraph.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
            if (top.IsEmpty || bottom.IsEmpty || bottom.Bottom < 0 || top.Top > ActualHeight) continue;
            var area = new Rect(12, top.Top - 3, Math.Max(0, _editor.ActualWidth - 44), Math.Max(0, bottom.Bottom - top.Top + 6));
            context.DrawRectangle(Tint, null, area);
            context.DrawRectangle(Stripe, null, new Rect(area.X, area.Y, 5, area.Height));
        }
    }
}
