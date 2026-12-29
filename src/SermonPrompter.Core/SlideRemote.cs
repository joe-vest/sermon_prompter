using System.Text.Json.Serialization;

namespace SermonPrompter.Core;

[JsonConverter(typeof(JsonStringEnumConverter<SlideApp>))]
public enum SlideApp { Off, FreeShow, ChurchSlides }

/// <summary>One slide as shown on a card. OtherShow is set when it belongs to a different show from the current slide.</summary>
public sealed record SlideCard(string Id, string Heading, string Text, string OtherShow = "");

/// <summary>Where the slides are. The key changes whenever the projected slide does, including line-by-line reveals.</summary>
public sealed record SlideState(string Key, SlideCard? Previous, SlideCard? Current, SlideCard? Next, string Label)
{
    /// <summary>Something the preacher should know, such as a black screen.</summary>
    public string Notice { get; init; } = "";
    /// <summary>False only when a press is known to do nothing. A missing card may just mean the slide isn't known.</summary>
    public bool CanGoBack { get; init; } = true;
    public bool CanGoNext { get; init; } = true;
    /// <summary>After a move that didn't change the slide: why, if that's known.</summary>
    public string MoveHint { get; init; } = "";
}

/// <summary>A failure described in words that can be shown to the user.</summary>
public sealed class SlideRemoteException(string message) : Exception(message);

/// <summary>Moves the slides of a presentation app on another computer. Failures are SlideRemoteExceptions.</summary>
public interface ISlideRemote : IDisposable
{
    TimeSpan PollInterval { get; }
    Task<SlideState> GetStateAsync();
    /// <summary>Goes one slide on or back and returns the state afterwards. After a failure the move may still have happened.</summary>
    Task<SlideState> MoveAsync(bool next);
    /// <summary>The slide's picture as an image file, or null if there isn't one. Never fails.</summary>
    Task<byte[]?> GetPictureAsync(SlideCard card);
}

public static class SlideRemote
{
    /// <summary>The remote chosen in the settings, or null when slides are off or the address is unusable.</summary>
    public static ISlideRemote? Create(AppSettings settings) => settings.Slides switch
    {
        SlideApp.FreeShow => Create(SlideApp.FreeShow, settings.FreeShowAddress, settings.FreeShowPassword),
        SlideApp.ChurchSlides => Create(SlideApp.ChurchSlides, settings.ChurchSlidesAddress, settings.ChurchSlidesPassword),
        _ => null,
    };

    public static ISlideRemote? Create(SlideApp app, string? address, string password) => ParseAddress(app, address) switch
    {
        null => null,
        var uri when app == SlideApp.FreeShow => new FreeShowRemote(uri, password),
        var uri => new ChurchSlidesRemote(uri, password),
    };

    public static int DefaultPort(SlideApp app) => app == SlideApp.ChurchSlides ? 8088 : 5506;

    /// <summary>Accepts a computer name or IP address, with or without http:// and a port.</summary>
    public static Uri? ParseAddress(SlideApp app, string? text)
    {
        text = text?.Trim() ?? "";
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) text = text[7..];
        text = text.TrimEnd('/');
        if (text.Length == 0 || text.IndexOfAny(['/', '@', '?', '#', ' ']) >= 0) return null;
        if (!Uri.TryCreate($"http://{text}/", UriKind.Absolute, out var uri)) return null;
        return uri.IsDefaultPort ? new UriBuilder(uri) { Port = DefaultPort(app) }.Uri : uri;
    }

    /// <summary>
    /// .NET quietly resends a request when a kept-open connection turns out to be dead, which could move
    /// two slides. Using a new connection each time avoids that.
    /// </summary>
    internal static HttpClient NewClient(Uri address, TimeSpan? timeout) =>
        new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero, UseProxy = false, AllowAutoRedirect = false })
        { BaseAddress = address, Timeout = timeout ?? TimeSpan.FromSeconds(3) };
}
