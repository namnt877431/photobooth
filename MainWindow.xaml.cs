using System.Windows;

namespace Photobooth;

/// <summary>
/// Shell window — không chứa logic, chỉ host MainView.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
