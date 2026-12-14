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
}
