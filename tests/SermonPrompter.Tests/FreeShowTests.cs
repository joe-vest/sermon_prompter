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
    public readonly (string? Group, string Text)[] Slides = [("Verse 1", "Amazing grace\nhow sweet"), (null, "\nthat saved a wretch"), ("", "")];
    public volatile int Index;
    public volatile bool Locked, DropMoves;
    public volatile string Password = "", Slide = "", Reply = "";
    public int Moves;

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
            if (!Locked) Index = Math.Clamp(Index + (action == "next_slide" ? 1 : -1), 0, Slides.Length - 1);
            if (DropMoves) return;
            status = "204 No Content";
        }
        else
        {
            var data = action switch
            {
                "get_output_group_name" => JsonSerializer.Serialize(Slides[Index].Group ?? ""),
                "get_output_slide_text" => JsonSerializer.Serialize(Slides[Index].Text),
                _ => Slide.Length > 0 ? $"{{\"slide\":{Slide}}}" : $"{{\"slide\":{{\"id\":\"x\",\"index\":{Index}}}}}",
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
    private FreeShowRemote Remote(string password = "") => new(FreeShowRemote.ParseAddress(_server.Address)!, password);

    [Theory]
    [InlineData("192.168.1.20", "http://192.168.1.20:5506/")]
    [InlineData(" http://booth-pc/ ", "http://booth-pc:5506/")]
    [InlineData("booth-pc.local:5505", "http://booth-pc.local:5505/")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("booth pc", null)]
    [InlineData("https://booth-pc", null)]
    [InlineData("booth:notaport", null)]
    public void AddressesAreForgiving(string? text, string? expected) => Assert.Equal(expected, FreeShowRemote.ParseAddress(text)?.ToString());

    [Fact]
    public async Task MovesAndNamesSlides()
    {
        using var remote = Remote();
        var first = await remote.GetSlideAsync();
        Assert.Equal("Slide 1  ·  Verse 1  ·  Amazing grace", first!.Label);
        await remote.MoveAsync(true);
        Assert.Equal("Slide 2  ·  that saved a wretch", (await remote.GetSlideAsync())!.Label);
        await remote.MoveAsync(true);
        Assert.Equal("Slide 3", (await remote.GetSlideAsync())!.Label);
        await remote.MoveAsync(false);
        await remote.MoveAsync(false);
        Assert.Equal(first, await remote.GetSlideAsync());
        Assert.Equal(4, _server.Moves);
    }

    [Theory]
    [InlineData("{\"type\":\"pdf\",\"id\":\"a\",\"page\":2,\"pages\":10}", "Page 3 of 10")]
    [InlineData("{\"id\":\"temp\",\"tempItems\":[]}", "")]
    [InlineData("null", null)]
    public async Task OtherKindsOfOutput(string slide, string? label)
    {
        _server.Slide = slide;
        using var remote = Remote();
        Assert.Equal(label, (await remote.GetSlideAsync())?.Label);
    }

    [Fact]
    public async Task ADroppedReplyIsNeverResent()
    {
        using var remote = Remote();
        await remote.GetSlideAsync();
        _server.DropMoves = true;
        await Assert.ThrowsAsync<FreeShowException>(() => remote.MoveAsync(true));
        await Task.Delay(300);
        Assert.Equal(1, _server.Moves);
    }

    [Fact]
    public async Task ProblemsAreExplained()
    {
        _server.Password = "gråce";
        using (var right = Remote(" gråce ")) Assert.NotNull(await right.GetSlideAsync());
        using (var wrong = Remote("no")) Assert.Contains("password", (await Assert.ThrowsAsync<FreeShowException>(wrong.GetSlideAsync)).Message);
        _server.Reply = "<html>";
        using (var other = Remote()) Assert.Contains("isn't FreeShow", (await Assert.ThrowsAsync<FreeShowException>(other.GetSlideAsync)).Message);
        _server.Dispose();
        using (var gone = Remote()) Assert.Contains("reach", (await Assert.ThrowsAsync<FreeShowException>(gone.GetSlideAsync)).Message);
    }
}
