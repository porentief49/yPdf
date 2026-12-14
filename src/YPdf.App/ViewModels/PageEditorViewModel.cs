using System.Collections.Immutable;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YPdf.Core.Model;

namespace YPdf.App.ViewModels;

public enum EditorTool {
    Select,
    Text,
    Line,
    Arrow,
    Box,
    Ellipse,
    Freehand,
}

public sealed record ColorSwatch(string Name, uint Argb) {
    public bool IsTransparent => (Argb >> 24) == 0;

    public IBrush Brush => IsTransparent ? Brushes.Transparent : new SolidColorBrush(Color.FromUInt32(Argb));
}

public sealed partial class PageEditorViewModel : ViewModelBase {
    private readonly Stack<ImmutableArray<PageMarkup>> _undo = new();
    private readonly Stack<ImmutableArray<PageMarkup>> _redo = new();
    private bool _syncingStyle;

    public static IReadOnlyList<ColorSwatch> InkSwatches { get; } = [
        new("Black", 0xFF000000),
        new("Slate", 0xFF303B53),
        new("Red", 0xFFD9534F),
        new("Violet", 0xFF5B51E5),
        new("Blue", 0xFF2B6CB0),
        new("Green", 0xFF2F9E6A),
        new("Orange", 0xFFD97706),
        new("White", 0xFFFFFFFF),
    ];

    public static IReadOnlyList<ColorSwatch> FillSwatches { get; } = [
        new("None", 0x00000000),
        new("White", 0xFFFFFFFF),
        new("Yellow", 0x66FEF08A),
        new("Red", 0x33D9534F),
        new("Violet", 0x335B51E5),
        new("Blue", 0x332B6CB0),
        new("Green", 0x332F9E6A),
        new("Black", 0xFF000000),
    ];

    public static IReadOnlyList<double> StrokeWidths { get; } = [1.0, 2.0, 4.0, 6.0];

    public static IReadOnlyList<string> FontFamilies { get; } = ["Segoe UI", "Arial", "Consolas", "Times New Roman"];

    public static IReadOnlyList<double> FontSizes { get; } = [10.0, 12.0, 14.0, 18.0, 24.0, 32.0];

    public PageEditorViewModel(OutputPage entry, SourceDocument document) {
        PageId = entry.Id;
        Document = document;
        PageIndex = entry.Page.PageIndex;
        Rotation = entry.Page.Rotation;
        PageSize = document.PageSizes[PageIndex];
        Markups = entry.Markups;
    }

    public Guid PageId { get; }

    public SourceDocument Document { get; }

    public int PageIndex { get; }

    public int Rotation { get; }

    public PageSize PageSize { get; }

    public bool IsSideways => Rotation is 90 or 270;

    public double DisplayWidthPoints => IsSideways ? PageSize.Height : PageSize.Width;

    public double DisplayHeightPoints => IsSideways ? PageSize.Width : PageSize.Height;

    public double UnrotatedWidthPoints => PageSize.Width;

