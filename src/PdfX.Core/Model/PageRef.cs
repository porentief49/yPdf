namespace PdfX.Core.Model;

/// <summary>A page of a source document, with the extra rotation applied in the output (0, 90, 180 or 270 degrees, clockwise).</summary>
public sealed record PageRef(Guid SourceId, int PageIndex, int Rotation = 0) {
    public PageRef Rotate(int degrees) => this with { Rotation = NormalizeRotation(Rotation + degrees) };

    public static int NormalizeRotation(int degrees) => ((degrees % 360) + 360) % 360;
}
