using PdfX.Core.Model;

namespace PdfX.Core.Services;

/// <summary>What to load: a file on disk, optionally shown under another name (temporary copies of dropped attachments).</summary>
public sealed record PdfLoadRequest(string Path, string? DisplayName = null, bool IsTemporaryCopy = false, string? Password = null);

public interface IPdfLoader {
    /// <summary>Reads, validates and measures a PDF.</summary>
    /// <exception cref="PdfPasswordRequiredException">The PDF needs a password, or the given one is wrong.</exception>
    /// <exception cref="PdfLoadException">The file is missing, unreadable or not a supported PDF.</exception>
    Task<SourceDocument> LoadAsync(PdfLoadRequest request, CancellationToken cancellationToken);
}

public class PdfLoadException : Exception {
    public PdfLoadException(string message, Exception? innerException = null) : base(message, innerException) {
    }
}

public sealed class PdfPasswordRequiredException : PdfLoadException {
    public PdfPasswordRequiredException(bool wasWrongPassword)
        : base(wasWrongPassword ? "The password is not correct." : "The PDF is protected by a password.") {
        WasWrongPassword = wasWrongPassword;
    }

    public bool WasWrongPassword { get; }
}
