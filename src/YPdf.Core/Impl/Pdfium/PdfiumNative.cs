using System.Runtime.InteropServices;

namespace YPdf.Core.Impl.Pdfium;

/// <summary>The few PDFium functions yPdf needs. Only <see cref="PdfiumWorker"/> may call them (PDFium is not thread-safe).</summary>
internal static class PdfiumNative {
    private const string _library = "pdfium";

    public const int ErrSuccess = 0;
    public const int ErrFile = 2;
    public const int ErrFormat = 3;
    public const int ErrPassword = 4;
    public const int ErrSecurity = 5;
    public const int ErrPage = 6;

    public const int BitmapBgra = 4;
    public const int RenderAnnotations = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    public struct SizeF {
        public float Width;
        public float Height;
    }

    [DllImport(_library, EntryPoint = "FPDF_InitLibrary")]
    public static extern void InitLibrary();

    [DllImport(_library, EntryPoint = "FPDF_GetLastError")]
    public static extern uint GetLastError();

    [DllImport(_library, EntryPoint = "FPDF_LoadMemDocument64")]
    public static extern IntPtr LoadMemDocument64(IntPtr dataBuffer, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport(_library, EntryPoint = "FPDF_CloseDocument")]
    public static extern void CloseDocument(IntPtr document);

    [DllImport(_library, EntryPoint = "FPDF_GetPageCount")]
    public static extern int GetPageCount(IntPtr document);

    [DllImport(_library, EntryPoint = "FPDF_GetPageSizeByIndexF")]
    public static extern int GetPageSizeByIndexF(IntPtr document, int pageIndex, out SizeF size);

    [DllImport(_library, EntryPoint = "FPDF_LoadPage")]
    public static extern IntPtr LoadPage(IntPtr document, int pageIndex);

    [DllImport(_library, EntryPoint = "FPDF_ClosePage")]
    public static extern void ClosePage(IntPtr page);

    [DllImport(_library, EntryPoint = "FPDF_GetPageWidthF")]
    public static extern float GetPageWidthF(IntPtr page);

    [DllImport(_library, EntryPoint = "FPDF_GetPageHeightF")]
    public static extern float GetPageHeightF(IntPtr page);

    [DllImport(_library, EntryPoint = "FPDFBitmap_CreateEx")]
    public static extern IntPtr BitmapCreateEx(int width, int height, int format, IntPtr firstScan, int stride);

    [DllImport(_library, EntryPoint = "FPDFBitmap_FillRect")]
    public static extern int BitmapFillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

    [DllImport(_library, EntryPoint = "FPDFBitmap_Destroy")]
    public static extern void BitmapDestroy(IntPtr bitmap);

    [DllImport(_library, EntryPoint = "FPDF_RenderPageBitmap")]
    public static extern void RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY,
        int rotate, int flags);

    public const uint SaveNoIncremental = 1 << 1;

    /// <summary>FPDF_FILEWRITE: PDFium calls <see cref="WriteBlock"/> for each block of the saved file.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FileWrite {
        public int Version;
        public IntPtr WriteBlock;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int WriteBlockCallback(IntPtr fileWrite, IntPtr data, uint size);

    [DllImport(_library, EntryPoint = "FPDF_SaveAsCopy")]
    public static extern int SaveAsCopy(IntPtr document, ref FileWrite fileWrite, uint flags);

    [DllImport(_library, EntryPoint = "FPDF_CreateNewDocument")]
    public static extern IntPtr CreateNewDocument();

    [DllImport(_library, EntryPoint = "FPDF_ImportPages")]
    public static extern int ImportPages(IntPtr destination, IntPtr source, [MarshalAs(UnmanagedType.LPStr)] string? pageRange, int index);

    [DllImport(_library, EntryPoint = "FPDFPage_GetRotation")]
    public static extern int GetPageRotation(IntPtr page);

    [DllImport(_library, EntryPoint = "FPDFPage_SetRotation")]
    public static extern void SetPageRotation(IntPtr page, int rotate);
}
