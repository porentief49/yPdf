using PdfX.Core.Services;

namespace PdfX.Tests;

public class ThumbnailTierTests {
    [Theory]
    [InlineData(116, 1.0, 1.0, 128)]
    [InlineData(147, 1.0, 1.0, 256)]
    [InlineData(116, 1.0, 1.5, 256)]
    [InlineData(147, 2.0, 1.5, 512)]
    [InlineData(147, 2.0, 2.0, 1024)]
    [InlineData(147, 2.0, 4.0, 1024)]
    [InlineData(10, 0.5, 1.0, 128)]
    public void Select_ReturnsSmallestTierThatIsLargeEnough(double layoutPixels, double zoom, double scaling, int expected) {
        Assert.Equal(expected, ThumbnailTier.Select(layoutPixels, zoom, scaling));
    }
}
