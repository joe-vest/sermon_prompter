using System.Windows;
using SermonPrompter.Core;

namespace SermonPrompter.App;

public partial class FreeShowWindow : Window
{
    private const string BadAddress = "Enter a computer name or IP address, such as 192.168.1.20.";
    private readonly AppSettings _settings;

    public FreeShowWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        AddressBox.Text = settings.FreeShowAddress;
        PasswordBox.Text = settings.FreeShowPassword;
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (FreeShowRemote.ParseAddress(AddressBox.Text) is not { } address) { Result.Text = BadAddress; return; }
        TestButton.IsEnabled = false;
        Result.Text = "Connecting…";
        using var remote = new FreeShowRemote(address, PasswordBox.Text);
        try
        {
            var slide = await remote.GetSlideAsync();
            Result.Text = slide == null ? "Connected. No slide is showing." : $"Connected. Now showing: {slide.Label}";
        }
        catch (FreeShowException error)
        {
            Result.Text = $"{error.Message}. Check that FreeShow is open with its API turned on, that both computers are on the same network, and that the other computer's firewall allows FreeShow.";
        }
        TestButton.IsEnabled = true;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string address = AddressBox.Text.Trim();
        if (address.Length > 0 && FreeShowRemote.ParseAddress(address) == null) { Result.Text = BadAddress; return; }
        (_settings.FreeShowAddress, _settings.FreeShowPassword) = (address, PasswordBox.Text.Trim());
        DialogResult = true;
    }
}