    [ObservableProperty]
    public partial Bitmap? PageImage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectTool))]
    [NotifyPropertyChangedFor(nameof(IsTextTool))]
    [NotifyPropertyChangedFor(nameof(IsLineTool))]
    [NotifyPropertyChangedFor(nameof(IsArrowTool))]
    [NotifyPropertyChangedFor(nameof(IsBoxTool))]
    [NotifyPropertyChangedFor(nameof(IsEllipseTool))]
    [NotifyPropertyChangedFor(nameof(IsFreehandTool))]
    public partial EditorTool ActiveTool { get; set; } = EditorTool.Select;

    public bool IsSelectTool => ActiveTool == EditorTool.Select;
    public bool IsTextTool => ActiveTool == EditorTool.Text;
    public bool IsLineTool => ActiveTool == EditorTool.Line;
    public bool IsArrowTool => ActiveTool == EditorTool.Arrow;
    public bool IsBoxTool => ActiveTool == EditorTool.Box;
    public bool IsEllipseTool => ActiveTool == EditorTool.Ellipse;
    public bool IsFreehandTool => ActiveTool == EditorTool.Freehand;

    [ObservableProperty]
    public partial ImmutableArray<PageMarkup> Markups { get; set; }

    [ObservableProperty]
    public partial Guid? SelectedMarkupId { get; set; }

    [ObservableProperty]
    public partial Guid? EditingMarkupId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InkBrush))]
    public partial uint InkColor { get; set; } = PageMarkup.DefaultInkColor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillBrush))]
    [NotifyPropertyChangedFor(nameof(IsFillTransparent))]
    public partial uint FillColor { get; set; } = PageMarkup.DefaultFillColor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StrokeWidthText))]
    public partial double StrokeWidth { get; set; } = PageMarkup.DefaultStrokeWidth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FontLabel))]
    public partial string FontFamily { get; set; } = PageMarkup.DefaultFontFamily;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FontLabel))]
    public partial double FontSize { get; set; } = PageMarkup.DefaultFontSize;

    public IBrush InkBrush => new SolidColorBrush(Color.FromUInt32(InkColor));

    public bool IsFillTransparent => (FillColor >> 24) == 0;

    public IBrush FillBrush => IsFillTransparent ? Brushes.Transparent : new SolidColorBrush(Color.FromUInt32(FillColor));

    public string StrokeWidthText => $"{StrokeWidth:0}";

    public string FontLabel => $"{FontFamily} · {FontSize:0}";

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    [RelayCommand]
    private void SelectTool(EditorTool tool) => ActiveTool = tool;

    [RelayCommand]
    private void SetInk(uint argb) => InkColor = argb;

    [RelayCommand]
    private void SetFill(uint argb) => FillColor = argb;

    [RelayCommand]
    private void SetStrokeWidth(double width) => StrokeWidth = width;

    [RelayCommand]
    private void SetFontFamily(string family) => FontFamily = family;

    [RelayCommand]
    private void SetFontSize(double size) => FontSize = size;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    public void Undo() {
        if (_undo.Count == 0) {
            return;
        }

        _redo.Push(Markups);
        Markups = _undo.Pop();
        EnsureSelectionValid();
        NotifyUndoRedo();
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    public void Redo() {
        if (_redo.Count == 0) {
            return;
        }

        _undo.Push(Markups);
        Markups = _redo.Pop();
        EnsureSelectionValid();
        NotifyUndoRedo();
    }

    public void SelectMarkup(Guid? id) {
        SelectedMarkupId = id;
        if (id is null) {
            return;
        }

        PageMarkup? selected = Markups.FirstOrDefault(m => m.Id == id);
        if (selected is null) {
            return;
        }

        _syncingStyle = true;
        try {
            InkColor = selected.InkColor;
            FillColor = selected.FillColor;
            StrokeWidth = selected.StrokeWidth;
            FontFamily = selected.FontFamily;
            FontSize = selected.FontSize;
        } finally {
            _syncingStyle = false;
        }
    }

    public void CommitMarkups(ImmutableArray<PageMarkup> next) {
        if (next.SequenceEqual(Markups)) {
            return;
        }

        _undo.Push(Markups);
        _redo.Clear();
        Markups = next;
        EnsureSelectionValid();
        NotifyUndoRedo();
    }

    public void PushUndoSnapshot(ImmutableArray<PageMarkup> previous) {
        if (previous.SequenceEqual(Markups)) {
            return;
        }

        _undo.Push(previous);
        _redo.Clear();
        NotifyUndoRedo();
    }

    public void DeleteSelected() {
        if (SelectedMarkupId is not Guid id) {
            return;
        }

        CommitMarkups(Markups.RemoveAll(m => m.Id == id));
        SelectedMarkupId = null;
    }

    partial void OnInkColorChanged(uint value) => UpdateSelectedStyle(m => m with { InkColor = value });

    partial void OnFillColorChanged(uint value) => UpdateSelectedStyle(m => m with { FillColor = value });

    partial void OnStrokeWidthChanged(double value) => UpdateSelectedStyle(m => m with { StrokeWidth = value });

    partial void OnFontFamilyChanged(string value) => UpdateSelectedStyle(m => m with { FontFamily = value });

    partial void OnFontSizeChanged(double value) => UpdateSelectedStyle(m => m with { FontSize = value });

    private void UpdateSelectedStyle(Func<PageMarkup, PageMarkup> transform) {
        if (_syncingStyle || SelectedMarkupId is not Guid id) {
            return;
        }

        int index = IndexOf(id);
        if (index < 0) {
            return;
        }

        PageMarkup updated = transform(Markups[index]);
        if (!updated.Equals(Markups[index])) {
            CommitMarkups(Markups.SetItem(index, updated));
        }
    }

    private int IndexOf(Guid id) {
        for (int i = 0; i < Markups.Length; i++) {
            if (Markups[i].Id == id) {
                return i;
            }
        }

        return -1;
    }

    private void EnsureSelectionValid() {
        if (SelectedMarkupId is Guid id && IndexOf(id) < 0) {
            SelectedMarkupId = null;
        }

        if (EditingMarkupId is Guid editId && IndexOf(editId) < 0) {
            EditingMarkupId = null;
        }
    }

    private void NotifyUndoRedo() {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }
}
