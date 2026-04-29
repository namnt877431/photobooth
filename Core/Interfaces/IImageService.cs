namespace Photobooth.Core.Interfaces;

/// <summary>
/// Service ghép ảnh và render layout dùng SkiaSharp.
/// Toàn bộ xử lý chạy trên background thread (Task.Run).
/// </summary>
public interface IImageService
{
    /// <summary>
    /// Ghép nhiều ảnh gốc vào template, vẽ text sự kiện, xuất file JPEG.
    /// </summary>
    /// <param name="rawPhotoPaths">Danh sách 3-4 ảnh gốc từ máy ảnh</param>
    /// <param name="templatePath">Đường dẫn file template.png (4x6 inch, 300 DPI)</param>
    /// <param name="eventName">Tên sự kiện in trên ảnh</param>
    /// <param name="eventDate">Ngày tháng in trên ảnh</param>
    /// <param name="outputPath">Đường dẫn file JPEG sẽ xuất ra</param>
    /// <returns>Đường dẫn file output đã hoàn thành</returns>
    Task<string> ComposePhotoStripAsync(
        IEnumerable<string> rawPhotoPaths,
        string templatePath,
        string eventName,
        DateTime eventDate,
        string outputPath);
}
