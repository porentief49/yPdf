using System.Collections.Immutable;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YPdf.App.Services;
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
    Signature,
}

public sealed record ColorSwatch(string Name, uint Argb) {
    public bool IsTransparent => (Argb >> 24) == 0;

    public IBrush Brush => IsTransparent ? Brushes.Transparent : new SolidColorBrush(Color.FromUInt32(Argb));
}

public sealed partial class PageEditorViewModel : ViewModelBase {
    private readonly Stack<ImmutableArray<PageMarkup>> _undo = new();
    private readonly Stack<ImmutableArray<PageMarkup>> _redo = new();
    private readonly AppSettings? _settings;
    private bool _syncingStyle;

    public static IReadOnlyList<ColorSwatch> InkSwatches { get; } = [
        new("Black", 0xFF000000),
        new("White", 0xFFFFFFFF),
        new("Red", 0xFFFF0000),
        new("Orange", 0xFFFF8000),
        new("Yellow", 0xFFFFFF00),
        new("Green", 0xFF00FF00),
        new("Cyan", 0xFF00FFFF),
        new("Blue", 0xFF0000FF),
        new("Violet", 0xFF8000FF),
        new("Magenta", 0xFFFF00FF),
    ];

    public static IReadOnlyList<ColorSwatch> FillSwatches { get; } = [
        new("None", 0x00000000),
        new("Black", 0xFF000000),
        new("White", 0xFFFFFFFF),
        new("Red", 0xFFFF0000),
        new("Orange", 0xFFFF8000),
        new("Yellow", 0xFFFFFF00),
        new("Green", 0xFF00FF00),
        new("Cyan", 0xFF00FFFF),
        new("Blue", 0xFF0000FF),
        new("Violet", 0xFF8000FF),
        new("Magenta", 0xFFFF00FF),
    ];

    public static IReadOnlyList<double> StrokeWidths { get; } = [1.0, 2.0, 4.0, 6.0];

    public static IReadOnlyList<string> FontFamilies { get; } = ["Helvetica", "Times-Roman", "Courier"];

    public static IReadOnlyList<double> FontSizes { get; } = [6.0, 8.0, 10.0, 12.0, 14.0, 18.0, 24.0, 32.0];

    public PageEditorViewModel(OutputPage entry, SourceDocument document, AppSettings? settings = null) {
        PageId = entry.Id;
        Document = document;
        _settings = settings;
        PageIndex = entry.Page.PageIndex;
        Rotation = entry.Page.Rotation;
        PageSize = document.PageSizes[PageIndex];
        Markups = entry.Markups;
        CurrentSignature = SignatureStore.Load();
        HasSignature = CurrentSignature is not null;
        _lastSignatureWidth = Math.Clamp(settings?.LastSignatureWidth ?? 0.25, 0.05, 0.90);
    }

    private double _lastSignatureWidth = 0.25;

    public SignatureImage? CurrentSignature { get; private set; }

    [ObservableProperty]
    public partial bool HasSignature { get; set; }

    public double LastSignatureWidth {
        get => _lastSignatureWidth;
        set {
            double clamped = Math.Clamp(value, 0.05, 0.90);
            _lastSignatureWidth = clamped;
            if (_settings is not null) {
                _settings.LastSignatureWidth = clamped;
            }
        }
    }

