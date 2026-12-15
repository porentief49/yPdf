using Avalonia.Controls;

namespace YPdf.App.Views;

public partial class ReplaceFilesDialog : Window {
    public ReplaceFilesDialog() : this(Array.Empty<string>()) {
    }

    public ReplaceFilesDialog(IReadOnlyList<string> paths) {
        InitializeComponent();
        Files.Text = string.Join(Environment.NewLine, paths);
        CancelButton.Click += (_, _) => Close(false);
        ReplaceButton.Click += (_, _) => Close(true);
    }
}
