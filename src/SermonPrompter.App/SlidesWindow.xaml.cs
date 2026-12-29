using System.Windows;
using SermonPrompter.Core;

namespace SermonPrompter.App;

/// <summary>Chooses the app that shows the slides, and how to reach it. Each app keeps its own address and password.</summary>
public partial class SlidesWindow : Window
{
    private const string BadAddress = "Enter a computer name or IP address, such as 192.168.1.20.";
    private readonly AppSettings _settings;
    private readonly Dictionary<SlideApp, (string Address, string Password)> _details;
    private SlideApp _app;

    public SlidesWindow(AppSettings settings)
    {
        _settings = settings;
        _details = new()
        {
            [SlideApp.FreeShow] = (settings.FreeShowAddress, settings.FreeShowPassword),
            [SlideApp.ChurchSlides] = (settings.ChurchSlidesAddress, settings.ChurchSlidesPassword),
        };
        InitializeComponent();
        (settings.Slides switch { SlideApp.FreeShow => FreeShowChoice, SlideApp.ChurchSlides => ChurchSlidesChoice, _ => OffChoice }).IsChecked = true;
    }

    private void KeepDetails()
    {
        if (_app != SlideApp.Off) _details[_app] = (AddressBox.Text.Trim(), PasswordBox.Text);
    }

    private void App_Checked(object sender, RoutedEventArgs e)
    {
        KeepDetails();
        _app = sender == FreeShowChoice ? SlideApp.FreeShow : sender == ChurchSlidesChoice ? SlideApp.ChurchSlides : SlideApp.Off;
        Details.Visibility = TestButton.Visibility = _app == SlideApp.Off ? Visibility.Collapsed : Visibility.Visible;
        Result.Text = "";
        if (_app == SlideApp.Off) return;

        (AddressBox.Text, PasswordBox.Text) = _details[_app];
        bool freeShow = _app == SlideApp.FreeShow;
        Help.Text = freeShow
            ? "In FreeShow, go to Settings, then Connection, and turn on API."
            : "In ChurchSlides, go to Settings, then This computer. Turn on the phone remote and set an App password.";
        AddressLabel.Text = $"{_app} computer (name or IP address)";
        PasswordLabel.Text = freeShow ? "Password, if you set one for the API" : "App password";
        PortHint.Text = $"Port {SlideRemote.DefaultPort(_app)} is used unless you add another to the address, like 192.168.1.20:{SlideRemote.DefaultPort(_app)}.";
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        var app = _app;
        using var remote = SlideRemote.Create(app, AddressBox.Text, PasswordBox.Text);
        if (remote == null) { Result.Text = BadAddress; return; }
        TestButton.IsEnabled = false;
        Result.Text = "Connecting…";
        string result;
        try
        {
            var state = await remote.GetStateAsync();
            result = string.Join(". ", new[] { "Connected", state.Notice, state.Label.Replace("\n", ", ") }.Where(s => s.Length > 0)) + ".";
        }
        catch (SlideRemoteException error)
        {
            string on = app == SlideApp.FreeShow ? "its API turned on" : "its phone remote turned on";
            result = $"{error.Message}. Check that {app} is open with {on}, that both computers are on the same network, and that the other computer's firewall allows {app}.";
        }
        // The answer is only about the app it was asked of.
        if (app == _app) Result.Text = result;
        TestButton.IsEnabled = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        KeepDetails();
        if (_app != SlideApp.Off && SlideRemote.ParseAddress(_app, AddressBox.Text) == null) { Result.Text = BadAddress; return; }
        _settings.Slides = _app;
        (_settings.FreeShowAddress, _settings.FreeShowPassword) = _details[SlideApp.FreeShow];
        (_settings.ChurchSlidesAddress, _settings.ChurchSlidesPassword) = _details[SlideApp.ChurchSlides];
        DialogResult = true;
    }
}
