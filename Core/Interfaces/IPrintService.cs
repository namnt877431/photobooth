using Photobooth.Core.Models;

namespace Photobooth.Core.Interfaces;

/// <summary>
/// Service quản lý hàng đợi in ấn.
/// In ngầm (silent), không hiện hộp thoại Windows.
/// </summary>
public interface IPrintService
{
    /// <summary>Số lệnh in đang chờ trong hàng đợi</summary>
    int QueueCount { get; }

    /// <summary>Thêm lệnh in vào hàng đợi. Không block UI thread.</summary>
    Task EnqueueAsync(PrintJob job);

    /// <summary>Lấy danh sách tất cả máy in đang kết nối trên hệ thống</summary>
    IReadOnlyList<string> GetAvailablePrinters();

    /// <summary>Kích hoạt khi một lệnh in hoàn thành (thành công hoặc lỗi)</summary>
    event EventHandler<PrintJob> OnJobCompleted;
}
