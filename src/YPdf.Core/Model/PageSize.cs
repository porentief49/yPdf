namespace YPdf.Core.Model;

/// <summary>Size of a page in PDF points as it is displayed, i.e. after the page's own /Rotate is applied.</summary>
public readonly record struct PageSize(double Width, double Height) {
    public bool IsLandscape => Width > Height;
}
