using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Photobooth.Core.Interfaces;
using Photobooth.Core.Models;
using SkiaSharp;

namespace Photobooth.Presentation.ViewModels;

// ============================================================
// State machine — 5 bước của luồng photobooth
// ============================================================
public enum AppState
{
    SelectFrame,    // Bước 1: chọn số ảnh (2 / 3 / 4)
    SelectTemplate, // Bước 2: chọn khung thiết kế
    Capturing,      // Bước 3: chụp hình
    SelectPhotos,   // Bước 4: xem và chọn hình
    Printing        // Bước 5: xem trước + in
}

public sealed class MainViewModel : BaseViewModel
{
    private readonly ICameraManager _camera;
    private readonly IImageService  _imageService;
    private readonly IPrintService  _printService;
    private readonly Dispatcher     _dispatcher;

    private readonly Lock         _photosLock        = new();
    private readonly List<string> _capturedFilePaths = [];

    // Dùng để cancel session chụp khi nhấn Back
    private CancellationTokenSource? _captureCts;

    // ============================================================
    // State
    // ============================================================

    private AppState _state = AppState.SelectFrame;
    public AppState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsSelectFrame));
                OnPropertyChanged(nameof(IsSelectTemplate));
                OnPropertyChanged(nameof(IsCapturing));
                OnPropertyChanged(nameof(IsSelectPhotos));
                OnPropertyChanged(nameof(IsPrinting));
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(StepLabel));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsSelectFrame    => State == AppState.SelectFrame;
    public bool IsSelectTemplate => State == AppState.SelectTemplate;
    public bool IsCapturing      => State == AppState.Capturing;
    public bool IsSelectPhotos   => State == AppState.SelectPhotos;
    public bool IsPrinting       => State == AppState.Printing;
    public bool CanGoBack        => State is AppState.SelectTemplate
                                           or AppState.SelectPhotos
                                           or AppState.Printing;

    /// <summary>Label bước hiện tại — hiển thị trong header</summary>
    public string StepLabel => State switch
    {
        AppState.SelectFrame    => "Bước 1 / 4  —  Chọn số ảnh",
        AppState.SelectTemplate => "Bước 2 / 4  —  Chọn khung",
        AppState.Capturing      => "Bước 3 / 4  —  Chụp hình",
        AppState.SelectPhotos   => "Bước 4 / 4  —  Chọn hình",
        AppState.Printing       => "Hoàn thành  —  In ảnh",
        _                       => ""
    };

    // ============================================================
    // Data Collections
    // ============================================================

    public ObservableCollection<FrameOption>     FrameOptions   { get; } = [];
    public ObservableCollection<TemplateOption>  TemplateOptions { get; } = [];
    public ObservableCollection<SelectablePhoto> CapturedPhotos  { get; } = [];

    private FrameOption?    _selectedFrame;
    public  FrameOption?    SelectedFrame
    {
        get => _selectedFrame;
        private set => SetProperty(ref _selectedFrame, value);
    }

    private TemplateOption? _selectedTemplate;
    public  TemplateOption? SelectedTemplate
    {
        get => _selectedTemplate;
        private set => SetProperty(ref _selectedTemplate, value);
    }

    // ============================================================
    // UI State Properties
    // ============================================================

    private BitmapSource? _liveViewImage;
    public  BitmapSource? LiveViewImage
    {
        get => _liveViewImage;
        private set => SetProperty(ref _liveViewImage, value);
    }

    private BitmapSource? _composedPreview;
    /// <summary>Ảnh đã ghép — hiển thị bước 4 (SelectPhotos) và bước 5 (Printing)</summary>
    public  BitmapSource? ComposedPreview
    {
        get => _composedPreview;
        private set => SetProperty(ref _composedPreview, value);
    }

    private string _statusMessage = "Sẵn sàng";
    public  string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    private string _countdownText = string.Empty;
    public  string CountdownText
    {
        get => _countdownText;
        private set
        {
            if (SetProperty(ref _countdownText, value))
                OnPropertyChanged(nameof(IsCountingDown));
        }
    }
    public bool IsCountingDown => !string.IsNullOrEmpty(_countdownText);

    private int _currentShot;
    public  int CurrentShot
    {
        get => _currentShot;
        private set => SetProperty(ref _currentShot, value);
    }

    private int _photoCount = 4;
    public  int PhotoCount
    {
        get => _photoCount;
        private set => SetProperty(ref _photoCount, value);
    }

    private int _printQueueCount;
    public  int PrintQueueCount
    {
        get => _printQueueCount;
        private set => SetProperty(ref _printQueueCount, value);
    }

    private string? _lastOutputPath;

    // ============================================================
    // Settings
    // ============================================================

    public string OutputFolder { get; set; } = "Output";
    public string PrinterName  { get; set; } = "DNP DS620";
    public bool   AutoPrint    { get; set; } = false;

    public string TemplatesFolder { get; set; } = @"Assets\Templates";
    public string EventName       { get; set; } = "Photobooth";

    // ============================================================
    // Commands
    // ============================================================

    public RelayCommand      SelectFrameCommand    { get; }  // param: FrameOption
    public RelayCommand      SelectTemplateCommand { get; }  // param: TemplateOption
    public RelayCommand      BackCommand           { get; }
    public RelayCommand      TogglePhotoCommand    { get; }  // param: SelectablePhoto
    public AsyncRelayCommand ProceedToPrintCommand { get; }
    public AsyncRelayCommand PrintCommand          { get; }
    public RelayCommand      StartOverCommand      { get; }

    // ============================================================
    // Constructor
    // ============================================================

    public MainViewModel(ICameraManager camera, IImageService imageService, IPrintService printService)
    {
        _camera       = camera;
        _imageService = imageService;
        _printService = printService;
        _dispatcher   = Dispatcher.CurrentDispatcher;

        _camera.OnLiveViewUpdate     += HandleLiveViewUpdate;
        _camera.OnImageDownloaded    += HandleImageDownloaded;
        _printService.OnJobCompleted += HandlePrintJobCompleted;

        SelectFrameCommand    = new RelayCommand(DoSelectFrame);
        SelectTemplateCommand = new RelayCommand(DoSelectTemplate);
        BackCommand           = new RelayCommand(DoBack, _ => CanGoBack);
        TogglePhotoCommand    = new RelayCommand(DoTogglePhoto);
        ProceedToPrintCommand = new AsyncRelayCommand(DoProceedToPrintAsync,
                                    _ => IsSelectPhotos && CapturedPhotos.Any(p => p.IsSelected));
        PrintCommand          = new AsyncRelayCommand(DoPrintAsync, _ => IsPrinting);
        StartOverCommand      = new RelayCommand(_ => DoStartOver());

        // Tải frame options và khởi động
        foreach (var f in FrameOption.Defaults) FrameOptions.Add(f);
        _ = InitAsync();
    }

    // ============================================================
    // Init
    // ============================================================

    private async Task InitAsync()
    {
        try
        {
            await LoadTemplatesAsync();
            StatusMessage = "Chọn số ảnh để bắt đầu";

            await _camera.ConnectAsync();
            await _camera.StartLiveViewAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Lỗi khởi động: {ex.Message}";
        }
    }

    /// <summary>Quét thư mục TemplatesFolder, load thumbnail cho mỗi file tìm được.</summary>
    private async Task LoadTemplatesAsync()
    {
        TemplateOptions.Clear();
        TemplateOptions.Add(TemplateOption.CreateDefault());

        if (!Directory.Exists(TemplatesFolder)) return;

        var files = Directory.EnumerateFiles(TemplatesFolder, "*.*")
                             .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                                      || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                             .OrderBy(f => f);

        foreach (var file in files)
        {
            var opt = new TemplateOption
            {
                FilePath = file,
                Name     = Path.GetFileNameWithoutExtension(file),
            };
            TemplateOptions.Add(opt);

            // Load thumbnail bất đồng bộ rồi gán sau
            opt.Thumbnail = await LoadThumbnailAsync(file, 220);
        }
    }

    // ============================================================
    // Bước 1: Chọn frame
    // ============================================================

    private void DoSelectFrame(object? param)
    {
        if (param is not FrameOption option) return;
        SelectedFrame = option;
        PhotoCount    = option.PhotoCount;
        State         = AppState.SelectTemplate;
        StatusMessage = "Chọn khung ảnh cho bộ ảnh của bạn";
    }

    // ============================================================
    // Bước 2: Chọn template → tự động bắt đầu chụp
    // ============================================================

    private void DoSelectTemplate(object? param)
    {
        if (param is not TemplateOption template) return;
        SelectedTemplate = template;
        _ = StartCaptureAsync();
    }

    // ============================================================
    // Bước 3: Chụp hình
    // ============================================================

    private async Task StartCaptureAsync()
    {
        _captureCts = new CancellationTokenSource();
        var token   = _captureCts.Token;

        lock (_photosLock) _capturedFilePaths.Clear();
        CapturedPhotos.Clear();
        ComposedPreview  = null;
        _lastOutputPath  = null;
        CurrentShot      = 0;
        State            = AppState.Capturing;

        try
        {
            for (int shot = 1; shot <= PhotoCount; shot++)
            {
                token.ThrowIfCancellationRequested();

                CurrentShot   = shot;
                StatusMessage = $"Chuẩn bị chụp ảnh {shot}/{PhotoCount}";
                await CountdownAsync(3, token);

                token.ThrowIfCancellationRequested();

                StatusMessage = "Chụp!";
                await _camera.TakePictureAsync();

                if (shot < PhotoCount)
                    await Task.Delay(700, token);
            }

            // Chuyển sang bước 4 sau khi chụp xong
            await TransitionToSelectPhotosAsync();
        }
        catch (OperationCanceledException)
        {
            // User nhấn Back → quay về SelectTemplate
        }
        catch (Exception ex)
        {
            StatusMessage = $"Lỗi: {ex.Message}";
            State         = AppState.SelectTemplate;
        }
        finally
        {
            CountdownText = string.Empty;
            _captureCts?.Dispose();
            _captureCts = null;
        }
    }

    private async Task CountdownAsync(int seconds, CancellationToken token)
    {
        for (int i = seconds; i > 0; i--)
        {
            token.ThrowIfCancellationRequested();
            CountdownText = i.ToString();
            await Task.Delay(1000, token);
        }
        CountdownText = string.Empty;
    }

    // ============================================================
    // Bước 4: Chọn hình
    // ============================================================

    private async Task TransitionToSelectPhotosAsync()
    {
        StatusMessage = "Đang xử lý ảnh...";

        List<string> paths;
        lock (_photosLock) paths = [.. _capturedFilePaths];

        if (paths.Count == 0)
        {
            StatusMessage = "Không có ảnh nào được tải về.";
            State         = AppState.SelectTemplate;
            return;
        }

        // Load thumbnails song song
        var thumbTasks = paths.Select(p => LoadThumbnailAsync(p, 280));
        var thumbs     = await Task.WhenAll(thumbTasks);

        CapturedPhotos.Clear();
        for (int i = 0; i < paths.Count; i++)
        {
            CapturedPhotos.Add(new SelectablePhoto
            {
                FilePath  = paths[i],
                Thumbnail = thumbs[i] ?? CreatePlaceholderThumb(),
            });
        }

        // Ghép ảnh trước để show preview ngay lập tức
        StatusMessage = "Đang tạo bản xem trước...";
        await RecomposePreviewAsync();

        StatusMessage = "Chọn hình bạn muốn giữ lại";
        State         = AppState.SelectPhotos;
    }

    private void DoTogglePhoto(object? param)
    {
        if (param is not SelectablePhoto photo) return;
        photo.IsSelected = !photo.IsSelected;
        RelayCommand.RaiseCanExecuteChanged();

        // Ghép lại preview bất đồng bộ khi user thay đổi lựa chọn
        _ = RecomposePreviewAsync();
    }

    /// <summary>Ghép ảnh được chọn với template đã chọn và cập nhật ComposedPreview.</summary>
    private async Task RecomposePreviewAsync()
    {
        var selectedPaths = CapturedPhotos
            .Where(p => p.IsSelected)
            .Select(p => p.FilePath)
            .ToList();

        if (selectedPaths.Count == 0)
        {
            ComposedPreview = null;
            return;
        }

        Directory.CreateDirectory(OutputFolder);
        string outputPath = Path.Combine(OutputFolder,
            $"preview_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");

        try
        {
            string resultPath = await _imageService.ComposePhotoStripAsync(
                rawPhotoPaths: selectedPaths,
                templatePath:  SelectedTemplate?.FilePath ?? "",
                eventName:     EffectiveEventName,
                eventDate:     DateTime.Now,
                outputPath:    outputPath);

            _lastOutputPath = resultPath;
            ComposedPreview = await LoadThumbnailAsync(resultPath, 600);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Lỗi ghép ảnh: {ex.Message}";
        }
    }

    // ============================================================
    // Bước 5: In
    // ============================================================

    private async Task DoProceedToPrintAsync(object? _)
    {
        StatusMessage = "Đang ghép ảnh hoàn chỉnh...";
        await RecomposePreviewAsync();
        State         = AppState.Printing;
        StatusMessage = "Sẵn sàng in";
    }

    private async Task DoPrintAsync(object? _)
    {
        if (_lastOutputPath is null) return;

        StatusMessage = "Đang gửi lệnh in...";
        var job = new PrintJob
        {
            ImagePath   = _lastOutputPath,
            PrinterName = PrinterName,
            Copies      = 1
        };
        await _printService.EnqueueAsync(job);
        PrintQueueCount = _printService.QueueCount;
        StatusMessage   = "Đã gửi! Đang in...";
    }

    private void DoStartOver()
    {
        ComposedPreview  = null;
        _lastOutputPath  = null;
        State            = AppState.SelectFrame;
        StatusMessage    = "Chọn số ảnh để bắt đầu";
    }

    // ============================================================
    // Back navigation
    // ============================================================

    private void DoBack(object? _)
    {
        switch (State)
        {
            case AppState.SelectTemplate:
                State         = AppState.SelectFrame;
                StatusMessage = "Chọn số ảnh để bắt đầu";
                break;

            case AppState.Capturing:
                _captureCts?.Cancel();
                State         = AppState.SelectTemplate;
                StatusMessage = "Chọn khung ảnh";
                break;

            case AppState.SelectPhotos:
                // Cho phép chụp lại từ đầu
                _ = StartCaptureAsync();
                break;

            case AppState.Printing:
                State         = AppState.SelectPhotos;
                StatusMessage = "Chọn hình bạn muốn giữ lại";
                break;
        }
    }

    // ============================================================
    // Camera Event Handlers
    // ============================================================

    private void HandleLiveViewUpdate(object? sender, LiveViewUpdateEventArgs e)
        => _dispatcher.InvokeAsync(() => LiveViewImage = e.Frame, DispatcherPriority.Render);

    private void HandleImageDownloaded(object? sender, ImageDownloadedEventArgs e)
    {
        lock (_photosLock) _capturedFilePaths.Add(e.FilePath);
        _dispatcher.InvokeAsync(() =>
        {
            int count;
            lock (_photosLock) count = _capturedFilePaths.Count;
            StatusMessage = $"Đã nhận ảnh {count} / {PhotoCount}";
        });
    }

    private void HandlePrintJobCompleted(object? sender, PrintJob job)
    {
        _dispatcher.InvokeAsync(() =>
        {
            PrintQueueCount = _printService.QueueCount;
            StatusMessage   = job.Status == PrintJobStatus.Completed
                ? "In xong! Nhấn Bắt đầu lại để tiếp tục."
                : $"Lỗi in: {job.ErrorMessage}";

            if (job.Status == PrintJobStatus.Completed)
                State = AppState.SelectFrame;
        });
    }

    // ============================================================
    // Helpers
    // ============================================================

    private static Task<BitmapSource?> LoadThumbnailAsync(string path, int maxDim)
        => Task.Run<BitmapSource?>(() =>
        {
            if (!File.Exists(path)) return null;
            using var src   = SKBitmap.Decode(path);
            if (src is null) return null;
            float    ratio  = Math.Min((float)maxDim / src.Width, (float)maxDim / src.Height);
            int      w      = Math.Max(1, (int)(src.Width  * ratio));
            int      h      = Math.Max(1, (int)(src.Height * ratio));
            using var thumb = src.Resize(new SKImageInfo(w, h), SKFilterQuality.Medium);
            using var img   = SKImage.FromBitmap(thumb);
            using var data  = img.Encode(SKEncodedImageFormat.Png, 100);
            if (data is null) return null;
            using var ms    = new System.IO.MemoryStream();
            data.SaveTo(ms);
            ms.Seek(0, System.IO.SeekOrigin.Begin);
            var bmp = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            bmp.Freeze();
            return (BitmapSource)bmp;
        });

    private static BitmapSource CreatePlaceholderThumb()
    {
        using var bmp  = new SKBitmap(160, 120);
        bmp.Erase(new SKColor(30, 46, 69));
        using var img  = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var ms   = new System.IO.MemoryStream();
        data.SaveTo(ms);
        ms.Seek(0, System.IO.SeekOrigin.Begin);
        var src = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        src.Freeze();
        return src;
    }

    private string EffectiveEventName => _selectedTemplate?.IsDefault == false
        ? Path.GetFileNameWithoutExtension(_selectedTemplate.FilePath)
        : "Photobooth";
}
