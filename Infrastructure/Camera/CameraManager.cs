using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Photobooth.Core.Interfaces;

namespace Photobooth.Infrastructure.Camera;

/// <summary>
/// Quản lý kết nối và điều khiển máy ảnh Canon qua EDSDK.
/// Dùng mô hình Event-driven: lệnh gửi đi bất đồng bộ, kết quả trả về qua event.
///
/// HƯỚNG DẪN TÍCH HỢP EDSDK THỰC:
/// 1. Thêm file EDSDK.dll và thư viện wrapper C# vào dự án.
/// 2. Tìm comment "// [EDSDK]" và thay thế bằng lời gọi API thực.
/// 3. Các hàm cần thiết: EdsInitializeSDK, EdsGetCameraList, EdsOpenSession,
///    EdsSendCommand, EdsStartLiveview, EdsDownloadEvfImage, EdsRelease.
/// </summary>
public sealed class CameraManager : ICameraManager, IDisposable
{
    public bool IsConnected     { get; private set; }
    public bool IsLiveViewActive { get; private set; }

    public event EventHandler<ImageDownloadedEventArgs>? OnImageDownloaded;
    public event EventHandler<LiveViewUpdateEventArgs>?  OnLiveViewUpdate;

    // Token để dừng vòng lặp live view khi cần
    private CancellationTokenSource? _liveViewCts;

    // Thư mục lưu ảnh tải về từ máy ảnh
    private readonly string _downloadFolder;

    public CameraManager(string downloadFolder)
    {
        _downloadFolder = downloadFolder;
        Directory.CreateDirectory(_downloadFolder);
    }

    /// <summary>
    /// Kết nối và khởi tạo máy ảnh đầu tiên tìm được.
    /// Ném ngoại lệ nếu không có máy ảnh nào được kết nối.
    /// </summary>
    public async Task ConnectAsync()
    {
        await Task.Run(() =>
        {
            // [EDSDK] EdsInitializeSDK();
            // [EDSDK] EdsGetCameraList(out cameraListRef);
            // [EDSDK] EdsGetChildAtIndex(cameraListRef, 0, out cameraRef);
            // [EDSDK] EdsOpenSession(cameraRef);
            // [EDSDK] Đặt EdsObjectEventHandler để nhận callback khi ảnh về

            // Stub: giả lập kết nối thành công sau 500ms
            Thread.Sleep(500);
            IsConnected = true;
        });
    }

    /// <summary>
    /// Ngắt kết nối an toàn: dừng live view trước, rồi mới đóng session.
    /// </summary>
    public async Task DisconnectAsync()
    {
        if (IsLiveViewActive)
            await StopLiveViewAsync();

        await Task.Run(() =>
        {
            // [EDSDK] EdsCloseSession(cameraRef);
            // [EDSDK] EdsRelease(cameraRef);
            // [EDSDK] EdsTerminateSDK();

            IsConnected = false;
        });
    }

    /// <summary>
    /// Bật live view: camera bắt đầu gửi frame liên tục.
    /// Vòng lặp đọc frame chạy trên background thread riêng (~30fps).
    /// Mỗi frame mới sẽ kích hoạt event OnLiveViewUpdate.
    /// </summary>
    public async Task StartLiveViewAsync()
    {
        if (!IsConnected) throw new InvalidOperationException("Camera chưa được kết nối.");
        if (IsLiveViewActive) return;

        // [EDSDK] EdsSendStatusCommand(cameraRef, kEdsCameraStatusCommand_UILock, 0);
        // [EDSDK] EdsSetPropertyData(cameraRef, kEdsPropID_Evf_OutputDevice, ..., kEdsEvfOutputDevice_PC);

        IsLiveViewActive = true;
        _liveViewCts     = new CancellationTokenSource();
        var token        = _liveViewCts.Token;

        // Vòng lặp live view chạy nền, không block UI
        await Task.Run(() => LiveViewLoop(token), token);
    }

    /// <summary>Tắt luồng live view và giải phóng tài nguyên liên quan.</summary>
    public async Task StopLiveViewAsync()
    {
        if (!IsLiveViewActive) return;

        _liveViewCts?.Cancel();
        IsLiveViewActive = false;

        await Task.Run(() =>
        {
            // [EDSDK] EdsSetPropertyData(cameraRef, kEdsPropID_Evf_OutputDevice, ..., 0);
            // [EDSDK] EdsSendStatusCommand(cameraRef, kEdsCameraStatusCommand_UIUnLock, 0);
        });
    }

