using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace YPdf.App.Services;

public sealed record SignatureImage(int Width, int Height, ImmutableArray<byte> BgraPixels);

/// <summary>
/// Imports, cleans (white-to-alpha + trim), and persists the user's signature image in <c>%APPDATA%\yPdf\signature.png</c>.
/// </summary>
public static class SignatureStore {
    private const int _maxDimension = 800;

    private static readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "yPdf", "signature.png");

    public static SignatureImage? Load() {
        try {
            if (!File.Exists(_path)) {
                return null;
            }

            using SKBitmap? decoded = SKBitmap.Decode(_path);
            if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0) {
                return null;
            }

            return ExtractBgra(decoded);
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    public static SignatureImage? ImportAndSave(string sourcePath) {
        using SKBitmap? decoded = SKBitmap.Decode(sourcePath);
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0) {
            return null;
        }

        using SKBitmap resized = ResizeIfNeeded(decoded);
        using SKBitmap unpremul = ToBgraUnpremul(resized);
        ApplyWhiteToAlpha(unpremul);

        using SKBitmap trimmed = TrimTransparentMargins(unpremul, padding: 2);
        SavePng(trimmed);
        return ExtractBgra(trimmed);
    }

    public static WriteableBitmap CreateBitmap(int width, int height, ImmutableArray<byte> pixels) {
        WriteableBitmap bitmap = new(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);
        using ILockedFramebuffer locked = bitmap.Lock();
        byte[] buffer = pixels.ToArray();
        Marshal.Copy(buffer, 0, locked.Address, Math.Min(buffer.Length, width * height * 4));
        return bitmap;
    }

    private static SKBitmap ResizeIfNeeded(SKBitmap source) {
        int longest = Math.Max(source.Width, source.Height);
        if (longest <= _maxDimension) {
            return source.Copy();
        }

        double scale = (double)_maxDimension / longest;
        int w = Math.Max(1, (int)Math.Round(source.Width * scale));
        int h = Math.Max(1, (int)Math.Round(source.Height * scale));
        SKImageInfo info = new(w, h, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        return source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)) ?? source.Copy();
    }

    private static SKBitmap ToBgraUnpremul(SKBitmap source) {
        if (source.ColorType == SKColorType.Bgra8888 && source.AlphaType == SKAlphaType.Unpremul) {
            return source.Copy();
        }

        SKBitmap target = new(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using SKCanvas canvas = new(target);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(source, 0, 0);
        return target;
    }

    private static void ApplyWhiteToAlpha(SKBitmap bitmap) {
        IntPtr ptr = bitmap.GetPixels(out IntPtr length);
        if (ptr == IntPtr.Zero || length <= 0) {
            return;
        }

        int byteCount = (int)length;
        byte[] bytes = new byte[byteCount];
        Marshal.Copy(ptr, bytes, 0, byteCount);

        for (int i = 0; i + 3 < byteCount; i += 4) {
            byte b = bytes[i];
            byte g = bytes[i + 1];
            byte r = bytes[i + 2];
            byte a = bytes[i + 3];
            if (a == 0) {
                continue;
            }

            byte minRgb = Math.Min(r, Math.Min(g, b));
            byte maxRgb = Math.Max(r, Math.Max(g, b));
            int saturation = maxRgb - minRgb;

            // Near-white paper pixels become transparent while keeping colored pen strokes intact.
            if (saturation < 35 && minRgb >= 240) {
                bytes[i + 3] = 0;
            } else if (saturation < 35 && minRgb > 195) {
                double factor = (240.0 - minRgb) / 45.0;
                bytes[i + 3] = (byte)Math.Clamp((int)Math.Round(a * factor), 0, 255);
            }
        }

        Marshal.Copy(bytes, 0, ptr, byteCount);
    }

    private static SKBitmap TrimTransparentMargins(SKBitmap bitmap, int padding) {
        int w = bitmap.Width;
        int h = bitmap.Height;
        int minX = w;
        int minY = h;
        int maxX = -1;
        int maxY = -1;

        for (int y = 0; y < h; y++) {
            for (int x = 0; x < w; x++) {
                if (bitmap.GetPixel(x, y).Alpha > 8) {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }

        if (maxX < minX || maxY < minY) {
            return bitmap.Copy();
        }

        int left = Math.Max(0, minX - padding);
        int top = Math.Max(0, minY - padding);
        int right = Math.Min(w - 1, maxX + padding);
        int bottom = Math.Min(h - 1, maxY + padding);

        SKBitmap cropped = new(right - left + 1, bottom - top + 1, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using SKCanvas canvas = new(cropped);
        canvas.DrawBitmap(
            bitmap,
            new SKRect(left, top, right + 1, bottom + 1),
            new SKRect(0, 0, cropped.Width, cropped.Height));
        return cropped;
    }

    private static void SavePng(SKBitmap bitmap) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            using SKData? data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            if (data is not null) {
                using FileStream stream = File.Open(_path, FileMode.Create, FileAccess.Write, FileShare.None);
                data.SaveTo(stream);
            }
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
        }
    }

    private static SignatureImage ExtractBgra(SKBitmap bitmap) {
        using SKBitmap unpremul = ToBgraUnpremul(bitmap);
        IntPtr ptr = unpremul.GetPixels(out IntPtr length);
        int expected = unpremul.Width * unpremul.Height * 4;
        byte[] bytes = new byte[expected];
        if (ptr != IntPtr.Zero && (int)length >= expected) {
            Marshal.Copy(ptr, bytes, 0, expected);
        }

        return new SignatureImage(unpremul.Width, unpremul.Height, [.. bytes]);
    }
}
