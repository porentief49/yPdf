using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.App.Services;

public sealed class SplitExportCleanupException(string message) : IOException(message);

public sealed class SplitPdfExporter(IPdfComposer composer) {
    public sealed record Target(string Path, ImmutableArray<OutputPage> Pages, string? OriginalHash);

    public static IReadOnlyList<Target> Prepare(SessionState state, Func<Guid, SourceDocument> resolve, string basePath) {
        string fullPath = Path.GetFullPath(basePath);
        string folder = Path.GetDirectoryName(fullPath)!;
        string name = Path.GetFileName(fullPath);
        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) {
            name = name[..^4];
        }

        if (string.IsNullOrWhiteSpace(name)) {
            throw new IOException("The base filename is empty.");
        }

        int count = state.Cuts.Length + 1;
        int digits = count.ToString(CultureInfo.InvariantCulture).Length;
        HashSet<string> sources = state.Output.Select(p => resolve(p.Page.SourceId))
            .Where(d => !d.IsTemporaryCopy)
            .Select(d => Path.GetFullPath(d.Path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<Target> targets = new(count);
        int start = 0;
        for (int i = 0; i < count; i++) {
            int end = i < state.Cuts.Length ? state.Cuts[i] : state.Output.Length;
            if (end <= start || end > state.Output.Length) {
                throw new InvalidOperationException("The output contains an invalid cut.");
            }

            string number = (i + 1).ToString($"D{digits}", CultureInfo.InvariantCulture);
            string path = Path.Combine(folder, $"{name}_{number}.pdf");
            if (sources.Contains(path)) {
                throw new IOException($"The output would replace a source file: {path}");
            }

            targets.Add(new Target(path, state.Output[start..end], File.Exists(path) ? HashFile(path) : null));
            start = end;
        }

        return targets;
    }

    public async Task SaveAsync(IReadOnlyList<Target> targets, Func<Guid, SourceDocument> resolve,
        IProgress<double>? progress, CancellationToken cancellationToken) {
        List<Installation> files = targets.Select(target => new Installation(target)).ToList();
        int totalPages = targets.Sum(t => t.Pages.Length);
        int completed = 0;
        List<string> errors = new();
        bool installedAll = false;
        try {
            foreach (Installation file in files) {
                int before = completed;
                int pageCount = file.Target.Pages.Length;
                Progress<double> partProgress = new(value => progress?.Report((before + value * pageCount) / totalPages));
                await composer.ComposeAsync(file.Target.Pages, resolve, file.Stage, partProgress, cancellationToken);
                file.StageHash = await Task.Run(() => HashFile(file.Stage));
                completed += pageCount;
            }

            await Task.Run(() => {
                foreach (Installation file in files) {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (file.Target.OriginalHash is not null) {
                        File.Move(file.Target.Path, file.Backup);
                        file.HasBackup = true;
                        if (HashFile(file.Backup) != file.Target.OriginalHash) {
                            throw new IOException($"The existing file changed after confirmation: {file.Target.Path}");
                        }
                    }

                    File.Move(file.Stage, file.Target.Path);
                    file.Installed = true;
                }
            });
            installedAll = true;
        } catch (Exception exception) when (exception is not StackOverflowException and not OutOfMemoryException) {
            errors.Add($"Could not save all PDFs: {exception.Message}");
            await Task.Run(() => {
                foreach (Installation file in files.AsEnumerable().Reverse()) {
                    RollBack(file, errors);
                }
            });
        }

        await Task.Run(() => {
            foreach (Installation file in files) {
                Cleanup(file.Stage, errors);
                if (file.HasBackup && installedAll) {
                    Cleanup(file.Backup, errors);
                }
            }
        });

        if (errors.Count > 0) {
            if (installedAll) {
                errors.Insert(0, "The PDFs were saved, but cleanup failed.");
                throw new SplitExportCleanupException(string.Join(Environment.NewLine, errors));
            }

            throw new IOException(string.Join(Environment.NewLine, errors));
        }
    }

    private static void RollBack(Installation file, List<string> errors) {
        if (file.Installed) {
            string moved = TemporaryPath(file.Target.Path);
            try {
                File.Move(file.Target.Path, moved);
                if (HashFile(moved) == file.StageHash) {
                    File.Delete(moved);
                    file.Installed = false;
                    errors.Add($"Removed incomplete batch output: {file.Target.Path}");
                } else {
                    File.Move(moved, file.Target.Path);
                    errors.Add($"Changed output was left untouched: {file.Target.Path}");
                }
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                errors.Add($"Could not remove output {file.Target.Path}: {exception.Message}. Recovery file, if present: {moved}");
            }
        }

        if (file.HasBackup) {
            try {
                File.Move(file.Backup, file.Target.Path);
                file.HasBackup = false;
                errors.Add($"Restored original: {file.Target.Path}");
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                errors.Add($"Could not restore {file.Target.Path}; original remains at {file.Backup}: {exception.Message}");
            }
        }
    }

    private static void Cleanup(string path, List<string> errors) {
        try {
            if (File.Exists(path)) {
                File.Delete(path);
            }
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            errors.Add($"Could not remove temporary file {path}: {exception.Message}");
        }
    }

    private static string HashFile(string path) {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string TemporaryPath(string target) =>
        Path.Combine(Path.GetDirectoryName(target)!, $"~yPdf-{Guid.NewGuid():N}.tmp");

    private sealed class Installation(Target target) {
        public Target Target { get; } = target;

        public string Stage { get; } = TemporaryPath(target.Path);

        public string Backup { get; } = TemporaryPath(target.Path);

        public string? StageHash { get; set; }

        public bool HasBackup { get; set; }

        public bool Installed { get; set; }
    }
}
