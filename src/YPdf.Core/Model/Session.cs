using System.Collections.Immutable;

namespace YPdf.Core.Model;

/// <summary>
/// The source list and the output, with one undo/redo history for both.
/// Every change replaces the immutable <see cref="State"/>; undo restores the previous snapshot.
/// </summary>
public sealed class Session {
    private readonly Stack<SessionState> _undo = new();
    private readonly Stack<SessionState> _redo = new();
    private readonly Dictionary<Guid, SourceDocument> _documents = new();

    public SessionState State { get; private set; } = SessionState.Empty;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Raised after every change, undo and redo.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Resolves any document that was ever added in this session, including removed ones that are still
    /// referenced by the output or by the undo history.
    /// </summary>
    public SourceDocument GetDocument(Guid id) => _documents[id];

    public bool TryGetDocument(Guid id, out SourceDocument? document) => _documents.TryGetValue(id, out document);

    /// <summary>Returns the loaded source that is the same file as <paramref name="identityKey"/>, if any.</summary>
    public SourceDocument? FindSource(string identityKey) => State.Sources.FirstOrDefault(s => s.IdentityKey == identityKey);

    /// <summary>
    /// Appends <paramref name="added"/> to the source list and, if <paramref name="insertAt"/> is set, inserts all
    /// pages of <paramref name="insertPagesOf"/> into the output at that gap. One undo step.
    /// </summary>
    /// <returns>The ids of the inserted output pages.</returns>
    public IReadOnlyList<Guid> AddSources(IReadOnlyList<SourceDocument> added, IReadOnlyList<SourceDocument> insertPagesOf,
        int? insertAt) {
        foreach (SourceDocument document in added) {
            _documents[document.Id] = document;
        }

        ImmutableArray<SourceDocument> sources = State.Sources.AddRange(added.Where(d => !State.Sources.Contains(d)));
        ImmutableArray<OutputPage> output = State.Output;
        List<OutputPage> inserted = new();
        if (insertAt is int index) {
            inserted.AddRange(insertPagesOf.SelectMany(d => d.AllPages()).Select(OutputPage.Create));
            output = output.InsertRange(Clamp(index, output.Length), inserted);
        }

        Apply(new SessionState(sources, output));
        return inserted.Select(p => p.Id).ToList();
    }

    public void MoveSource(Guid id, int gapIndex) {
        Apply(State with { Sources = MoveItems(State.Sources, s => s.Id == id, gapIndex) });
    }

    /// <summary>Removes a source from the list. Its pages in the output stay.</summary>
    public void RemoveSource(Guid id) {
        Apply(State with { Sources = State.Sources.RemoveAll(s => s.Id == id) });
    }

    /// <returns>The ids of the inserted output pages.</returns>
    public IReadOnlyList<Guid> InsertPages(int gapIndex, IEnumerable<PageRef> pages) {
        List<OutputPage> inserted = pages.Select(OutputPage.Create).ToList();
        Apply(State with { Output = State.Output.InsertRange(Clamp(gapIndex, State.Output.Length), inserted) });
        return inserted.Select(p => p.Id).ToList();
    }

    /// <summary>Moves the given output pages, in their current order, to the gap at <paramref name="gapIndex"/>.</summary>
    public void MovePages(IReadOnlyCollection<Guid> ids, int gapIndex) {
        HashSet<Guid> set = ids.ToHashSet();
        Apply(State with { Output = MoveItems(State.Output, p => set.Contains(p.Id), gapIndex) });
    }

    /// <summary>Inserts copies of the given output pages, in their current order, at <paramref name="gapIndex"/>.</summary>
    /// <returns>The ids of the copies.</returns>
    public IReadOnlyList<Guid> CopyPages(IReadOnlyCollection<Guid> ids, int gapIndex) {
        HashSet<Guid> set = ids.ToHashSet();
        List<OutputPage> copies = State.Output.Where(p => set.Contains(p.Id)).Select(p => p.Duplicate()).ToList();
        Apply(State with { Output = State.Output.InsertRange(Clamp(gapIndex, State.Output.Length), copies) });
        return copies.Select(p => p.Id).ToList();
    }

    /// <summary>Inserts copies of the given output pages right after the last of them.</summary>
    /// <returns>The ids of the copies.</returns>
    public IReadOnlyList<Guid> DuplicatePages(IReadOnlyCollection<Guid> ids) {
        HashSet<Guid> set = ids.ToHashSet();
        int last = State.Output.ToList().FindLastIndex(p => set.Contains(p.Id));
        return last < 0 ? Array.Empty<Guid>() : CopyPages(ids, last + 1);
    }

    public void RemovePages(IReadOnlyCollection<Guid> ids) {
        HashSet<Guid> set = ids.ToHashSet();
        Apply(State with { Output = State.Output.RemoveAll(p => set.Contains(p.Id)) });
    }

    /// <summary>Rotates the given output pages clockwise by <paramref name="degrees"/> (use -90 for left).</summary>
    public void RotatePages(IReadOnlyCollection<Guid> ids, int degrees) {
        HashSet<Guid> set = ids.ToHashSet();
        Apply(State with {
            Output = State.Output.Select(p => set.Contains(p.Id) ? p with { Page = p.Page.Rotate(degrees) } : p).ToImmutableArray()
        });
    }

    /// <summary>Replaces the markups on the given output page as a single undoable step.</summary>
    public void SetPageMarkups(Guid id, ImmutableArray<PageMarkup> markups) {
        Apply(State with {
            Output = State.Output.Select(p => p.Id == id ? p with { Markups = markups } : p).ToImmutableArray()
        });
    }

    /// <summary>Replaces the output with all pages of all sources, in source order.</summary>
    public void MergeAll() {
        Apply(State with {
            Output = State.Sources.SelectMany(s => s.AllPages()).Select(OutputPage.Create).ToImmutableArray()
        });
    }

    public bool Undo() {
        if (_undo.Count == 0) {
            return false;
        }

        _redo.Push(State);
        State = _undo.Pop();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo() {
        if (_redo.Count == 0) {
            return false;
        }

        _undo.Push(State);
        State = _redo.Pop();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Apply(SessionState next) {
        if (next.Sources.SequenceEqual(State.Sources) && next.Output.SequenceEqual(State.Output)) {
            return;
        }

        _undo.Push(State);
        _redo.Clear();
        State = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static int Clamp(int index, int count) => Math.Clamp(index, 0, count);

    /// <summary>Moves the matching items, keeping their order, to the gap <paramref name="gapIndex"/> of the original list.</summary>
    private static ImmutableArray<T> MoveItems<T>(ImmutableArray<T> items, Func<T, bool> isMoving, int gapIndex) {
        gapIndex = Clamp(gapIndex, items.Length);
        List<T> moving = new();
        List<T> remaining = new();
        int target = gapIndex;
        for (int i = 0; i < items.Length; i++) {
            if (isMoving(items[i])) {
                moving.Add(items[i]);
                if (i < gapIndex) {
                    target--;
                }
            } else {
                remaining.Add(items[i]);
            }
        }

        remaining.InsertRange(target, moving);
        return remaining.ToImmutableArray();
    }
}