    /// <summary>
    /// Ra lệnh chụp một ảnh.
    /// Ảnh sẽ tự động tải về qua EDSDK callback và kích hoạt event OnImageDownloaded.
    /// </summary>
    public async Task TakePictureAsync()
    {
        if (!IsConnected) throw new InvalidOperationException("Camera chưa được kết nối.");

        await Task.Run(() =>
        {
            // [EDSDK] EdsSendCommand(cameraRef, kEdsCameraCommand_TakePicture, 0);
            // Sau khi chụp, EDSDK callback kEdsObjectEvent_DirItemCreated sẽ tự kích hoạt
            // và ta gọi DownloadImage() trong callback đó.

            // Stub: giả lập chụp ảnh và tải file về sau 1 giây
            Thread.Sleep(1000);
            string fakePhotoPath = SimulateImageDownload();

            // Kích hoạt event để ViewModel nhận biết ảnh đã về
            OnImageDownloaded?.Invoke(this, new ImageDownloadedEventArgs(fakePhotoPath));
        });
    }

    // -----------------------------------------------------------------------
    // PRIVATE HELPERS
    // -----------------------------------------------------------------------

    /// <summary>
    /// Vòng lặp đọc frame live view từ camera liên tục (~30fps).
    /// Mỗi frame được convert sang BitmapSource và raise qua event.
    /// </summary>
    private void LiveViewLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                // [EDSDK] EdsCreateMemoryStream(0, out streamRef);
                // [EDSDK] EdsCreateEvfImageRef(streamRef, out evfImageRef);
                // [EDSDK] EdsDownloadEvfImage(cameraRef, evfImageRef);
                // [EDSDK] Đọc dữ liệu JPEG từ streamRef → decode thành BitmapSource

                // Stub: tạo frame giả (solid color thay đổi theo thời gian)
                var frame = GenerateFakeFrame();

                // Raise event trên background thread (ViewModel sẽ marshal sang UI thread)
                OnLiveViewUpdate?.Invoke(this, new LiveViewUpdateEventArgs(frame));

                // ~30fps
                Thread.Sleep(33);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Lỗi đọc frame đơn lẻ không dừng toàn bộ live view
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>
    /// [STUB] Tạo BitmapSource màu gradient để test live view khi không có camera thật.
    /// Thay thế bằng code decode JPEG từ EDSDK stream trong production.
    /// BitmapSource phải được tạo trên UI thread hoặc freeze() để cross-thread.
    /// </summary>
    private static BitmapSource GenerateFakeFrame()
    {
        const int W = 640, H = 480;
        var pixels = new byte[W * H * 4]; // BGRA
        byte blue  = (byte)(DateTime.Now.Millisecond / 4);

        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i]     = blue;           // B
            pixels[i + 1] = 30;             // G
            pixels[i + 2] = 80;             // R
            pixels[i + 3] = 255;            // A
        }

        var bitmap = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, pixels, W * 4);

        // Freeze() cho phép dùng BitmapSource từ nhiều thread khác nhau (quan trọng!)
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// [STUB] Giả lập tải ảnh về: tạo file JPEG nhỏ trong thư mục download.
    /// Thay thế bằng EdsDownload() / EdsDownloadComplete() trong production.
    /// </summary>
    private string SimulateImageDownload()
    {
        string fileName = $"photo_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg";
        string filePath = Path.Combine(_downloadFolder, fileName);

        // Tạo ảnh JPEG nhỏ (solid grey) làm placeholder
        using var skBitmap = new SkiaSharp.SKBitmap(640, 480);
        skBitmap.Erase(SkiaSharp.SKColors.DimGray);
        using var skImage = SkiaSharp.SKImage.FromBitmap(skBitmap);
        using var data    = skImage.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 80);
        using var fs      = File.OpenWrite(filePath);
        data.SaveTo(fs);

        return filePath;
    }

    public void Dispose()
    {
        _liveViewCts?.Cancel();
        _liveViewCts?.Dispose();
    }
}
