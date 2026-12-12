using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using PdfX.Core.Model;

namespace PdfX.App.ViewModels;

/// <summary>One source PDF: its title bar and its page strip. While loading, it has no document yet.</summary>
public sealed partial class SourceCardViewModel : ViewModelBase {
    public SourceCardViewModel(MainViewModel owner, string loadingName) {
        Owner = owner;
        LoadingName = loadingName;
    }

    public MainViewModel Owner { get; }

    public string LoadingName { get; }

    public SourceDocument? Document { get; private set; }

    public ObservableCollection<SourcePageViewModel> Pages { get; } = new();

    public bool IsLoading => Document is null;

    /// <summary>Folder part of the path; "Attachment" for temporary copies.</summary>
    public string FolderText => Document is null ? string.Empty : Document.IsTemporaryCopy ? "Attachment  " : Document.Folder ?? string.Empty;

    public bool IsAttachment => Document?.IsTemporaryCopy == true;

    public string NameText => Document?.DisplayName ?? LoadingName;

    public string MetaText => Document is null
        ? "Loading…"
        : $"{Document.PageCount} {(Document.PageCount == 1 ? "page" : "pages")} · {FormatSize(Document.FileSize)}";

    public string Tooltip => Document is null
        ? LoadingName
        : Document.IsTemporaryCopy
            ? $"{Document.DisplayName}\nDropped from another app. pdf-x works on a temporary copy."
            : Document.FullDisplayPath;

    public double StripHeight => SourcePageViewModel.BaseHeight * Owner.Zoom;

    [ObservableProperty]
    public partial bool IsHighlighted { get; set; }

    internal void SetDocument(SourceDocument document) {
        Document = document;
        for (int i = 0; i < document.PageCount; i++) {
            Pages.Add(new SourcePageViewModel(this, document, i));
        }

        OnPropertyChanged(string.Empty);
    }

    internal void OnZoomChanged() {
        OnPropertyChanged(nameof(StripHeight));
        foreach (SourcePageViewModel page in Pages) {
            page.OnZoomChanged();
        }
    }

    private static string FormatSize(long bytes) => bytes switch {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => string.Format(CultureInfo.CurrentCulture, "{0:0} KB", bytes / 1024.0),
        _ => string.Format(CultureInfo.CurrentCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0)),
    };
}