    public bool ImportSignature(string filePath) {
        SignatureImage? imported = SignatureStore.ImportAndSave(filePath);
        if (imported is null) {
            return false;
        }

        CurrentSignature = imported;
        HasSignature = true;
        ActiveTool = EditorTool.Signature;
        return true;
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
    [NotifyPropertyChangedFor(nameof(IsSignatureTool))]
    public partial EditorTool ActiveTool { get; set; } = EditorTool.Select;

    public bool IsSelectTool => ActiveTool == EditorTool.Select;
    public bool IsTextTool => ActiveTool == EditorTool.Text;
    public bool IsLineTool => ActiveTool == EditorTool.Line;
    public bool IsArrowTool => ActiveTool == EditorTool.Arrow;
    public bool IsBoxTool => ActiveTool == EditorTool.Box;
    public bool IsEllipseTool => ActiveTool == EditorTool.Ellipse;
    public bool IsFreehandTool => ActiveTool == EditorTool.Freehand;
    public bool IsSignatureTool => ActiveTool == EditorTool.Signature;

    [ObservableProperty]
    public partial ImmutableArray<PageMarkup> Markups { get; set; }

    [ObservableProperty]
    public partial Guid? SelectedMarkupId { get; set; }

    [ObservableProperty]
    public partial Guid? EditingMarkupId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InkBrush))]
    [NotifyPropertyChangedFor(nameof(InkR))]
    [NotifyPropertyChangedFor(nameof(InkG))]
    [NotifyPropertyChangedFor(nameof(InkB))]
    [NotifyPropertyChangedFor(nameof(InkA))]
    [NotifyPropertyChangedFor(nameof(InkHex))]
    public partial uint InkColor { get; set; } = PageMarkup.DefaultInkColor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillBrush))]
    [NotifyPropertyChangedFor(nameof(IsFillTransparent))]
    [NotifyPropertyChangedFor(nameof(FillR))]
    [NotifyPropertyChangedFor(nameof(FillG))]
    [NotifyPropertyChangedFor(nameof(FillB))]
    [NotifyPropertyChangedFor(nameof(FillA))]
    [NotifyPropertyChangedFor(nameof(FillHex))]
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

    [ObservableProperty]
    public partial bool IsBold { get; set; }

    [ObservableProperty]
    public partial bool IsItalic { get; set; }

    [ObservableProperty]
    public partial bool IsUnderline { get; set; }

    public IBrush InkBrush => new SolidColorBrush(Color.FromUInt32(InkColor));

    public int InkR {
        get => (int)((InkColor >> 16) & 0xFF);
        set => InkColor = PackRgb(EffectiveInkAlpha(), value, InkG, InkB);
    }

    public int InkG {
        get => (int)((InkColor >> 8) & 0xFF);
        set => InkColor = PackRgb(EffectiveInkAlpha(), InkR, value, InkB);
    }

    public int InkB {
        get => (int)(InkColor & 0xFF);
        set => InkColor = PackRgb(EffectiveInkAlpha(), InkR, InkG, value);
    }

    public int InkA {
        get => (int)((InkColor >> 24) & 0xFF);
        set => InkColor = PackRgb((byte)Math.Clamp(value, 0, 255), InkR, InkG, InkB);
    }

    public string InkHex {
        get => $"#{InkR:X2}{InkG:X2}{InkB:X2}";
        set {
            if (TryParseHexRgb(value, out uint rgb)) {
                InkColor = ((uint)EffectiveInkAlpha() << 24) | rgb;
            }
        }
    }

    private byte EffectiveInkAlpha() => InkA == 0 ? (byte)255 : (byte)InkA;

    public bool IsFillTransparent => (FillColor >> 24) == 0;

    public IBrush FillBrush => IsFillTransparent ? Brushes.Transparent : new SolidColorBrush(Color.FromUInt32(FillColor));

    public int FillR {
        get => (int)((FillColor >> 16) & 0xFF);
        set => FillColor = PackRgb(EffectiveFillAlpha(), value, FillG, FillB);
    }

    public int FillG {
        get => (int)((FillColor >> 8) & 0xFF);
        set => FillColor = PackRgb(EffectiveFillAlpha(), FillR, value, FillB);
    }

    public int FillB {
        get => (int)(FillColor & 0xFF);
        set => FillColor = PackRgb(EffectiveFillAlpha(), FillR, FillG, value);
    }

    public int FillA {
        get => (int)((FillColor >> 24) & 0xFF);
        set => FillColor = PackRgb((byte)Math.Clamp(value, 0, 255), FillR, FillG, FillB);
    }

    public string FillHex {
        get => IsFillTransparent ? "None" : $"#{FillR:X2}{FillG:X2}{FillB:X2}";
        set {
            if (TryParseHexRgb(value, out uint rgb)) {
                FillColor = ((uint)EffectiveFillAlpha() << 24) | rgb;
            }
        }
    }

    private byte EffectiveFillAlpha() => FillA == 0 ? (byte)255 : (byte)FillA;

    private static uint PackRgb(byte alpha, int r, int g, int b) =>
        ((uint)alpha << 24)
        | ((uint)Math.Clamp(r, 0, 255) << 16)
        | ((uint)Math.Clamp(g, 0, 255) << 8)
        | (uint)Math.Clamp(b, 0, 255);

    private static bool TryParseHexRgb(string? text, out uint rgb) {
        rgb = 0;
        if (string.IsNullOrWhiteSpace(text)) {
            return false;
        }

        string trimmed = text.Trim().TrimStart('#');
        return trimmed.Length == 6 && uint.TryParse(trimmed, System.Globalization.NumberStyles.HexNumber, null, out rgb);
    }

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

    [RelayCommand]
    private void ToggleBold() => IsBold = !IsBold;

    [RelayCommand]
    private void ToggleItalic() => IsItalic = !IsItalic;

    [RelayCommand]
    private void ToggleUnderline() => IsUnderline = !IsUnderline;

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
            if (selected.Kind is MarkupKind.Box or MarkupKind.Ellipse or MarkupKind.Text) {
                FillColor = selected.FillColor;
            }

            if (selected.Kind != MarkupKind.Text) {
                StrokeWidth = selected.StrokeWidth;
            }

            if (selected.Kind == MarkupKind.Text) {
                FontFamily = selected.FontFamily;
                FontSize = selected.FontSize;
                IsBold = selected.IsBold;
                IsItalic = selected.IsItalic;
                IsUnderline = selected.IsUnderline;
            }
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

    partial void OnIsBoldChanged(bool value) => UpdateSelectedStyle(m => m with { IsBold = value });

    partial void OnIsItalicChanged(bool value) => UpdateSelectedStyle(m => m with { IsItalic = value });

    partial void OnIsUnderlineChanged(bool value) => UpdateSelectedStyle(m => m with { IsUnderline = value });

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
