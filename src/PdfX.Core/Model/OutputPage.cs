namespace PdfX.Core.Model;

/// <summary>
/// One entry in the output. <see cref="PageRef"/> has value equality, so a duplicated page equals its original;
/// selection, drag and drop and undo therefore always work with <see cref="Id"/>.
/// </summary>
public sealed record OutputPage(Guid Id, PageRef Page) {
    public static OutputPage Create(PageRef page) => new(Guid.NewGuid(), page);
}
