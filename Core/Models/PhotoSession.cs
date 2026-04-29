namespace Photobooth.Core.Models;

/// <summary>
/// Đại diện cho một phiên chụp ảnh hoàn chỉnh.
/// Chứa đường dẫn các ảnh gốc và ảnh đã ghép xong.
/// </summary>
public class PhotoSession
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedAt { get; init; } = DateTime.Now;

    /// <summary>Tên sự kiện hiển thị trên ảnh output (VD: "Wedding 2025")</summary>
    public string EventName { get; set; } = string.Empty;

    /// <summary>Danh sách đường dẫn tuyệt đối các ảnh gốc vừa chụp (3-4 ảnh)</summary>
    public List<string> RawPhotoPaths { get; set; } = [];

    /// <summary>Đường dẫn file ảnh đã ghép xong, sẵn sàng để in</summary>
    public string? ComposedOutputPath { get; set; }

    /// <summary>Template đang dùng để ghép ảnh</summary>
    public string TemplatePath { get; set; } = string.Empty;

    public bool IsComplete => ComposedOutputPath is not null;
}
