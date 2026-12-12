using System.Diagnostics;

namespace PdfX.App.Services;

/// <summary>Opens files and folders with Windows Explorer.</summary>
public static class Shell {
    public static void Open(string path) => Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void ShowInFolder(string path) => Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private static void Start(ProcessStartInfo info) {
        try {
            Process.Start(info)?.Dispose();
        } catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException) {
        }
    }
}
