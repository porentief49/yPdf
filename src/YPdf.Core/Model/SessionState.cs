using System.Collections.Immutable;

namespace YPdf.Core.Model;

/// <summary>An immutable snapshot of everything the user can change: the source list and the output.</summary>
public sealed record SessionState(ImmutableArray<SourceDocument> Sources, ImmutableArray<OutputPage> Output) {
    public static SessionState Empty { get; } = new(ImmutableArray<SourceDocument>.Empty, ImmutableArray<OutputPage>.Empty);
}
