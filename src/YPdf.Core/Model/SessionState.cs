using System.Collections.Immutable;

namespace YPdf.Core.Model;

/// <summary>An immutable snapshot of everything the user can change: the source list and the output.</summary>
public sealed record SessionState(ImmutableArray<SourceDocument> Sources, ImmutableArray<OutputPage> Output) {
    public static SessionState Empty { get; } = new(ImmutableArray<SourceDocument>.Empty, ImmutableArray<OutputPage>.Empty);

    /// <summary>Page counts before each cut, in ascending order.</summary>
    public ImmutableArray<int> Cuts { get; init; } = ImmutableArray<int>.Empty;
}
