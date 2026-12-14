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

    public const int AnnotFreeText = 3;
    public const int AnnotLine = 4;
    public const int AnnotSquare = 5;
    public const int AnnotCircle = 6;
    public const int AnnotInk = 15;

    public const int AnnotFlagPrint = 1 << 2;

    public const int AnnotColorTypeColor = 0;
    public const int AnnotColorTypeInterior = 1;

    public const int AnnotAppearanceNormal = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF {
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointF {
        public float X;
        public float Y;
    }

    [DllImport(_library, EntryPoint = "FPDFPage_CreateAnnot")]
    public static extern IntPtr PageCreateAnnot(IntPtr page, int subtype);

    [DllImport(_library, EntryPoint = "FPDFPage_CloseAnnot")]
    public static extern void PageCloseAnnot(IntPtr annot);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetFlags")]
    public static extern int AnnotSetFlags(IntPtr annot, int flags);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetRect")]
    public static extern int AnnotSetRect(IntPtr annot, ref RectF rect);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetColor")]
    public static extern int AnnotSetColor(IntPtr annot, int type, uint r, uint g, uint b, uint a);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetBorder")]
    public static extern int AnnotSetBorder(IntPtr annot, float horizontalRadius, float verticalRadius, float borderWidth);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetStringValue")]
    public static extern int AnnotSetStringValue(IntPtr annot, [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        [MarshalAs(UnmanagedType.LPWStr)] string value);

    [DllImport(_library, EntryPoint = "FPDFAnnot_SetAP")]
    public static extern int AnnotSetAP(IntPtr annot, int appearanceMode, [MarshalAs(UnmanagedType.LPWStr)] string? value);

    [DllImport(_library, EntryPoint = "FPDFAnnot_AddInkStroke")]
    public static extern int AnnotAddInkStroke(IntPtr annot, [In] PointF[] points, nuint pointCount);

    [DllImport(_library, EntryPoint = "FPDFPage_GetMediaBox")]
    public static extern int PageGetMediaBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [DllImport(_library, EntryPoint = "FPDFPage_GetCropBox")]
    public static extern int PageGetCropBox(IntPtr page, out float left, out float bottom, out float right, out float top);
}
