using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SermonPrompter.Core;

namespace SermonPrompter.Tests;

/// <summary>Stands in for FreeShow's API, answering as version 1.6.8 does.</summary>
internal sealed class FakeFreeShow : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    /// <summary>The project: shows by name with their slides, and other items, such as a section heading, without any.</summary>
    public (string Name, (string? Group, string Text)[] Slides)[] Items =
        [("Sermon", [("Verse 1", "Amazing grace\nhow sweet"), (null, "\nthat saved a wretch"), ("", "")])];
    public volatile int Item, Index, Selected;
    public volatile bool Locked, DropMoves, FocusMode, DropSelection;
    public volatile string Password = "", Slide = "", Reply = "", Custom = "";
    public int Moves;

    /// <summary>Within a show a step moves. Past its end, the first only selects the next item and another shows it.</summary>
    private void Step(int step)
    {
        if (Locked) return;
        int to = Index + step;
        if (to >= 0 && to < Items[Item].Slides.Length) { Index = to; return; }
        if (Selected == Item || Items[Selected].Slides.Length == 0)
        {
            if (Selected + step < 0 || Selected + step >= Items.Length) return;
            Selected += step;
            if (!FocusMode) return;
        }
        if (Items[Selected].Slides.Length == 0) return;
        if (FocusMode) { int selected = Selected; Task.Delay(150).ContinueWith(_ => Play(selected)); }
        else Play(Selected);

        void Play(int item) { Index = step > 0 ? 0 : Items[item].Slides.Length - 1; Item = item; }
    }

    private static object SlideJson((string? Group, string Text) slide) => new
    {
        group = slide.Group,
        items = new[] { new { autoFontSize = Random.Shared.Next(1, 99), lines = slide.Text.Split('\n').Select(l => new { text = new[] { new { value = l } } }) } },
    };

    private string Show(string id)
    {
        var item = Items.First(i => i.Name == id);
        return JsonSerializer.Serialize(new
        {
            name = item.Name,
            settings = new { activeLayout = "main" },
            slides = item.Slides.Select((s, i) => (s, i)).ToDictionary(x => $"s{x.i}", x => SlideJson(x.s)),
            layouts = new { main = new { slides = item.Slides.Select((_, i) => new { id = $"s{i}" }) } },
        });
    }

    public FakeFreeShow() { _listener.Start(); _ = Serve(); }
    public string Address => $"127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
    public void Dispose() => _listener.Stop();

    private async Task Serve()
    {
        try { while (true) _ = Answer(await _listener.AcceptTcpClientAsync()); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    private async Task Answer(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        var buffer = new byte[8192];
        string request = "";
        while (!request.Contains("\r\n\r\n") || !request.EndsWith('}'))
        {
            int read = await stream.ReadAsync(buffer);
            if (read == 0) return;
            request += Encoding.UTF8.GetString(buffer, 0, read);
        }
        using var body = JsonDocument.Parse(request[(request.IndexOf("\r\n\r\n") + 4)..]);
        string action = body.RootElement.GetProperty("action").GetString()!;
        string auth = body.RootElement.TryGetProperty("auth", out var a) ? a.GetString()! : "";

        string status = "200 OK", json = "";
        if (Reply.Length > 0) json = Reply;
        else if (Password.Length > 0 && auth != Password) (status, json) = ("401 Unauthorized", "{\"status\":401}");
        else if (action is "next_slide" or "previous_slide")
        {
            Interlocked.Increment(ref Moves);
            Step(action == "next_slide" ? 1 : -1);
            if (DropMoves) return;
            status = "204 No Content";
        }
        else
        {
            if (action == "get_slide" && DropSelection) return;
            var data = action switch
            {
                "get_show" => Custom.Length > 0 ? Custom : Show(body.RootElement.GetProperty("id").GetString()!),
                "get_slide" => Items[Selected].Slides is [var first, ..] ? JsonSerializer.Serialize(SlideJson(first)) : "null",
                _ => Slide.Length > 0 ? $"{{\"slide\":{Slide}}}" : $"{{\"slide\":{{\"id\":\"{Items[Item].Name}\",\"layout\":\"main\",\"index\":{Index}}}}}",
            };
            json = $"{{\"action\":\"{action}\",\"data\":{data}}}";
        }
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {Encoding.UTF8.GetByteCount(json)}\r\nConnection: keep-alive\r\n\r\n{json}"));
    }
}

public sealed class FreeShowTests : IDisposable
{
    private readonly FakeFreeShow _server = new();
    public void Dispose() => _server.Dispose();
    private FreeShowRemote Remote(string password = "") => new(SlideRemote.ParseAddress(SlideApp.FreeShow, _server.Address)!, password);

    [Theory]
    [InlineData(SlideApp.FreeShow, "192.168.1.20", "http://192.168.1.20:5506/")]
    [InlineData(SlideApp.ChurchSlides, "192.168.1.20", "http://192.168.1.20:8088/")]
    [InlineData(SlideApp.FreeShow, " http://booth-pc/ ", "http://booth-pc:5506/")]
    [InlineData(SlideApp.ChurchSlides, "booth-pc.local:5505", "http://booth-pc.local:5505/")]
    [InlineData(SlideApp.FreeShow, "", null)]
    [InlineData(SlideApp.FreeShow, null, null)]
    [InlineData(SlideApp.FreeShow, "booth pc", null)]
    [InlineData(SlideApp.FreeShow, "https://booth-pc", null)]
    [InlineData(SlideApp.FreeShow, "booth:notaport", null)]
    public void AddressesAreForgiving(SlideApp app, string? text, string? expected) => Assert.Equal(expected, SlideRemote.ParseAddress(app, text)?.ToString());

    [Fact]
    public async Task MovesAndDescribesSlides()
    {
        using var remote = Remote();
        var first = await remote.GetStateAsync();
        Assert.Null(first.Previous);
        Assert.Equal(("1  ·  Verse 1", "Amazing grace\nhow sweet"), (first.Current!.Heading, first.Current.Text));
        Assert.Equal(("2", "that saved a wretch"), (first.Next!.Heading, first.Next.Text));
        Assert.Equal("Sermon\nSlide 1 of 3", first.Label);
        var second = await remote.MoveAsync(true);
        Assert.Equal((first.Current, first.Next, "3"), (second.Previous, second.Current, second.Next!.Heading));
        Assert.Null((await remote.MoveAsync(true)).Next);
        await remote.MoveAsync(false);
        Assert.Equal(first.Key, (await remote.MoveAsync(false)).Key);
        Assert.Equal(4, _server.Moves);
    }

    [Fact]
    public async Task CardsFollowGroupsSkipsLoopsAndOtherOutputs()
    {
        _server.Slide = "{\"id\":\"x\",\"layout\":\"b\",\"index\":1}";
        _server.Custom = """
            {"name":"Song","settings":{"activeLayout":"a"},
             "slides":{"v":{"group":"Verse","items":[{"lines":[{"text":[{"value":"One {time} "},{"value":"line"}]}]}],"children":["v2",["v3"]]},
                       "v2":{"group":null,"items":[]},"v3":{"group":null,"items":[{"type":"timer"}]},"c":{"group":"Chorus","items":[]}},
             "layouts":{"a":{"slides":[{"id":"c"}]},
                        "b":{"slides":[{"id":"v","children":{"v3":{"disabled":true}}},{"id":"gone"},null,{"id":"c","end":true},{"id":"c","bindings":["other"]}]}}}
            """;
        using (var remote = Remote())
        {
            var state = await remote.GetStateAsync();
            Assert.Equal(("1  ·  Verse", "One  line"), (state.Previous!.Heading, state.Previous.Text));
            Assert.Equal("2  ·  Verse", state.Current!.Heading);
            Assert.Equal("4  ·  Chorus", state.Next!.Heading);
            Assert.Equal("Song\nSlide 2 of 5", state.Label);
        }
        _server.Slide = "{\"id\":\"x\",\"layout\":\"b\",\"index\":3}";
        using (var remote = Remote()) Assert.Equal("1  ·  Verse", (await remote.GetStateAsync()).Next!.Heading);
        _server.Custom = _server.Custom.Replace(",\"end\":true", "");
        using (var remote = Remote()) Assert.Null((await remote.GetStateAsync()).Next);
    }

    private void AddItems(params string[] names) =>
        _server.Items = [.. _server.Items, .. names.Select(n => (n, n.StartsWith('#') ? [] : new (string?, string)[] { (null, n + " words"), (null, "more") }))];

    [Fact]
    public async Task OnePressLeavesAShow()
    {
        AddItems("Song");
        _server.Index = 2;
        using var remote = Remote();
        await remote.GetStateAsync();
        Assert.Equal("Song\nSlide 1 of 2", (await remote.MoveAsync(true)).Label);
        Assert.Equal(2, _server.Moves);
        await remote.MoveAsync(true);
        Assert.Equal(3, _server.Moves);
        _server.Index = 0;
        await remote.GetStateAsync();
        Assert.Equal("Sermon\nSlide 3 of 3", (await remote.MoveAsync(false)).Label);
        Assert.Equal(5, _server.Moves);
    }

    [Fact]
    public async Task ASectionHeadingNeedsAnotherPress()
    {
        AddItems("#Heading", "Song");
        _server.Index = 2;
        using var remote = Remote();
        var before = await remote.GetStateAsync();
        var after = await remote.MoveAsync(true);
        Assert.Equal(before.Key, after.Key);
        Assert.Contains("Tap again", after.MoveHint);
        Assert.Equal(1, _server.Moves);
        Assert.Equal("Song\nSlide 1 of 2", (await remote.MoveAsync(true)).Label);
        Assert.Equal(3, _server.Moves);
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("last item")]
    [InlineData("unknown selection")]
    [InlineData("same show twice")]
    [InlineData("focus mode")]
    public async Task OtherwiseOnePressIsOneStep(string what)
    {
        if (what == "same show twice") _server.Items = [_server.Items[0], _server.Items[0]];
        else if (what != "last item") AddItems("Song");
        _server.Index = 2;
        _server.Locked = what == "locked";
        _server.DropSelection = what == "unknown selection";
        _server.FocusMode = what == "focus mode";
        using var remote = Remote();
        await remote.GetStateAsync();
        var after = await remote.MoveAsync(true);
        Assert.Equal(1, _server.Moves);
        Assert.StartsWith(what == "focus mode" ? "Song\nSlide 1" : "Sermon\nSlide 3", after.Label);
    }

    [Theory]
    [InlineData("{\"type\":\"pdf\",\"id\":\"a\",\"page\":2,\"pages\":10}", "Page 3 of 10", "")]
    [InlineData("{\"id\":\"temp\",\"tempItems\":[{\"lines\":[{\"text\":[{\"value\":\"In the beginning\"}]}]}]}", "Slide showing", "In the beginning")]
    [InlineData("null", "", null)]
    public async Task OtherKindsOfOutput(string slide, string label, string? text)
    {
        _server.Slide = slide;
        using var remote = Remote();
        var state = await remote.GetStateAsync();
        Assert.Equal((label, text), (state.Label, state.Current?.Text));
    }

    [Fact]
    public async Task ADroppedReplyIsNeverResent()
    {
        AddItems("Song");
        using var remote = Remote();
        await remote.GetStateAsync();
        _server.DropMoves = true;
        await Assert.ThrowsAsync<SlideRemoteException>(() => remote.MoveAsync(true));
        await Task.Delay(300);
        Assert.Equal(1, _server.Moves);
        // At the end of a show too, where a second step might otherwise follow.
        _server.Index = 2;
        await remote.GetStateAsync();
        await Assert.ThrowsAsync<SlideRemoteException>(() => remote.MoveAsync(true));
        await Task.Delay(300);
        Assert.Equal(2, _server.Moves);
    }

    [Fact]
    public async Task ProblemsAreExplained()
    {
        _server.Password = "gråce";
        using (var right = Remote(" gråce ")) Assert.NotNull((await right.GetStateAsync()).Current);
        using (var wrong = Remote("no")) Assert.Contains("password", (await Assert.ThrowsAsync<SlideRemoteException>(wrong.GetStateAsync)).Message);
        _server.Reply = "<html>";
        using (var other = Remote()) Assert.Contains("isn't FreeShow", (await Assert.ThrowsAsync<SlideRemoteException>(other.GetStateAsync)).Message);
        _server.Dispose();
        using (var gone = Remote()) Assert.Contains("reach", (await Assert.ThrowsAsync<SlideRemoteException>(gone.GetStateAsync)).Message);
    }
}

/// <summary>Reads the replies in ChurchSlides' docs/APP-API.md. The rest is tried on ChurchSlides itself.</summary>
public sealed class ChurchSlidesTests
{
    private const string Sample = """
        {
          "open": true, "presenting": true, "mode": "live", "screen": "normal", "revision": "k3f9-12",
          "previous": { "item": "a", "slide": "8", "show": "Sermon", "number": 8, "count": 9, "title": "Point 3", "text": "Grace is free" },
          "current":  { "item": "a", "slide": "9", "show": "Sermon", "number": 9, "count": 9, "title": "John 3:16", "text": "For God so loved…" },
          "next":     { "item": "b", "slide": "1", "show": "Closing Song", "number": 1, "count": 6, "title": "Verse 1", "text": "…" }, "new": 1
        }
        """;

    [Fact]
    public void ReadsTheState()
    {
        var (state, revision) = ChurchSlidesRemote.Read(Sample);
        Assert.Equal("k3f9-12", revision);
        Assert.Equal(new SlideCard("a/8", "Point 3", "Grace is free"), state.Previous);
        Assert.Equal(new SlideCard("a/9", "John 3:16", "For God so loved…"), state.Current);
        Assert.Equal(new SlideCard("b/1", "Verse 1", "…", OtherShow: "Closing Song"), state.Next);
        Assert.Equal(("Sermon\nSlide 9 of 9", "", true, true), (state.Label, state.Notice, state.CanGoBack, state.CanGoNext));
    }

    [Theory]
    [InlineData("{\"open\":false,\"presenting\":false,\"revision\":\"\"}", "No service is open")]
    [InlineData("{\"open\":true,\"presenting\":false}", "Not presenting")]
    [InlineData("{\"open\":true,\"presenting\":true,\"mode\":\"rehearse\",\"screen\":\"normal\"}", "Rehearsing")]
    [InlineData("{\"open\":true,\"presenting\":true,\"mode\":\"live\",\"screen\":\"black\"}", "The screen is black")]
    public void ExplainsWhenTheSlideIsNotShowing(string json, string notice)
    {
        var (state, _) = ChurchSlidesRemote.Read(json);
        Assert.Equal((notice, false, false), (state.Notice, state.CanGoBack, state.CanGoNext));
    }

    [Fact]
    public void RefusesOtherReplies() => Assert.Throws<SlideRemoteException>(() => ChurchSlidesRemote.Read("{\"status\":1}"));

    /// <summary>Set CHURCHSLIDES_ADDRESS and CHURCHSLIDES_PASSWORD to try a real one. It never moves the slides.</summary>
    [Fact]
    public async Task ReadsARealChurchSlides()
    {
        if (Environment.GetEnvironmentVariable("CHURCHSLIDES_ADDRESS") is not { Length: > 0 } address) return;
        using var remote = SlideRemote.Create(SlideApp.ChurchSlides, address, Environment.GetEnvironmentVariable("CHURCHSLIDES_PASSWORD") ?? "")!;
        var state = await remote.GetStateAsync();
        Assert.NotNull(state.Current);
        var picture = await remote.GetPictureAsync(state.Current);
        Assert.NotNull(picture);
        Assert.Same(picture, await remote.GetPictureAsync(state.Current));
    }
}
