using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using Avalonia.Input;
using PdfX.App.ViewModels;

namespace PdfX.App.Platform.Windows;

/// <summary>
/// Reads PDFs that are dropped as "virtual files" (Outlook attachments, files inside ZIP folders in Explorer): a
/// FileGroupDescriptorW plus one FileContents entry per file, which Avalonia does not expose
/// (doc/IMPLEMENTATION.md §6.2). Each PDF is copied to a temporary folder of this session while the drop is running.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class VirtualFileDropReader {
    private const int _fileDescriptorSize = 592;
    private const int _fileNameOffset = 72;
    private const short _aspectContent = 1;

    private static readonly Lazy<string> _sessionFolder = new(CreateSessionFolder);

    public static bool HasVirtualFiles(IDataTransfer data) =>
        data.Formats.Any(f => f.ToString().Contains("FileGroupDescriptorW", StringComparison.OrdinalIgnoreCase)) ||
        GetNativeDataObject(data) is IDataObject native && QueryFormat(native, "FileGroupDescriptorW");

    public static IReadOnlyList<FileToAdd> ReadPdfs(IDataTransfer data) {
        List<FileToAdd> files = new();
        try {
            if (GetNativeDataObject(data) is not IDataObject native) {
                return files;
            }

            short descriptorFormat = (short)RegisterClipboardFormat("FileGroupDescriptorW");
            short contentsFormat = (short)RegisterClipboardFormat("FileContents");
            List<string> names = ReadFileNames(native, descriptorFormat);
            for (int i = 0; i < names.Count; i++) {
                if (!names[i].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                byte[]? content = ReadContents(native, contentsFormat, i);
                if (content is null || content.Length == 0) {
                    continue;
                }

                string folder = Path.Combine(_sessionFolder.Value, Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                string name = Path.GetFileName(names[i]);
                string path = Path.Combine(folder, name);
                File.WriteAllBytes(path, content);
                files.Add(new FileToAdd(path, name, IsTemporaryCopy: true));
            }
        } catch (Exception exception) when (exception is COMException or InvalidCastException or IOException or UnauthorizedAccessException) {
            Debug.WriteLine($"Virtual file drop failed: {exception}");
        }

        return files;
    }

    /// <summary>Deletes this session's temporary copies, and leftovers from sessions that are no longer running.</summary>
    public static void CleanUp(bool includeCurrentSession) {
        string root = Path.Combine(Path.GetTempPath(), "pdf-x");
        if (!Directory.Exists(root)) {
            return;
        }

        foreach (string folder in Directory.GetDirectories(root)) {
            bool isCurrent = folder == Path.Combine(root, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            bool running = int.TryParse(Path.GetFileName(folder), out int processId) && IsRunning(processId);
            if ((isCurrent && includeCurrentSession) || (!isCurrent && !running)) {
                try {
                    Directory.Delete(folder, recursive: true);
                } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                }
            }
        }
    }

    private static bool IsRunning(int processId) {
        try {
            using Process process = Process.GetProcessById(processId);
            return process.ProcessName.StartsWith("PdfX", StringComparison.OrdinalIgnoreCase) || process.ProcessName.StartsWith("pdf-x", StringComparison.OrdinalIgnoreCase);
        } catch (ArgumentException) {
            return false;
        }
    }

    private static string CreateSessionFolder() {
        string folder = Path.Combine(Path.GetTempPath(), "pdf-x", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// Avalonia 12 wraps the OLE data object of a drop in an internal class (OleDataObjectToDataTransferWrapper) that
    /// keeps it in a private field "_oleDataObject" as a MicroCom proxy. Its native pointer is turned into a standard COM
    /// IDataObject. Returns null if Avalonia changes this; then only real files can be dropped.
    /// </summary>
    private static IDataObject? GetNativeDataObject(IDataTransfer data) {
        try {
            for (Type? type = data.GetType(); type is not null; type = type.BaseType) {
                FieldInfo? field = type.GetField("_oleDataObject", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field?.GetValue(data) is not object proxy) {
                    continue;
                }

                if (proxy is IDataObject managed) {
                    return managed;
                }

                PropertyInfo? pointer = proxy.GetType().GetProperty("NativePointer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (pointer?.GetValue(proxy) is IntPtr native && native != IntPtr.Zero) {
                    return Marshal.GetObjectForIUnknown(native) as IDataObject;
                }
            }
        } catch (Exception exception) when (exception is TargetInvocationException or InvalidCastException or COMException or ArgumentException) {
            Debug.WriteLine($"No native data object: {exception.Message}");
        }

        return null;
    }

    private static bool QueryFormat(IDataObject data, string name) {
        FORMATETC format = new() {
            cfFormat = (short)RegisterClipboardFormat(name),
            dwAspect = (DVASPECT)_aspectContent,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL,
        };
        return data.QueryGetData(ref format) == 0;
    }

    private static List<string> ReadFileNames(IDataObject data, short format) {
        FORMATETC request = new() { cfFormat = format, dwAspect = (DVASPECT)_aspectContent, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        data.GetData(ref request, out STGMEDIUM medium);
        try {
            IntPtr pointer = GlobalLock(medium.unionmember);
            try {
                int count = Marshal.ReadInt32(pointer);
                List<string> names = new(count);
                for (int i = 0; i < count; i++) {
                    IntPtr descriptor = pointer + 4 + i * _fileDescriptorSize;
                    names.Add(Marshal.PtrToStringUni(descriptor + _fileNameOffset) ?? string.Empty);
                }

                return names;
            } finally {
                GlobalUnlock(medium.unionmember);
            }
        } finally {
            ReleaseStgMedium(ref medium);
        }
    }

    private static byte[]? ReadContents(IDataObject data, short format, int index) {
        FORMATETC request = new() {
            cfFormat = format,
            dwAspect = (DVASPECT)_aspectContent,
            lindex = index,
            tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL,
        };
        data.GetData(ref request, out STGMEDIUM medium);
        try {
            if (medium.tymed == TYMED.TYMED_ISTREAM) {
                IStream stream = (IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
                try {
                    return ReadStream(stream);
                } finally {
                    Marshal.ReleaseComObject(stream);
                }
            }

            if (medium.tymed == TYMED.TYMED_HGLOBAL) {
                int size = (int)GlobalSize(medium.unionmember);
                IntPtr pointer = GlobalLock(medium.unionmember);
                try {
                    byte[] bytes = new byte[size];
                    Marshal.Copy(pointer, bytes, 0, size);
                    return bytes;
                } finally {
                    GlobalUnlock(medium.unionmember);
                }
            }

            return null;
        } finally {
            ReleaseStgMedium(ref medium);
        }
    }

    private static byte[] ReadStream(IStream stream) {
        using MemoryStream result = new();
        byte[] buffer = new byte[81920];
        IntPtr readPointer = Marshal.AllocHGlobal(sizeof(int));
        try {
            while (true) {
                stream.Read(buffer, buffer.Length, readPointer);
                int read = Marshal.ReadInt32(readPointer);
                if (read <= 0) {
                    break;
                }

                result.Write(buffer, 0, read);
            }
        } finally {
            Marshal.FreeHGlobal(readPointer);
        }

        return result.ToArray();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string format);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr handle);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
}
