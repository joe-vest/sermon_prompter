using System.Net.Http.Json;
using System.Text.Json;

namespace SermonPrompter.Core;

/// <summary>What FreeShow is projecting. The key changes whenever the output does, including line-by-line reveals.</summary>
public sealed record SlideInfo(string Key, string Label);

/// <summary>A failure described in words that can be shown to the user.</summary>
public sealed class FreeShowException(string message) : Exception(message);

/// <summary>Moves FreeShow's slides over the network, through the API in its connection settings.</summary>
public sealed class FreeShowRemote : IDisposable
{
    private const int DefaultPort = 5506;
    private readonly HttpClient _client;
    private readonly string _password;
    private SlideInfo? _last;

    public FreeShowRemote(Uri address, string password, TimeSpan? timeout = null)
    {
        _password = password.Trim();
        // .NET quietly resends a request when a kept-open connection turns out to be dead, which could move
        // two slides. Using a new connection each time avoids that.
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero, UseProxy = false, AllowAutoRedirect = false };
        _client = new HttpClient(handler) { BaseAddress = address, Timeout = timeout ?? TimeSpan.FromSeconds(3) };
    }

    public void Dispose() => _client.Dispose();

    /// <summary>Accepts a computer name or IP address, with or without http:// and a port.</summary>
    public static Uri? ParseAddress(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) text = text[7..];
        text = text.TrimEnd('/');
        if (text.Length == 0 || text.IndexOfAny(['/', '@', '?', '#', ' ']) >= 0) return null;
        if (!Uri.TryCreate($"http://{text}/", UriKind.Absolute, out var uri)) return null;
        return uri.IsDefaultPort ? new UriBuilder(uri) { Port = DefaultPort }.Uri : uri;
    }

    /// <summary>Sends one step, never repeating it. FreeShow accepts it even if nothing can move.</summary>
    public Task MoveAsync(bool next) => SendAsync(next ? "next_slide" : "previous_slide");

    /// <summary>The slide being projected, or null if there isn't one.</summary>
    public async Task<SlideInfo?> GetSlideAsync()
    {
        using var reply = await SendAsync("get_output") ?? throw new FreeShowException("FreeShow didn't answer");
        if (!reply.RootElement.TryGetProperty("data", out var output)) throw NotFreeShow();
        if (output.ValueKind != JsonValueKind.Object || !output.TryGetProperty("slide", out var slide) || slide.ValueKind != JsonValueKind.Object)
            return _last = null;

        string key = slide.GetRawText();
        if (_last?.Key == key) return _last;
        return _last = new SlideInfo(key, await DescribeAsync(slide));
    }

    private async Task<string> DescribeAsync(JsonElement slide)
    {
        if (Number(slide, "page") is { } page) return $"Page {page + 1}" + (Number(slide, "pages") is { } pages ? $" of {pages}" : "");
        if (Number(slide, "index") is not { } index) return "";
        string group = await TextAsync("get_output_group_name");
        string first = (await TextAsync("get_output_slide_text")).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return string.Join("  ·  ", new[] { $"Slide {index + 1}", group.Trim(), first }.Where(s => s.Length > 0));
    }

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;

    // The name is a convenience, so failing to get it must not look like a lost connection.
    private async Task<string> TextAsync(string action)
    {
        try
        {
            using var reply = await SendAsync(action);
            return reply != null && reply.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String ? data.GetString()! : "";
        }
        catch (FreeShowException) { return ""; }
    }

    private async Task<JsonDocument?> SendAsync(string action)
    {
        try
        {
            var body = new Dictionary<string, string> { ["action"] = action };
            if (_password.Length > 0) body["auth"] = _password;
            using var content = JsonContent.Create(body);
            await content.LoadIntoBufferAsync();
            using var response = await _client.PostAsync("", content);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) throw new FreeShowException("Wrong FreeShow password");
            if (!response.IsSuccessStatusCode) throw NotFreeShow();
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return null;
            var reply = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (reply.RootElement.ValueKind == JsonValueKind.Object) return reply;
            reply.Dispose();
            throw NotFreeShow();
        }
        catch (JsonException) { throw NotFreeShow(); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            throw new FreeShowException("Can't reach FreeShow");
        }
    }

    private static FreeShowException NotFreeShow() => new("That address isn't FreeShow's API");
}
