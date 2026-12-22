using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using Avalonia.Input;
using YPdf.App.ViewModels;

namespace YPdf.App.Platform.Windows;

/// <summary>
/// Reads PDFs that Avalonia cannot retrieve directly from an OLE drop:
/// <list type="bullet">
/// <item>Virtual files (classic Outlook attachments, files inside ZIP folders in Explorer): <c>FileGroupDescriptorW</c>
/// plus one <c>FileContents</c> entry per file.</item>
/// <item>Async <c>CF_HDROP</c> drops (new Outlook / WebView2 / Chromium): the drop source only writes the temp file and
/// serves <c>CF_HDROP</c> after <c>IDataObjectAsyncCapability.StartOperation</c> is called, which Avalonia 12 does not do.</item>
/// </list>
/// Each PDF is copied to a temporary folder of this session while the drop is running (doc/windows-integration.md).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class VirtualFileDropReader {
    private const int _fileDescriptorSize = 592;
    private const int _fileNameOffset = 72;
    private const short _aspectContent = 1;
    private const short _cfHDrop = 15;
    private const uint _dropEffectCopy = 1;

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

            IDataObjectAsyncCapability? asyncCapability = native as IDataObjectAsyncCapability;
            bool startedAsync = false;
            if (asyncCapability is not null && asyncCapability.GetAsyncMode(out bool isAsync) == 0 && isAsync) {
                startedAsync = asyncCapability.StartOperation(IntPtr.Zero) == 0;
            }

            try {
                if (startedAsync) {
                    files.AddRange(ReadHDropPdfs(native));
                }

                if (files.Count == 0) {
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

                        files.Add(CopyToSessionFolder(names[i], content));
                    }
                }
            } finally {
                if (startedAsync) {
                    asyncCapability!.EndOperation(0, IntPtr.Zero, files.Count > 0 ? _dropEffectCopy : 0);
                }
            }
        } catch (Exception exception) when (exception is COMException or InvalidCastException or IOException or UnauthorizedAccessException) {
            Debug.WriteLine($"Virtual file drop failed: {exception}");
        }

        return files;
    }

    private static FileToAdd CopyToSessionFolder(string fileName, byte[] content) {
        string folder = Path.Combine(_sessionFolder.Value, Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string name = Path.GetFileName(fileName);
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, content);
        return new FileToAdd(path, name, IsTemporaryCopy: true);
    }

    private static List<FileToAdd> ReadHDropPdfs(IDataObject data) {
        List<FileToAdd> files = new();
        FORMATETC request = new() { cfFormat = _cfHDrop, dwAspect = (DVASPECT)_aspectContent, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        if (data.QueryGetData(ref request) != 0) {
            return files;
        }

        data.GetData(ref request, out STGMEDIUM medium);
        try {
            if (medium.tymed != TYMED.TYMED_HGLOBAL || medium.unionmember == IntPtr.Zero) {
                return files;
            }

            uint count = DragQueryFile(medium.unionmember, uint.MaxValue, null, 0);
            for (uint i = 0; i < count; i++) {
                uint length = DragQueryFile(medium.unionmember, i, null, 0);
                if (length == 0) {
                    continue;
                }

                System.Text.StringBuilder buffer = new((int)length + 1);
                DragQueryFile(medium.unionmember, i, buffer, (uint)buffer.Capacity);
                string sourcePath = buffer.ToString();
                if (!sourcePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !File.Exists(sourcePath)) {
                    continue;
                }

                string folder = Path.Combine(_sessionFolder.Value, Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                string name = Path.GetFileName(sourcePath);
                string destinationPath = Path.Combine(folder, name);
                File.Copy(sourcePath, destinationPath, overwrite: true);
                files.Add(new FileToAdd(destinationPath, name, IsTemporaryCopy: true));
            }
        } finally {
            ReleaseStgMedium(ref medium);
        }

        return files;
    }

    /// <summary>Deletes this session's temporary copies, and leftovers from sessions that are no longer running.</summary>
    public static void CleanUp(bool includeCurrentSession) {
        string root = Path.Combine(Path.GetTempPath(), "yPdf");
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
            return process.ProcessName.StartsWith("yPdf", StringComparison.OrdinalIgnoreCase);
        } catch (ArgumentException) {
            return false;
        }
    }

    private static string CreateSessionFolder() {
        string folder = Path.Combine(Path.GetTempPath(), "yPdf", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint iFile, System.Text.StringBuilder? lpszFile, uint cch);

    [ComImport]
    [Guid("3D8B0590-F691-11D2-8EA9-006097DF5BD4")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataObjectAsyncCapability {
        [PreserveSig]
        int SetAsyncMode([In, MarshalAs(UnmanagedType.Bool)] bool fDoOpAsync);

        [PreserveSig]
        int GetAsyncMode([Out, MarshalAs(UnmanagedType.Bool)] out bool pfIsOpAsync);

        [PreserveSig]
        int StartOperation([In] IntPtr pbcReserved);

        [PreserveSig]
        int InOperation([Out, MarshalAs(UnmanagedType.Bool)] out bool pfInAsyncOp);

        [PreserveSig]
        int EndOperation([In] int hResult, [In] IntPtr pbcReserved, [In] uint dwEffects);
    }
}
