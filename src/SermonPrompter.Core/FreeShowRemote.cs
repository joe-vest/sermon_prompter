using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SermonPrompter.Core;

/// <summary>Moves FreeShow's slides over the network, through the API in its connection settings.</summary>
public sealed partial class FreeShowRemote : ISlideRemote
{
    private const int Attempts = 5;
    private static readonly TimeSpan LookAgain = TimeSpan.FromMilliseconds(120), Settle = TimeSpan.FromMilliseconds(250), ShowLifetime = TimeSpan.FromSeconds(30);
    private readonly HttpClient _client;
    private readonly string _password;
    private SlideState? _last;
    private (string Id, DateTime Read, JsonElement? Data) _show = ("", default, null);

    public FreeShowRemote(Uri address, string password, TimeSpan? timeout = null)
    {
        _password = password.Trim();
        _client = SlideRemote.NewClient(address, timeout);
    }

    public void Dispose() => _client.Dispose();

    public TimeSpan PollInterval => TimeSpan.FromSeconds(2);

    /// <summary>
    /// Sends one step, never repeating it if the answer is lost. FreeShow accepts a step even if nothing can move, and doesn't
    /// say what happened, so this looks at what it's showing afterwards.
    /// <para>At the end of a show, FreeShow's first step only selects the next item, and it takes a second to show it. The second
    /// is sent only when all of this is certain: the slide hasn't changed, and a different show, with slides, has just been
    /// selected. Anything else is left for the user to press again.</para>
    /// </summary>
    public async Task<SlideState> MoveAsync(bool next)
    {
        var before = _last ?? await GetStateAsync();
        // Within a show the step just moves, so there's no need to ask what is selected.
        bool leaving = (next ? before.Next : before.Previous) == null;
        var selected = leaving ? await SelectedAsync() : null;

        await StepAsync(next);
        bool mayStepAgain = selected != null;
        string hint = "";
        for (int attempt = 0; attempt < Attempts; attempt++)
        {
            await Task.Delay(LookAgain);
            var now = await GetStateAsync();
            if (now.Key != before.Key) return now;
            if (!mayStepAgain || await SelectedAsync() is not { } moved || moved == selected) continue;

            mayStepAgain = false;
            if (moved.Length == 0) { hint = "Tap again to show the next item"; continue; }
            // In focus mode FreeShow shows the new item by itself a moment after selecting it.
            await Task.Delay(Settle);
            now = await GetStateAsync();
            if (now.Key != before.Key) return now;
            await StepAsync(next);
            attempt = -1;
        }
        return _last! with { MoveHint = hint };
    }

    private async Task StepAsync(bool next) { using var _ = await SendAsync(next ? "next_slide" : "previous_slide"); }

    /// <summary>Stands for the show selected in FreeShow: its first slide. Empty if the selected item isn't a show with slides; null if unknown.</summary>
    private async Task<string?> SelectedAsync()
    {
        try
        {
            using var reply = await SendAsync("get_slide");
            if (reply == null || !reply.RootElement.TryGetProperty("data", out var slide)) return null;
            // FreeShow notes the text size it worked out inside the slide, which would make the same slide look like another.
            return slide.ValueKind == JsonValueKind.Object ? AutoSize().Replace(slide.GetRawText(), "") : "";
        }
        catch (SlideRemoteException) { return null; }
    }

    public async Task<SlideState> GetStateAsync()
    {
        using var reply = await SendAsync("get_output") ?? throw new SlideRemoteException("FreeShow didn't answer");
        if (!reply.RootElement.TryGetProperty("data", out var output)) throw NotFreeShow();
        if (output.ValueKind != JsonValueKind.Object || !output.TryGetProperty("slide", out var slide) || slide.ValueKind != JsonValueKind.Object)
            return _last = new SlideState("", null, null, null, "") { Notice = "No slide showing" };
        return _last = await DescribeAsync(slide);
    }

    private async Task<SlideState> DescribeAsync(JsonElement slide)
    {
        string key = slide.GetRawText();
        string id = Text(slide, "id"), type = Text(slide, "type");
        if (Number(slide, "page") is { } page)
        {
            string label = $"Page {page + 1}" + (Number(slide, "pages") is { } pages ? $" of {pages}" : "");
            return new(key, null, new(key, label, Text(slide, "name")), null, label);
        }
        // Bible verses shown straight from FreeShow's drawer carry their own words.
        if (slide.TryGetProperty("tempItems", out _)) return new(key, null, new(key, "", Words(slide, "tempItems")), null, "Slide showing");
        if (type is not ("" or "show") || Number(slide, "index") is not { } index) return new(key, null, null, null, "Slide showing");

        if (await ShowAsync(id) is not { } show) return new(key, null, new(key, $"Slide {index + 1}", ""), null, $"Slide {index + 1}");
        var cards = Cards(show, id, Text(slide, "layout"));
        string place = index >= 0 && index < cards.Count ? $"Slide {index + 1} of {cards.Count}" : $"Slide {index + 1}";
        return new(key, Beside(cards, index, -1), index >= 0 && index < cards.Count ? cards[index].Card : null, Beside(cards, index, 1),
            $"{Text(show, "name")}\n{place}".Trim());
    }

