using YPdf.Core.Model;

namespace YPdf.Tests;

public class SessionTests {
    private static SourceDocument Document(string name, int pages) =>
        new($@"C:\docs\{name}.pdf", name + ".pdf", @"C:\docs\", false, [1, 2, 3], null,
            Enumerable.Repeat(new PageSize(595, 842), pages).ToList());

    private static Session WithOutput(out SourceDocument document, int pages = 5) {
        Session session = new();
        document = Document("a", pages);
        session.AddSources([document], [document], 0);
        return session;
    }

    private static int[] Indexes(Session session) => session.State.Output.Select(p => p.Page.PageIndex).ToArray();

    private static Guid[] Ids(Session session, params int[] positions) => positions.Select(i => session.State.Output[i].Id).ToArray();

    [Fact]
    public void Cuts_CanBeToggledInBulkAndUndone() {
        Session session = WithOutput(out _, 4);
        session.CutAll();
        session.ToggleCut(2);
        Assert.Equal([1, 3], session.State.Cuts.ToArray());
        session.Undo();
        Assert.Equal([1, 2, 3], session.State.Cuts.ToArray());
        session.CutAll();
        session.Undo();
        Assert.Empty(session.State.Cuts);
        session.Redo();
        session.ClearCuts();
        Assert.Empty(session.State.Cuts);
        session.Undo();
        Assert.Equal([1, 2, 3], session.State.Cuts.ToArray());
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void InsertAtCut_RespectsTheChosenSide(bool afterCut, int expectedCut) {
        Session session = WithOutput(out SourceDocument document, 3);
        session.ToggleCut(1);
        session.InsertPages(1, [new PageRef(document.Id, 0)], afterCut);
        Assert.Equal([expectedCut], session.State.Cuts.ToArray());
        session.Undo();
        Assert.Equal([1], session.State.Cuts.ToArray());
        Assert.Equal([0, 1, 2], Indexes(session));
    }

    [Fact]
    public void DeletingPages_NormalizesCutsAndUndoRestoresThem() {
        Session session = WithOutput(out _, 3);
        session.CutAll();
        session.RemovePages(Ids(session, 1));
        Assert.Equal([1], session.State.Cuts.ToArray());
        session.Undo();
        Assert.Equal([1, 2], session.State.Cuts.ToArray());
        session.RemovePages(Ids(session, 0, 1));
        Assert.Empty(session.State.Cuts);
        Assert.Single(session.State.Output);
    }

    [Fact]
    public void MovingPages_LeavesCutsInTheStrip() {
        Session session = WithOutput(out _, 4);
        session.ToggleCut(2);
        session.MovePages(Ids(session, 0), 3);
        Assert.Equal([1, 2, 0, 3], Indexes(session));
        Assert.Equal([1], session.State.Cuts.ToArray());
        session.Undo();
        Assert.Equal([2], session.State.Cuts.ToArray());
    }

    [Fact]
    public void CopyAndMerge_PreserveOrClearCutsWithUndo() {
        Session session = WithOutput(out _, 3);
        session.ToggleCut(1);
        session.CopyPages(Ids(session, 2), 1, afterCut: true);
        Assert.Equal([0, 2, 1, 2], Indexes(session));
        Assert.Equal([1], session.State.Cuts.ToArray());
        session.MergeAll();
        Assert.Empty(session.State.Cuts);
        session.Undo();
        Assert.Equal([1], session.State.Cuts.ToArray());
        Assert.Equal([0, 2, 1, 2], Indexes(session));
    }

    [Fact]
    public void AddSources_AppendsSourcesAndInsertsPagesAtGap() {
        Session session = new();
        SourceDocument a = Document("a", 2);
        SourceDocument b = Document("b", 3);
        session.AddSources([a], [a], 0);

        IReadOnlyList<Guid> inserted = session.AddSources([b], [b], 1);

        Assert.Equal(new[] { a, b }, session.State.Sources.ToArray());
        Assert.Equal(3, inserted.Count);
        Assert.Equal([a.Id, b.Id, b.Id, b.Id, a.Id], session.State.Output.Select(p => p.Page.SourceId));
    }

    [Fact]
    public void AddSources_WithoutGap_OnlyAddsSources() {
        Session session = new();
        SourceDocument a = Document("a", 2);

        session.AddSources([a], [a], null);

        Assert.Single(session.State.Sources);
        Assert.Empty(session.State.Output);
    }

    [Fact]
    public void AddSources_AlreadyLoadedDocument_InsertsPagesButDoesNotAddItTwice() {
        Session session = new();
        SourceDocument a = Document("a", 2);
        session.AddSources([a], [], null);

        session.AddSources([], [a], 0);

        Assert.Single(session.State.Sources);
        Assert.Equal(2, session.State.Output.Length);
    }

    [Fact]
    public void AddSourcesAndInsert_IsOneUndoStep() {
        Session session = new();
        SourceDocument a = Document("a", 2);
        session.AddSources([a], [a], 0);

        session.Undo();

        Assert.Empty(session.State.Sources);
        Assert.Empty(session.State.Output);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void FindSource_UsesIdentityKey() {
        Session session = new();
        SourceDocument a = Document("a", 1);
        session.AddSources([a], [], null);

        Assert.Same(a, session.FindSource(Document("a", 1).IdentityKey));
        Assert.Null(session.FindSource(Document("b", 1).IdentityKey));
    }

    [Theory]
    [InlineData(new[] { 1 }, 4, new[] { 0, 2, 3, 1, 4 })]
    [InlineData(new[] { 3 }, 0, new[] { 3, 0, 1, 2, 4 })]
    [InlineData(new[] { 1, 3 }, 5, new[] { 0, 2, 4, 1, 3 })]
    [InlineData(new[] { 0, 4 }, 2, new[] { 1, 0, 4, 2, 3 })]
    [InlineData(new[] { 2 }, 2, new[] { 0, 1, 2, 3, 4 })]
    [InlineData(new[] { 2 }, 3, new[] { 0, 1, 2, 3, 4 })]
    public void MovePages_MovesSelectionInOrderToGap(int[] moving, int gap, int[] expected) {
        Session session = WithOutput(out _);

        session.MovePages(Ids(session, moving), gap);

        Assert.Equal(expected, Indexes(session));
    }

    [Fact]
    public void MovePages_ToSamePlace_CreatesNoUndoStep() {
        Session session = WithOutput(out _);

        session.MovePages(Ids(session, 2), 2);

        session.Undo();
        Assert.Empty(session.State.Output);
    }

    [Fact]
    public void CopyPages_InsertsCopiesWithNewIds() {
        Session session = WithOutput(out _);
        Guid[] originals = Ids(session, 0, 1);

        IReadOnlyList<Guid> copies = session.CopyPages(originals, 5);

        Assert.Equal([0, 1, 2, 3, 4, 0, 1], Indexes(session));
        Assert.Empty(copies.Intersect(originals));
        Assert.Equal(7, session.State.Output.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void DuplicatePages_InsertsCopiesAfterTheLastSelectedPage() {
        Session session = WithOutput(out _);

        IReadOnlyList<Guid> copies = session.DuplicatePages(Ids(session, 1, 3));

        Assert.Equal([0, 1, 2, 3, 1, 3, 4], Indexes(session));
        Assert.Equal(copies, Ids(session, 4, 5));
    }

    [Fact]
    public void DuplicatedPage_EqualsOriginalPageRefButHasOwnId() {
        Session session = WithOutput(out _, pages: 1);

        session.DuplicatePages(Ids(session, 0));

        Assert.Equal(session.State.Output[0].Page, session.State.Output[1].Page);
        Assert.NotEqual(session.State.Output[0].Id, session.State.Output[1].Id);
    }

    [Fact]
    public void RemovePages_RemovesOnlyTheGivenEntries() {
        Session session = WithOutput(out _);
        session.DuplicatePages(Ids(session, 0));

        session.RemovePages(Ids(session, 0));

        Assert.Equal([0, 1, 2, 3, 4], Indexes(session));
    }

    [Theory]
    [InlineData(90, 90)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    public void RotatePages_NormalizesRotation(int degrees, int expected) {
        Session session = WithOutput(out _);

        session.RotatePages(Ids(session, 2), degrees);

        Assert.Equal(expected, session.State.Output[2].Page.Rotation);
        Assert.Equal(0, session.State.Output[1].Page.Rotation);
    }

    [Fact]
    public void MergeAll_ReplacesOutputWithAllSourcesInOrder() {
        Session session = new();
        SourceDocument a = Document("a", 2);
        SourceDocument b = Document("b", 1);
        session.AddSources([a, b], [b], 0);

        session.MergeAll();

        Assert.Equal([a.Id, a.Id, b.Id], session.State.Output.Select(p => p.Page.SourceId));
        Assert.Equal([0, 1, 0], Indexes(session));
    }

    [Fact]
    public void MoveSource_ReordersSources() {
        Session session = new();
        SourceDocument a = Document("a", 1);
        SourceDocument b = Document("b", 1);
        SourceDocument c = Document("c", 1);
        session.AddSources([a, b, c], [], null);

        session.MoveSource(c.Id, 0);

        Assert.Equal(new[] { c, a, b }, session.State.Sources.ToArray());
    }

    [Fact]
    public void RemoveSource_KeepsItsPagesInOutputAndDocumentResolvable() {
        Session session = WithOutput(out SourceDocument document);

        session.RemoveSource(document.Id);

        Assert.Empty(session.State.Sources);
        Assert.Equal(5, session.State.Output.Length);
        Assert.Same(document, session.GetDocument(document.Id));
    }

    [Fact]
    public void UndoRedo_RestoresStatesAndNewChangeClearsRedo() {
        Session session = WithOutput(out _);
        session.RemovePages(Ids(session, 0));
        session.RotatePages(Ids(session, 0), 90);

        Assert.True(session.Undo());
        Assert.Equal(0, session.State.Output[0].Page.Rotation);
        Assert.True(session.Undo());
        Assert.Equal(5, session.State.Output.Length);
        Assert.True(session.Redo());
        Assert.Equal(4, session.State.Output.Length);

        session.MergeAll();
        Assert.False(session.CanRedo);
    }

    [Fact]
    public void Changed_IsRaisedForChangesUndoAndRedo() {
        Session session = new();
        int raised = 0;
        session.Changed += (_, _) => raised++;
        SourceDocument a = Document("a", 1);

        session.AddSources([a], [], null);
        session.Undo();
        session.Redo();

        Assert.Equal(3, raised);
    }

    [Fact]
    public void SetPageMarkups_UpdatesPageAndSupportsUndoRedo() {
        Session session = WithOutput(out _);
        Guid pageId = session.State.Output[0].Id;
        PageMarkup box = new() { Kind = MarkupKind.Box, X = 0.1, Y = 0.2, Width = 0.3, Height = 0.4 };

        session.SetPageMarkups(pageId, [box]);

        Assert.Equal([box], session.State.Output[0].Markups.ToArray());
        Assert.True(session.CanUndo);

        // Setting the exact same markups is a no-op and does not add an undo step.
        session.SetPageMarkups(pageId, [box]);
        Assert.True(session.Undo());
        Assert.Empty(session.State.Output[0].Markups);
        Assert.True(session.Redo());
        Assert.Equal([box], session.State.Output[0].Markups.ToArray());
    }

    [Fact]
    public void DuplicatePages_CopiesMarkupsIndependently() {
        Session session = WithOutput(out _);
        Guid originalId = session.State.Output[1].Id;
        PageMarkup note = new() { Kind = MarkupKind.Text, X = 0.2, Y = 0.2, Width = 0.4, Height = 0.1, Text = "Note" };
        session.SetPageMarkups(originalId, [note]);

        IReadOnlyList<Guid> copies = session.DuplicatePages([originalId]);

        Assert.Single(copies);
        Assert.Equal(6, session.State.Output.Length);
        Assert.Equal("Note", session.State.Output[2].Markups[0].Text);
        Assert.NotEqual(note.Id, session.State.Output[2].Markups[0].Id);

        // Modifying the copy's markups does not affect the original.
        session.SetPageMarkups(copies[0], []);
        Assert.Single(session.State.Output[1].Markups);
        Assert.Empty(session.State.Output[2].Markups);
    }
}
