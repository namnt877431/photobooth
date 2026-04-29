using System.Drawing;
using System.Drawing.Printing;
using System.Threading.Channels;
using Photobooth.Core.Interfaces;
using Photobooth.Core.Models;

namespace Photobooth.Infrastructure.Services;

/// <summary>
/// Service in ấn silent (không popup hộp thoại Windows).
/// Hàng đợi in dùng Channel[T] — mỗi job xử lý tuần tự trên background thread riêng.
/// UI thread không bao giờ bị block.
/// </summary>
public sealed class PrintService : IPrintService, IAsyncDisposable
{
    // Channel hoạt động theo kiểu producer/consumer:
    // EnqueueAsync() viết vào channel, vòng lặp nội bộ đọc và xử lý.
    private readonly Channel<PrintJob> _queue = Channel.CreateUnbounded<PrintJob>(
        new UnboundedChannelOptions { SingleReader = true });

    private readonly CancellationTokenSource _cts = new();
    private readonly Task _workerTask;

    public event EventHandler<PrintJob>? OnJobCompleted;

    public int QueueCount => _queue.Reader.Count;

    public PrintService()
    {
        // Khởi động background worker ngay khi service được tạo
        _workerTask = Task.Run(ProcessQueueAsync);
    }

    /// <summary>
    /// Thêm lệnh in vào hàng đợi. Trả về ngay, không chờ in xong.
    /// Gọi từ UI thread hoàn toàn an toàn.
    /// </summary>
    public async Task EnqueueAsync(PrintJob job)
    {
        job.Status = PrintJobStatus.Queued;
        await _queue.Writer.WriteAsync(job, _cts.Token);
    }

    /// <summary>Lấy tất cả tên máy in đang có trên hệ thống Windows</summary>
    public IReadOnlyList<string> GetAvailablePrinters()
    {
        var list = new List<string>();
        foreach (string name in PrinterSettings.InstalledPrinters)
            list.Add(name);
        return list;
    }

    /// <summary>
    /// Vòng lặp background: chờ job từ channel rồi in tuần tự.
    /// Chạy suốt vòng đời ứng dụng.
    /// </summary>
    private async Task ProcessQueueAsync()
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(_cts.Token))
        {
            try
            {
                job.Status = PrintJobStatus.Printing;
                await PrintSilentlyAsync(job);
                job.Status = PrintJobStatus.Completed;
            }
            catch (Exception ex)
            {
                job.Status       = PrintJobStatus.Failed;
                job.ErrorMessage = ex.Message;
            }
            finally
            {
                // Thông báo cho ViewModel biết job đã xong (thành công hoặc lỗi)
                OnJobCompleted?.Invoke(this, job);
            }
        }
    }

    /// <summary>
    /// In một file ảnh lên máy in chỉ định.
    /// Silent = StandardPrintController (không dialog, không preview).
    /// Mỗi lần in, tạo PrintDocument mới để tránh state lẫn nhau giữa các job.
    /// </summary>
    private static Task PrintSilentlyAsync(PrintJob job)
    {
        return Task.Run(() =>
        {
            Image? img = null;
            try
            {
                img = Image.FromFile(job.ImagePath);

                var doc = new PrintDocument();

                // Silent print: không hiện hộp thoại Windows, không hiện preview
                doc.PrintController = new StandardPrintController();

                // Chọn đúng máy in theo tên (VD: "DNP DS620")
                doc.PrinterSettings.PrinterName = job.PrinterName;

                if (!doc.PrinterSettings.IsValid)
                    throw new InvalidOperationException($"Không tìm thấy máy in: '{job.PrinterName}'");

                doc.PrinterSettings.Copies = (short)Math.Clamp(job.Copies, 1, 99);

                // Capture ảnh vào closure để dùng trong event handler
                var imageToPrint = img;

                doc.PrintPage += (_, e) =>
                {
                    if (e.Graphics is null || e.PageBounds.IsEmpty) return;

                    // Scale ảnh vừa khít trang in, giữ tỉ lệ
                    var pageBounds = e.PageBounds;
                    var imgRatio   = (float)imageToPrint.Width / imageToPrint.Height;
                    var pageRatio  = (float)pageBounds.Width   / pageBounds.Height;

                    int drawW, drawH;
                    if (imgRatio > pageRatio)
                    {
                        drawW = pageBounds.Width;
                        drawH = (int)(pageBounds.Width / imgRatio);
                    }
                    else
                    {
                        drawH = pageBounds.Height;
                        drawW = (int)(pageBounds.Height * imgRatio);
                    }

                    int drawX = (pageBounds.Width  - drawW) / 2;
                    int drawY = (pageBounds.Height - drawH) / 2;

                    e.Graphics.DrawImage(imageToPrint, drawX, drawY, drawW, drawH);
                };

                doc.Print();
            }
            finally
            {
                img?.Dispose();
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _queue.Writer.Complete();
        try { await _workerTask; } catch { /* bỏ qua OperationCancelled khi shutdown */ }
        _cts.Dispose();
    }
}
