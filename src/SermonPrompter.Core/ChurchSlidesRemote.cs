using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SermonPrompter.Core;

/// <summary>Moves ChurchSlides' slides, through the app API described in its docs/APP-API.md.</summary>
public sealed class ChurchSlidesRemote : ISlideRemote
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _pictureTurns = new(2);
    private readonly Dictionary<string, Picture> _pictures = [];
    private string _revision = "";

    private sealed record Picture(string Revision, EntityTagHeaderValue? Tag, byte[]? Bytes);
    private sealed record Slide(string Item, string SlideId, string Show, int Number, int Count, string Title, string Text)
    {
        public string Id => $"{Item}/{SlideId}";
    }
    private sealed record State(bool Open, bool Presenting, string? Mode, string? Screen, string? Revision,
        JsonElement Previous, JsonElement Current, JsonElement Next);

    public ChurchSlidesRemote(Uri address, string password, TimeSpan? timeout = null)
    {
        _client = SlideRemote.NewClient(address, timeout);
        // ChurchSlides accepts any password, so spaces at the ends count.
        _client.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + password)));
    }

    public void Dispose() => _client.Dispose();

    public TimeSpan PollInterval => TimeSpan.FromSeconds(1);

    public Task<SlideState> GetStateAsync() => SendAsync(HttpMethod.Get, "api/app/state");

    /// <summary>Sends one step, never repeating it. The answer is where it landed.</summary>
    public Task<SlideState> MoveAsync(bool next) => SendAsync(HttpMethod.Post, next ? "api/app/next" : "api/app/previous");

    private async Task<SlideState> SendAsync(HttpMethod method, string path)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            using var response = await _client.SendAsync(request);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.Unauthorized: throw new SlideRemoteException("Wrong ChurchSlides password, or none is set there");
                case HttpStatusCode.Forbidden: throw new SlideRemoteException("ChurchSlides only accepts computers on its own network");
                case HttpStatusCode.InternalServerError: throw new SlideRemoteException("ChurchSlides had a problem");
                default: throw NotChurchSlides();
            }
            var (state, revision) = Read(await response.Content.ReadAsStringAsync());
            _revision = revision;
            return state;
        }
        catch (JsonException) { throw NotChurchSlides(); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            throw new SlideRemoteException("Can't reach ChurchSlides");
        }
    }

    internal static (SlideState State, string Revision) Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        // Every state says whether a Service is open, so anything without that came from something else.
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("open", out _)) throw NotChurchSlides();
        var state = document.RootElement.Deserialize<State>(Options)!;
        Slide? previous = ReadSlide(state.Previous), current = ReadSlide(state.Current), next = ReadSlide(state.Next);

        string notice = !state.Open ? "No service is open"
            : !state.Presenting ? "Not presenting"
            : state.Screen switch
            {
                null or "" or "normal" => state.Mode == "rehearse" ? "Rehearsing" : "",
                "black" => "The screen is black",
                "clear" => "The screen is clear",
                "logo" => "The logo is showing",
                _ => "The screen isn't showing the slide",
            };
        string label = current == null ? "" : $"{current.Show}\nSlide {current.Number} of {current.Count}".Trim();
        return (new SlideState(current?.Id ?? "", Card(previous, current), Card(current, current), Card(next, current), label)
        {
            Notice = notice,
            CanGoBack = state.Presenting && previous != null,
            CanGoNext = state.Presenting && next != null,
        }, state.Revision ?? "");
    }

    private static Slide? ReadSlide(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return null;
        string Words(string name) => json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        int Number(string name) => json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
        return new(Words("item"), Words("slide"), Words("show"), Number("number"), Number("count"), Words("title"), Words("text"));
    }

    private static SlideCard? Card(Slide? slide, Slide? current) => slide == null ? null
        : new(slide.Id, slide.Title, slide.Text, current != null && slide.Item != current.Item ? slide.Show : "");

    public async Task<byte[]?> GetPictureAsync(SlideCard card)
    {
        string revision = _revision;
        // The revision can be empty for a moment while ChurchSlides starts.
        if (revision.Length == 0) return null;
        var known = _pictures.GetValueOrDefault(card.Id);
        if (known?.Revision == revision) return known.Bytes;

        await _pictureTurns.WaitAsync();
        try
        {
            // Another request may have fetched it while this one waited.
            known = _pictures.GetValueOrDefault(card.Id);
            if (known?.Revision == revision) return known.Bytes;
            using var request = new HttpRequestMessage(HttpMethod.Get, $"api/app/slides/{card.Id}/medium.jpg");
            if (known?.Tag != null) request.Headers.IfNoneMatch.Add(known.Tag);
            using var response = await _client.SendAsync(request);
            var picture = response.StatusCode switch
            {
                HttpStatusCode.NotModified when known != null => known with { Revision = revision },
                HttpStatusCode.OK => new Picture(revision, response.Headers.ETag, await response.Content.ReadAsByteArrayAsync()),
                // No picture for this slide. Its words are shown instead, until the slides change.
                _ => new Picture(revision, null, null),
            };
            _pictures[card.Id] = picture;
            return picture.Bytes;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            return known?.Bytes;
        }
        finally { _pictureTurns.Release(); }
    }

    private static SlideRemoteException NotChurchSlides() => new("That address isn't ChurchSlides");
}
