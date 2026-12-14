using System.Collections.Immutable;

namespace YPdf.Core.Model;

/// <summary>
/// One entry in the output. <see cref="PageRef"/> has value equality, so a duplicated page equals its original;
/// selection, drag and drop and undo therefore always work with <see cref="Id"/>.
/// </summary>
public sealed record OutputPage(Guid Id, PageRef Page, ImmutableArray<PageMarkup> Markups) {
    public OutputPage(Guid id, PageRef page) : this(id, page, ImmutableArray<PageMarkup>.Empty) { }

    public static OutputPage Create(PageRef page) => new(Guid.NewGuid(), page, ImmutableArray<PageMarkup>.Empty);

    public OutputPage Duplicate() => new(
        Guid.NewGuid(),
        Page,
        Markups.Select(m => m with { Id = Guid.NewGuid() }).ToImmutableArray());

    public bool Equals(OutputPage? other) {
        if (other is null) {
            return false;
        }

        if (ReferenceEquals(this, other)) {
            return true;
        }

        return Id == other.Id && Page.Equals(other.Page) && Markups.SequenceEqual(other.Markups);
    }

    public override int GetHashCode() {
        HashCode hash = new();
        hash.Add(Id);
        hash.Add(Page);
        hash.Add(Markups.Length);
        foreach (PageMarkup markup in Markups) {
            hash.Add(markup);
        }

        return hash.ToHashCode();
    }
}
