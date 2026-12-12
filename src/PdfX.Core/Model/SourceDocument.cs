using System.Security.Cryptography;

namespace PdfX.Core.Model;

/// <summary>A loaded PDF. Its bytes are kept in memory, so pdf-x never holds a lock on the file.</summary>
public sealed class SourceDocument {
    public SourceDocument(string path, string displayName, string? folder, bool isTemporaryCopy, byte[] content,
        string? password, IReadOnlyList<PageSize> pageSizes, Guid? id = null) {
        Id = id ?? Guid.NewGuid();
        Path = path;
        DisplayName = displayName;
        Folder = folder;
        IsTemporaryCopy = isTemporaryCopy;
        Content = content;
        Password = password;
        PageSizes = pageSizes;
        IdentityKey = CreateIdentityKey(path, isTemporaryCopy, content);
    }

    public Guid Id { get; }

    /// <summary>The file the document was read from: the original file, or a temporary copy for dropped attachments.</summary>
    public string Path { get; }

    /// <summary>The file name shown to the user.</summary>
    public string DisplayName { get; }

    /// <summary>The folder shown before the file name (with trailing separator), or null for temporary copies.</summary>
    public string? Folder { get; }

    public bool IsTemporaryCopy { get; }

    public byte[] Content { get; }

    public string? Password { get; }

    public IReadOnlyList<PageSize> PageSizes { get; }

    public int PageCount => PageSizes.Count;

    public long FileSize => Content.LongLength;

    /// <summary>Two documents with the same key are "the same file": same path, or same content for temporary copies.</summary>
    public string IdentityKey { get; }

    public string FullDisplayPath => (Folder ?? string.Empty) + DisplayName;

    public string ShortName => System.IO.Path.GetFileNameWithoutExtension(DisplayName);

    public IEnumerable<PageRef> AllPages() => Enumerable.Range(0, PageCount).Select(i => new PageRef(Id, i));

    public static string CreateIdentityKey(string path, bool isTemporaryCopy, byte[] content) => isTemporaryCopy
        ? "content:" + Convert.ToHexString(SHA256.HashData(content))
        : "path:" + System.IO.Path.GetFullPath(path).ToUpperInvariant();

    public override string ToString() => FullDisplayPath;
}
