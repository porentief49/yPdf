using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using YPdf.App.Services;

namespace YPdf.App.Views;

public partial class AboutWindow : Window {
    public AboutWindow() {
        InitializeComponent();
        Assembly assembly = typeof(AboutWindow).Assembly;
        VersionLabel.Text = ReleaseInfo.VersionText(assembly.GetName().Version);
        ReleaseDateLabel.Text = ReleaseInfo.DateText(ReleaseInfo.GetReleaseDate(assembly));
    }

    private void OnRepositoryClick(object? sender, RoutedEventArgs e) => OpenLink("https://github.com/porentief49/yPdf");

    private void OnLicenseClick(object? sender, RoutedEventArgs e) => OpenLink("https://github.com/porentief49/yPdf/blob/main/LICENSE");

    private void OpenLink(string url) {
        try {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
            LinkError.IsVisible = false;
        } catch (Exception exception) when (exception is Win32Exception or InvalidOperationException) {
            LinkError.Text = $"Couldn't open link: {exception.Message}";
            LinkError.IsVisible = true;
        }
    }
}
