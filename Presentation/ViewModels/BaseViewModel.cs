using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Photobooth.Presentation.ViewModels;

/// <summary>
/// Base class cho tất cả ViewModel.
/// Cung cấp INotifyPropertyChanged và helper SetProperty[T].
/// </summary>
public abstract class BaseViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gán giá trị mới cho field và raise PropertyChanged nếu giá trị thay đổi.
    /// Dùng CallerMemberName để tự động lấy tên property, không cần truyền string cứng.
    /// </summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
