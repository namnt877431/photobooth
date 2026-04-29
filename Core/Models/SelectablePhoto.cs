using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace Photobooth.Core.Models;

/// <summary>
/// Ảnh đã chụp kèm trạng thái được chọn hay không.
/// Dùng trong bước "Chọn hình" — user tap để bật/tắt từng ảnh.
/// </summary>
public sealed class SelectablePhoto : INotifyPropertyChanged
{
    public string       FilePath  { get; init; } = "";
    public BitmapSource Thumbnail { get; init; } = null!;

    private bool _isSelected = true;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
