using YPdf.App.ViewModels;
using YPdf.Core.Model;

namespace YPdf.Tests;

public sealed class PageEditorViewModelTests {
    private static PageEditorViewModel CreateEditor(params PageMarkup[] initial) {
        SourceDocument doc = new(
            @"C:\test\test.pdf",
            "test.pdf",
            @"C:\test\",
            false,
            [1, 2, 3],
            null,
            [new PageSize(595, 842)]);
        OutputPage entry = OutputPage.Create(new PageRef(doc.Id, 0)) with { Markups = [.. initial] };
        return new PageEditorViewModel(entry, doc);
    }

    [Fact]
    public void ChangingStyleWithSelectedMarkup_UpdatesMarkupAndSupportsUndoRedo() {
        PageMarkup box = new() { Kind = MarkupKind.Box, X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 };
        PageEditorViewModel vm = CreateEditor(box);
        vm.SelectMarkup(box.Id);

        vm.InkColor = 0xFFD9534F;

        Assert.Equal(0xFFD9534F, vm.Markups[0].InkColor);
        Assert.True(vm.CanUndo);

        vm.Undo();
        Assert.Equal(PageMarkup.DefaultInkColor, vm.Markups[0].InkColor);

        vm.Redo();
        Assert.Equal(0xFFD9534F, vm.Markups[0].InkColor);
    }

    [Fact]
    public void DeleteSelected_RemovesSelectedMarkupAndSupportsUndo() {
        PageMarkup a = new() { Kind = MarkupKind.Box, X = 0.1, Y = 0.1, Width = 0.2, Height = 0.2 };
        PageMarkup b = new() { Kind = MarkupKind.Ellipse, X = 0.4, Y = 0.4, Width = 0.2, Height = 0.2 };
        PageEditorViewModel vm = CreateEditor(a, b);
        vm.SelectMarkup(a.Id);

        vm.DeleteSelected();

        Assert.Single(vm.Markups);
        Assert.Equal(b.Id, vm.Markups[0].Id);
        Assert.Null(vm.SelectedMarkupId);

        vm.Undo();
        Assert.Equal(2, vm.Markups.Length);
    }

    [Fact]
    public void RgbAndHexProperties_UpdateColorAndPreserveAlpha() {
        PageEditorViewModel vm = CreateEditor();

        vm.InkR = 18;
        vm.InkG = 52;
        vm.InkB = 86;
        Assert.Equal(0xFF123456u, vm.InkColor);
        Assert.Equal("#123456", vm.InkHex);

        vm.InkHex = "#AABBCC";
        Assert.Equal(0xFFAABBCCu, vm.InkColor);
        Assert.Equal([6.0, 8.0], PageEditorViewModel.FontSizes.Take(2).ToArray());

        vm.FillR = 255;
        vm.FillG = 0;
        vm.FillB = 0;
        Assert.Equal(255, vm.FillA);
        vm.FillA = 64;
        Assert.Equal(0x40FF0000u, vm.FillColor);

        vm.InkA = 128;
        Assert.Equal(0x80AABBCCu, vm.InkColor);
    }

    [Fact]
    public void FontStyleToggles_AreCombinableAndUpdateSelectedText() {
        PageMarkup text = new() { Kind = MarkupKind.Text, X = 0.1, Y = 0.1, Width = 0.3, Height = 0.1, Text = "Hi" };
        PageEditorViewModel vm = CreateEditor(text);
        vm.SelectMarkup(text.Id);

        vm.ToggleBoldCommand.Execute(null);
        vm.ToggleItalicCommand.Execute(null);
        vm.ToggleUnderlineCommand.Execute(null);

        Assert.True(vm.Markups[0].IsBold);
        Assert.True(vm.Markups[0].IsItalic);
        Assert.True(vm.Markups[0].IsUnderline);
    }

    [Fact]
    public void SelectingLineOrArrow_DoesNotResetFillColor() {
        PageMarkup line = new() { Kind = MarkupKind.Line, Points = [new(0.1, 0.1), new(0.5, 0.5)] };
        PageEditorViewModel vm = CreateEditor(line);
        vm.FillColor = 0x80FFFF00;

        vm.SelectMarkup(line.Id);

        Assert.Equal(0x80FFFF00u, vm.FillColor);
    }
}