    /// <summary>The slide FreeShow would go to, or null if that's outside the show or can't be told.</summary>
    private static SlideCard? Beside(List<Entry> cards, int index, int step)
    {
        if (index < 0 || index >= cards.Count) return null;
        // A slide can be set to loop back to the start.
        int i = step > 0 && cards[index].Loops ? 0 : index + step;
        while (i >= 0 && i < cards.Count && cards[i].Skipped) i += step;
        return i >= 0 && i < cards.Count && !cards[i].Bound ? cards[i].Card : null;
    }

    private sealed record Entry(SlideCard Card, bool Skipped, bool Loops, bool Bound);

    /// <summary>The slides in the order FreeShow plays them: each group's first slide, then the others in the group.</summary>
    private static List<Entry> Cards(JsonElement show, string showId, string layoutId)
    {
        var entries = new List<Entry>();
        if (layoutId.Length == 0 && Child(show, "settings") is { } settings) layoutId = Text(settings, "activeLayout");
        if (Child(show, "slides") is not { } slides || Child(show, "layouts") is not { } layouts || Child(layouts, layoutId) is not { } layout
            || !layout.TryGetProperty("slides", out var order) || order.ValueKind != JsonValueKind.Array) return entries;

        void Add(string id, JsonElement? data, string group)
        {
            bool Has(string name) => data is { } d && d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            bool bound = data is { } b && b.TryGetProperty("bindings", out var bindings) && bindings.ValueKind == JsonValueKind.Array && bindings.GetArrayLength() > 0;
            string heading = $"{entries.Count + 1}" + (group.Length > 0 ? $"  ·  {group}" : "");
            entries.Add(new(new($"{showId}/{layoutId}/{entries.Count}", heading, Words(Child(slides, id)!.Value, "items")), Has("disabled"), Has("end"), bound));
        }

        foreach (var place in order.EnumerateArray())
        {
            if (place.ValueKind != JsonValueKind.Object || Child(slides, Text(place, "id")) is not { } parent) continue;
            string group = Text(parent, "group").Trim();
            Add(Text(place, "id"), place, group);
            if (!parent.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array) continue;
            // Some old shows keep the children in an array inside the array.
            foreach (var child in children.EnumerateArray().SelectMany(c => c.ValueKind == JsonValueKind.Array ? c.EnumerateArray().ToArray() : [c]))
                if (child.ValueKind == JsonValueKind.String && Child(slides, child.GetString()!) != null)
                    Add(child.GetString()!, Child(place, "children") is { } data ? Child(data, child.GetString()!) : null, group);
        }
        return entries;
    }

    // Failing to read the show only costs the words on the cards, so it must not look like a lost connection.
    private async Task<JsonElement?> ShowAsync(string id)
    {
        if (id.Length == 0) return null;
        if (_show.Id == id && DateTime.UtcNow - _show.Read < ShowLifetime) return _show.Data;
        JsonElement? data = _show.Id == id ? _show.Data : null;
        try
        {
            using var reply = await SendAsync("get_show", id);
            if (reply != null && Child(reply.RootElement, "data") is { } show) data = show.Clone();
        }
        catch (SlideRemoteException) { }
        _show = (id, DateTime.UtcNow, data);
        return data;
    }

    private static JsonElement? Child(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : null;

    /// <summary>The words in a list of FreeShow's text boxes, without blank lines or its {placeholders}.</summary>
    private static string Words(JsonElement element, string name)
    {
        static IEnumerable<JsonElement> List(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];
        var lines = List(element, name).SelectMany(item => List(item, "lines"))
            .Select(line => string.Concat(List(line, "text").Where(t => t.ValueKind == JsonValueKind.Object).Select(t => Text(t, "value"))));
        return string.Join('\n', lines.SelectMany(l => Placeholder().Replace(l, "").Replace("<br>", "\n").Replace("[_VB]", "\n").Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0));
    }

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@",?""autoFontSize"":[\d.]+")]
    private static partial Regex AutoSize();

    /// <summary>FreeShow can draw its slides, but takes several seconds for each, so the cards show words instead.</summary>
    public Task<byte[]?> GetPictureAsync(SlideCard card) => Task.FromResult<byte[]?>(null);

    private async Task<JsonDocument?> SendAsync(string action, string? id = null)
    {
        try
        {
            var body = new Dictionary<string, string> { ["action"] = action };
            if (id != null) body["id"] = id;
            if (_password.Length > 0) body["auth"] = _password;
            using var content = JsonContent.Create(body);
            await content.LoadIntoBufferAsync();
            using var response = await _client.PostAsync("", content);
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) throw new SlideRemoteException("Wrong FreeShow password");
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
            throw new SlideRemoteException("Can't reach FreeShow");
        }
    }

    private static SlideRemoteException NotFreeShow() => new("That address isn't FreeShow's API");
}
