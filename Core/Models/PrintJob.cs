namespace Photobooth.Core.Models;

/// <summary>Trạng thái của một lệnh in trong hàng đợi.</summary>
public enum PrintJobStatus
{
    Queued,
    Printing,
    Completed,
    Failed
}

/// <summary>
/// Đại diện cho một lệnh in trong hàng đợi.
/// PrintService xử lý các job này tuần tự, không block UI.
/// </summary>
public class PrintJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string ImagePath { get; init; }
    public required string PrinterName { get; init; }
    public int Copies { get; init; } = 1;
    public PrintJobStatus Status { get; set; } = PrintJobStatus.Queued;
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.Now;
}
