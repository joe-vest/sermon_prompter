using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SermonPrompter.App;
using SermonPrompter.Core;

namespace SermonPrompter.Tests;

/// <summary>A simulated finger. It feeds WPF's own touch and panning code, within this process only.</summary>
internal sealed class Finger : TouchDevice
{
    private Point _point;
    public Finger(int id, Window window) : base(id) => SetActiveSource(PresentationSource.FromVisual(window)!);
    public void Down(Point p) { _point = p; Activate(); ReportDown(); }
    public void Move(Point p) { _point = p; ReportMove(); }
    public void Up() { ReportUp(); Deactivate(); }

    public override TouchPoint GetTouchPoint(IInputElement? relativeTo)
    {
        var root = (System.Windows.Media.Visual)ActiveSource.RootVisual;
        var point = relativeTo is System.Windows.Media.Visual v ? root.TransformToDescendant(v)?.Transform(_point) ?? _point : _point;
        return new TouchPoint(this, point, new Rect(point, new Size(1, 1)), TouchAction.Move);
    }

    public override TouchPointCollection GetIntermediateTouchPoints(IInputElement relativeTo) => [];
}

public sealed class TouchTests(UiThread ui) : IClassFixture<UiThread>
{
    [Fact]
    public void DragsScrollAndOnlyMiddleTapsOpenTheControls() => ui.Run(() =>
    {
        var doc = new SermonDocument();
        for (int i = 0; i < 120; i++) doc.Blocks.Add(Samples.Para($"Paragraph {i} " + new string('x', 30)));
        var window = new ReadingWindow(doc, new AppSettings(), new SermonState(), () => { }) { ShowActivated = false };
        window.Show();
        UiThread.Wait(200);
        var scroller = (ScrollViewer)window.FindName("Scroller");
        var controls = (Border)window.FindName("Controls");
        double right = scroller.ActualWidth - 40, middle = scroller.ActualWidth / 2;

        // Drag up, starting near the edge, and lift while moving so the text glides.
        var finger = new Finger(1, window);
        finger.Down(new Point(right, 600));
        for (int y = 600; y >= 300; y -= 20) { finger.Move(new Point(right, y)); UiThread.Wait(12); }
        double dragged = window.Offset;
        Assert.InRange(dragged, 200, 340);
        finger.Up();
        UiThread.Wait(80);
        Assert.True(window.Offset > dragged, "the text should keep gliding after release");
        Assert.True(window.Offset < dragged + scroller.ViewportHeight * 0.5, "the glide went too far");

        // Touching the screen to stop the glide must not open the controls.
        var stop = new Finger(2, window);
        stop.Down(new Point(middle, 400));
        UiThread.Wait(30);
        stop.Up();
        UiThread.Wait(450);
        Assert.Equal(Visibility.Collapsed, controls.Visibility);

        UiThread.Wait(600);
        double resting = window.Offset;
        void Tap(int id, double x)
        {
            var tap = new Finger(id, window);
            tap.Down(new Point(x, 400));
            UiThread.Wait(40);
            tap.Up();
            UiThread.Wait(450);
        }
        // A touch near either edge does nothing.
        Tap(3, right);
        Tap(6, 40);
        Assert.Equal(Visibility.Collapsed, controls.Visibility);

        // Two fingers at once do nothing.
        Finger one = new(4, window), two = new(5, window);
        one.Down(new Point(middle, 300));
        two.Down(new Point(middle, 500));
        UiThread.Wait(30);
        one.Up();
        two.Up();
        UiThread.Wait(450);
        Assert.Equal(Visibility.Collapsed, controls.Visibility);

        Tap(7, middle);
        Assert.Equal(Visibility.Visible, controls.Visibility);
        Assert.Equal(resting, window.Offset, 0);
        window.Close();
    });
}
