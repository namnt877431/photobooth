using System.IO;
using System.Windows;
using Photobooth.Infrastructure.Camera;
using Photobooth.Infrastructure.Services;
using Photobooth.Presentation.ViewModels;

namespace Photobooth;

/// <summary>
/// Entry point của ứng dụng.
/// Khởi tạo các service và ViewModel thủ công (manual DI) — không cần container bên ngoài.
/// Thứ tự khởi tạo: Services → ViewModel → Window.
/// </summary>
public partial class App : Application
{
    // Giữ reference để Dispose khi shutdown
    private PrintService? _printService;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // ----------------------------------------------------------------
        // Cấu hình đường dẫn
        // ----------------------------------------------------------------
        string baseDir     = AppDomain.CurrentDomain.BaseDirectory;
        string downloadDir = Path.Combine(baseDir, "CameraDownloads");
        string outputDir   = Path.Combine(baseDir, "Output");

        // ----------------------------------------------------------------
        // Khởi tạo Services (Infrastructure layer)
        // ----------------------------------------------------------------
        var cameraManager  = new CameraManager(downloadDir);
        var imageService   = new ImageCompositionService();
        _printService      = new PrintService();

        // ----------------------------------------------------------------
        // Khởi tạo ViewModel (Presentation layer)
        // Inject các dependencies vào constructor
        // ----------------------------------------------------------------
        var mainViewModel = new MainViewModel(cameraManager, imageService, _printService)
        {
            OutputFolder    = outputDir,
            PrinterName     = "DNP DS620",   // Đổi thành tên máy in thực (xem Control Panel → Devices and Printers)
            TemplatesFolder = Path.Combine(baseDir, "Assets", "Templates"),
            AutoPrint       = false,         // Bật lại khi đã cài máy in thực
        };

        // ----------------------------------------------------------------
        // Tạo cửa sổ chính và gán DataContext
        // ----------------------------------------------------------------
        var mainWindow = new MainWindow
        {
            DataContext = mainViewModel
        };

        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Đảm bảo PrintService được dispose sạch khi tắt ứng dụng
        _ = _printService?.DisposeAsync();
        base.OnExit(e);
    }
}
