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
        int? insertAt, bool afterCut = false) {
        foreach (SourceDocument document in added) {
            _documents[document.Id] = document;
        }

        ImmutableArray<SourceDocument> sources = State.Sources.AddRange(added.Where(d => !State.Sources.Contains(d)));
        List<OutputPage> inserted = new();
        SessionState next = State with { Sources = sources };
        if (insertAt is int index) {
            inserted.AddRange(insertPagesOf.SelectMany(d => d.AllPages()).Select(OutputPage.Create));
            List<OutputPage?> items = ExpandOutput();
            items.InsertRange(OutputIndex(items, index, afterCut), inserted);
            next = WithOutputItems(next, items);
        }

        Apply(next);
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
    public IReadOnlyList<Guid> InsertPages(int gapIndex, IEnumerable<PageRef> pages, bool afterCut = false) {
        List<OutputPage> inserted = pages.Select(OutputPage.Create).ToList();
        List<OutputPage?> items = ExpandOutput();
        items.InsertRange(OutputIndex(items, gapIndex, afterCut), inserted);
        Apply(WithOutputItems(State, items));
        return inserted.Select(p => p.Id).ToList();
    }

    /// <summary>Moves the given output pages, in their current order, to the gap at <paramref name="gapIndex"/>.</summary>
    public void MovePages(IReadOnlyCollection<Guid> ids, int gapIndex, bool afterCut = false) {
        HashSet<Guid> set = ids.ToHashSet();
        List<OutputPage?> items = ExpandOutput();
        int target = OutputIndex(items, gapIndex, afterCut);
        List<OutputPage?> moving = items.Where(p => p is not null && set.Contains(p.Id)).ToList();
        target -= items.Take(target).Count(p => p is not null && set.Contains(p.Id));
        items.RemoveAll(p => p is not null && set.Contains(p.Id));
        items.InsertRange(target, moving);
        Apply(WithOutputItems(State, items));
    }

    /// <summary>Inserts copies of the given output pages, in their current order, at <paramref name="gapIndex"/>.</summary>
    /// <returns>The ids of the copies.</returns>
    public IReadOnlyList<Guid> CopyPages(IReadOnlyCollection<Guid> ids, int gapIndex, bool afterCut = false) {
        HashSet<Guid> set = ids.ToHashSet();
        List<OutputPage> copies = State.Output.Where(p => set.Contains(p.Id)).Select(p => p.Duplicate()).ToList();
        List<OutputPage?> items = ExpandOutput();
        items.InsertRange(OutputIndex(items, gapIndex, afterCut), copies);
        Apply(WithOutputItems(State, items));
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
        List<OutputPage?> items = ExpandOutput();
        items.RemoveAll(p => p is not null && set.Contains(p.Id));
        Apply(WithOutputItems(State, items));
    }

    public void ToggleCut(int gapIndex) {
        if (gapIndex <= 0 || gapIndex >= State.Output.Length) {
            throw new ArgumentOutOfRangeException(nameof(gapIndex));
        }

        ImmutableArray<int> cuts = State.Cuts.Contains(gapIndex)
            ? State.Cuts.Remove(gapIndex)
            : State.Cuts.Add(gapIndex).Sort();
        Apply(State with { Cuts = cuts });
    }

    public void CutAll() => Apply(State with { Cuts = Enumerable.Range(1, Math.Max(0, State.Output.Length - 1)).ToImmutableArray() });

    public void ClearCuts() => Apply(State with { Cuts = ImmutableArray<int>.Empty });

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
            Output = State.Sources.SelectMany(s => s.AllPages()).Select(OutputPage.Create).ToImmutableArray(),
            Cuts = ImmutableArray<int>.Empty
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
        if (next.Sources.SequenceEqual(State.Sources) && next.Output.SequenceEqual(State.Output) && next.Cuts.SequenceEqual(State.Cuts)) {
            return;
        }

        _undo.Push(State);
        _redo.Clear();
        State = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static int Clamp(int index, int count) => Math.Clamp(index, 0, count);

    private List<OutputPage?> ExpandOutput() {
        List<OutputPage?> items = new();
        int cutIndex = 0;
        for (int i = 0; i < State.Output.Length; i++) {
            if (cutIndex < State.Cuts.Length && State.Cuts[cutIndex] == i) {
                items.Add(null);
                cutIndex++;
            }

            items.Add(State.Output[i]);
        }

        return items;
    }

    private static int OutputIndex(List<OutputPage?> items, int gap, bool afterCut) {
        int pages = 0;
        gap = Math.Clamp(gap, 0, items.Count(p => p is not null));
        for (int i = 0; i < items.Count; i++) {
            if (pages == gap) {
                return afterCut && items[i] is null ? i + 1 : i;
            }

            if (items[i] is not null) {
                pages++;
            }
        }

        return items.Count;
    }

    private static SessionState WithOutputItems(SessionState state, IEnumerable<OutputPage?> items) {
        List<OutputPage> pages = new();
        List<int> cuts = new();
        bool pendingCut = false;
        foreach (OutputPage? item in items) {
            if (item is null) {
                pendingCut = pages.Count > 0;
            } else {
                if (pendingCut) {
                    cuts.Add(pages.Count);
                    pendingCut = false;
                }

                pages.Add(item);
            }
        }

        return state with { Output = pages.ToImmutableArray(), Cuts = cuts.ToImmutableArray() };
    }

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
