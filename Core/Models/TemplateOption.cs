using System.Windows.Media.Imaging;

namespace Photobooth.Core.Models;

/// <summary>
/// Đại diện cho một file template/khung được thiết kế sẵn.
/// Thumbnail được load bất đồng bộ sau khi object được tạo.
/// </summary>
public sealed class TemplateOption
{
    /// <summary>Đường dẫn đầy đủ tới file .png/.jpg của template. Rỗng = không dùng khung.</summary>
    public string      FilePath  { get; init; } = "";
    public string      Name      { get; init; } = "";
    public BitmapSource? Thumbnail { get; set; }

    public bool IsDefault => string.IsNullOrEmpty(FilePath);

    public static TemplateOption CreateDefault() => new()
    {
        FilePath  = "",
        Name      = "Không có khung",
        Thumbnail = null,
    };
}
