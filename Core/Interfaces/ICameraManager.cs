using System.Windows.Media.Imaging;

namespace Photobooth.Core.Interfaces;

/// <summary>Dữ liệu kèm theo event khi ảnh tải về xong từ máy ảnh</summary>
public class ImageDownloadedEventArgs(string filePath) : EventArgs
{
    /// <summary>Đường dẫn tuyệt đối file ảnh đã lưu trên máy tính</summary>
    public string FilePath { get; } = filePath;
}

/// <summary>Dữ liệu kèm theo event live view — một frame bitmap mới</summary>
public class LiveViewUpdateEventArgs(BitmapSource frame) : EventArgs
{
    /// <summary>Frame ảnh live view mới nhất, sẵn sàng bind lên WPF Image control</summary>
    public BitmapSource Frame { get; } = frame;
}

/// <summary>
/// Interface kết nối và điều khiển máy ảnh DSLR.
/// Dùng mô hình Event-driven: đặt handler rồi gọi lệnh, kết quả trả về qua event.
/// </summary>
public interface ICameraManager
{
    bool IsConnected { get; }
    bool IsLiveViewActive { get; }

    /// <summary>Kích hoạt sau khi ảnh từ máy ảnh tải xong về PC</summary>
    event EventHandler<ImageDownloadedEventArgs> OnImageDownloaded;

    /// <summary>Kích hoạt liên tục (~30fps) với frame live view mới nhất</summary>
    event EventHandler<LiveViewUpdateEventArgs> OnLiveViewUpdate;

    /// <summary>Kết nối và khởi tạo máy ảnh đầu tiên tìm được</summary>
    Task ConnectAsync();

    /// <summary>Ngắt kết nối, giải phóng EDSDK resources</summary>
    Task DisconnectAsync();

    /// <summary>Bật luồng live view (camera bắt đầu gửi frame liên tục)</summary>
    Task StartLiveViewAsync();

    /// <summary>Tắt luồng live view</summary>
    Task StopLiveViewAsync();

    /// <summary>Ra lệnh chụp một ảnh; ảnh sẽ về qua event OnImageDownloaded</summary>
    Task TakePictureAsync();
}
