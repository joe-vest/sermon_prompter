using System.Windows;
using System.Windows.Threading;
using SermonPrompter.Core;

namespace SermonPrompter.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnError;
        var window = new MainWindow(AppPaths.FromEnvironment());
        MainWindow = window;
        window.Show();
        window.OpenAtStartup(e.Args.FirstOrDefault());
    }

    private static int _errors;

    // An unexpected error should never close the app mid-sermon: log it, save, and carry on.
    private void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (Current.MainWindow is not MainWindow { IsLoaded: true } window || ++_errors > 20) return;
        e.Handled = true;
        window.HandleError(e.Exception);
    }
}

/// <summary>Where sermons and settings live. SERMONPROMPTER_HOME redirects both, for testing.</summary>
public sealed record AppPaths(string Sermons, string Settings)
{
    public static AppPaths FromEnvironment() =>
        Environment.GetEnvironmentVariable("SERMONPROMPTER_HOME") is { Length: > 0 } home
            ? new(Path.Combine(home, "Sermons"), Path.Combine(home, "settings.json"))
            : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sermons"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SermonPrompter", "settings.json"));

    public string Log => Path.Combine(Path.GetDirectoryName(Settings)!, "errors.log");
}
