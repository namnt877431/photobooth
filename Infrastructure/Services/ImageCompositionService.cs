using System.IO;
using Photobooth.Core.Interfaces;
using SkiaSharp;

namespace Photobooth.Infrastructure.Services;

/// <summary>
/// Ghép ảnh và render layout bằng SkiaSharp.
/// Toàn bộ I/O và xử lý pixel chạy trong Task.Run() để không block UI.
/// </summary>
public sealed class ImageCompositionService : IImageService
{
    // Kích thước tiêu chuẩn: 4x6 inch @ 300 DPI
    private const int TemplateWidthPx  = 1200;
    private const int TemplateHeightPx = 1800;

    public Task<string> ComposePhotoStripAsync(
        IEnumerable<string> rawPhotoPaths,
        string templatePath,
        string eventName,
        DateTime eventDate,
        string outputPath)
    {
        // Snapshot list TRƯỚC khi đẩy lên Task.Run để tránh race condition:
        // nếu snapshot trong Task.Run, background thread sẽ iterate list
        // trong khi UI thread có thể đang add phần tử vào list đó.
        var photosCopy = rawPhotoPaths.ToList();
        return Task.Run(() => Compose(photosCopy, templatePath, eventName, eventDate, outputPath));
    }

    private string Compose(
        List<string> photos,
        string templatePath,
        string eventName,
        DateTime eventDate,
        string outputPath)
    {
        // --- 1. Tạo surface canvas cùng kích thước template ---
        var imageInfo = new SKImageInfo(TemplateWidthPx, TemplateHeightPx, SKColorType.Rgba8888);
        using var surface = SKSurface.Create(imageInfo)
            ?? throw new InvalidOperationException(
                $"SkiaSharp không thể tạo raster surface {TemplateWidthPx}×{TemplateHeightPx}. " +
                "Kiểm tra SkiaSharp.NativeAssets.Win32 đã được cài đúng chưa.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);

        // --- 2. Vẽ template (khung thiết kế sẵn) lên dưới cùng ---
        if (File.Exists(templatePath))
        {
            using var templateStream = File.OpenRead(templatePath);
            using var templateBitmap = SKBitmap.Decode(templateStream);
            if (templateBitmap is not null)
                canvas.DrawBitmap(templateBitmap, new SKRect(0, 0, TemplateWidthPx, TemplateHeightPx));
        }

        // --- 3. Tính vị trí các ô ảnh và ghép ảnh gốc vào ---
        var photoRects = CalculatePhotoRects(photos.Count);
        for (int i = 0; i < photos.Count && i < photoRects.Count; i++)
        {
            if (!File.Exists(photos[i])) continue;

            using var photoStream = File.OpenRead(photos[i]);
            using var photoBitmap = SKBitmap.Decode(photoStream);
            if (photoBitmap is null) continue;

            // Scale ảnh vào ô mà không méo (UniformToFill)
            var destRect = photoRects[i];
            var srcRect  = FitRect(photoBitmap.Width, photoBitmap.Height, destRect);

            using var samplingPaint = new SKPaint { IsAntialias = true };
            canvas.DrawBitmap(photoBitmap, srcRect, destRect, samplingPaint);
        }

        // --- 4. Vẽ text sự kiện và ngày tháng với viền đen (stroke + fill) ---
        DrawEventText(canvas, eventName, eventDate);

        // --- 5. Xuất ra file JPEG chất lượng cao ---
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var image    = surface.Snapshot();
        using var jpegData = image.Encode(SKEncodedImageFormat.Jpeg, quality: 95)
            ?? throw new InvalidOperationException(
                "SkiaSharp không thể encode JPEG. " +
                "Kiểm tra SkiaSharp.NativeAssets.Win32 và codec JPEG.");
        using var fileStream = File.OpenWrite(outputPath);
        jpegData.SaveTo(fileStream);

        return outputPath;
    }

    /// <summary>
    /// Tính danh sách SKRect cho từng ô ảnh trong strip.
    /// Bố cục: ảnh xếp dọc, margin đều, phần dưới dành cho text.
    /// </summary>
    private static List<SKRect> CalculatePhotoRects(int photoCount)
    {
        const int marginSide = 60;
        const int marginTop  = 60;
        const int gapBetween = 30;
        const int textAreaH  = 200;

        int photoWidth  = TemplateWidthPx - marginSide * 2;
        int totalGaps   = (photoCount - 1) * gapBetween;
        int availableH  = TemplateHeightPx - marginTop - textAreaH;
        int photoHeight = (availableH - totalGaps) / Math.Max(photoCount, 1);

        var rects = new List<SKRect>(photoCount);
        for (int i = 0; i < photoCount; i++)
        {
            float y = marginTop + i * (photoHeight + gapBetween);
            rects.Add(new SKRect(marginSide, y, marginSide + photoWidth, y + photoHeight));
        }
        return rects;
    }

    /// <summary>
    /// Tính SKRect nguồn để crop ảnh gốc vừa khít ô đích (UniformToFill).
    /// </summary>
    private static SKRect FitRect(int srcW, int srcH, SKRect dest)
    {
        float destAspect = dest.Width / dest.Height;
        float srcAspect  = (float)srcW / srcH;

        float cropW, cropH;
        if (srcAspect > destAspect)
        {
            cropH = srcH;
            cropW = srcH * destAspect;
        }
        else
        {
            cropW = srcW;
            cropH = srcW / destAspect;
        }

        float x = (srcW - cropW) / 2f;
        float y = (srcH - cropH) / 2f;
        return new SKRect(x, y, x + cropW, y + cropH);
    }

    /// <summary>
    /// Vẽ text event name và ngày tháng ở vùng cuối strip.
    /// Kỹ thuật: vẽ stroke (viền đen) trước, rồi fill (chữ trắng) lên trên.
    ///
    /// Dùng SKPaint API (legacy) thay vì SKFont API mới vì SKFont.MeasureText
    /// không có overload nhận string trong SkiaSharp 2.88 — chỉ có ReadOnlySpan[ushort].
    /// </summary>
    private static void DrawEventText(SKCanvas canvas, string eventName, DateTime date)
    {
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)
                          ?? SKTypeface.Default;

        float centerX = TemplateWidthPx / 2f;
        float baseY   = TemplateHeightPx - 140f;

        // --- Dòng 1: Tên sự kiện (cỡ 52) ---
        using var strokeBig = new SKPaint
        {
            Typeface    = typeface,
            TextSize    = 52f,
            Style       = SKPaintStyle.Stroke,
            StrokeWidth = 5f,
            Color       = SKColors.Black,
            IsAntialias = true,
            TextAlign   = SKTextAlign.Center,   // căn giữa theo centerX
        };
        using var fillBig = new SKPaint
        {
            Typeface    = typeface,
            TextSize    = 52f,
            Style       = SKPaintStyle.Fill,
            Color       = SKColors.White,
            IsAntialias = true,
            TextAlign   = SKTextAlign.Center,
        };

        canvas.DrawText(eventName, centerX, baseY, strokeBig);
        canvas.DrawText(eventName, centerX, baseY, fillBig);

        // --- Dòng 2: Ngày tháng (cỡ 36) ---
        string dateStr = date.ToString("dd/MM/yyyy");

        using var strokeSmall = new SKPaint
        {
            Typeface    = typeface,
            TextSize    = 36f,
            Style       = SKPaintStyle.Stroke,
            StrokeWidth = 4f,
            Color       = SKColors.Black,
            IsAntialias = true,
            TextAlign   = SKTextAlign.Center,
        };
        using var fillSmall = new SKPaint
        {
            Typeface    = typeface,
            TextSize    = 36f,
            Style       = SKPaintStyle.Fill,
            Color       = SKColors.White,
            IsAntialias = true,
            TextAlign   = SKTextAlign.Center,
        };

        canvas.DrawText(dateStr, centerX, baseY + 55f, strokeSmall);
        canvas.DrawText(dateStr, centerX, baseY + 55f, fillSmall);
    }
}
