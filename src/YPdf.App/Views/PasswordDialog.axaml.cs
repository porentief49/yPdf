using Avalonia.Controls;

namespace YPdf.App.Views;

/// <summary>Asks for the password of a protected PDF. Returns the password, or null when cancelled.</summary>
public partial class PasswordDialog : Window {
    public PasswordDialog() : this(string.Empty, false) {
    }

    public PasswordDialog(string fileName, bool wasWrongPassword) {
        InitializeComponent();
        Message.Text = $"{fileName} is protected by a password.";
        WrongPassword.IsVisible = wasWrongPassword;
        OkButton.Click += (_, _) => Close(Password.Text ?? string.Empty);
        CancelButton.Click += (_, _) => Close(null);
        Opened += (_, _) => Password.Focus();
    }
}
