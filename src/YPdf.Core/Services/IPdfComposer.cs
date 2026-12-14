using YPdf.Core.Model;

namespace YPdf.Core.Services;

public interface IPdfComposer {
    /// <summary>
    /// Writes the given pages as a new PDF to <paramref name="targetPath"/>. The file is written to a temporary file in
    /// the same folder first and then moved into place, so an existing file is only replaced by a complete one.
    /// </summary>
    /// <param name="resolve">Returns the source document for a <see cref="PageRef.SourceId"/>.</param>
    /// <param name="progress">Receives the fraction done, from 0 to 1.</param>
    Task ComposeAsync(IReadOnlyList<OutputPage> pages, Func<Guid, SourceDocument> resolve, string targetPath,
        IProgress<double>? progress, CancellationToken cancellationToken);
}
