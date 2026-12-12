namespace PdfX.Core.Services;

/// <summary>Chooses the bitmap size for a thumbnail. Bitmaps are only rendered in a few fixed sizes (tiers).</summary>
public static class ThumbnailTier {
    public static IReadOnlyList<int> Tiers { get; } = [128, 256, 512, 1024];

    public static int Smallest => Tiers[0];

    public static int Largest => Tiers[^1];

    /// <summary>Real screen pixels needed for the longest edge of a thumbnail.</summary>
    public static double NeededPixels(double longestEdgeLayoutPixels, double zoom, double renderScaling) =>
        longestEdgeLayoutPixels * zoom * renderScaling;

    /// <summary>The smallest tier that is at least <paramref name="neededPixels"/>, or the largest tier.</summary>
    public static int Select(double neededPixels) {
        foreach (int tier in Tiers) {
            if (tier >= neededPixels) {
                return tier;
            }
        }

        return Largest;
    }

    public static int Select(double longestEdgeLayoutPixels, double zoom, double renderScaling) =>
        Select(NeededPixels(longestEdgeLayoutPixels, zoom, renderScaling));
}
