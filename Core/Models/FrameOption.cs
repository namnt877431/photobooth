namespace Photobooth.Core.Models;

/// <summary>Đại diện cho một lựa chọn số lượng ảnh trong strip (2, 3, hoặc 4 ảnh).</summary>
public sealed class FrameOption
{
    public int    PhotoCount { get; init; }
    public string Name      { get; init; } = "";
    public string Subtitle  { get; init; } = "";

    /// <summary>Tạo sẵn 3 lựa chọn mặc định</summary>
    public static IReadOnlyList<FrameOption> Defaults =>
    [
        new() { PhotoCount = 2, Name = "2 ảnh",  Subtitle = "Đôi · Phong cách tối giản" },
        new() { PhotoCount = 3, Name = "3 ảnh",  Subtitle = "Bộ 3 · Cân đối" },
        new() { PhotoCount = 4, Name = "4 ảnh",  Subtitle = "Bộ 4 · Đầy đủ nhất" },
    ];
}
