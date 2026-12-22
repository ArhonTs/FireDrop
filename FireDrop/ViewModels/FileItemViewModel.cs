using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FireDrop.Core;
using FireDrop.Controls;

namespace FireDrop.ViewModels;

public sealed class FileItemViewModel : INotifyPropertyChanged
{
    private static readonly Brush ImageBg = BrushFactory.Frozen(Color.FromArgb(30, 52, 211, 153));
    private static readonly Brush ImageFg = BrushFactory.Frozen(Color.FromRgb(110, 231, 183));
    private static readonly Brush VideoBg = BrushFactory.Frozen(Color.FromArgb(30, 167, 139, 250));
    private static readonly Brush VideoFg = BrushFactory.Frozen(Color.FromRgb(196, 181, 253));
    private static readonly Brush AudioBg = BrushFactory.Frozen(Color.FromArgb(30, 244, 114, 182));
    private static readonly Brush AudioFg = BrushFactory.Frozen(Color.FromRgb(249, 168, 212));
    private static readonly Brush ArchiveBg = BrushFactory.Frozen(Color.FromArgb(30, 251, 191, 36));
    private static readonly Brush ArchiveFg = BrushFactory.Frozen(Color.FromRgb(252, 211, 77));
    private static readonly Brush DocBg = BrushFactory.Frozen(Color.FromArgb(30, 96, 165, 250));
    private static readonly Brush DocFg = BrushFactory.Frozen(Color.FromRgb(147, 197, 253));
    private static readonly Brush OtherBg = BrushFactory.Frozen(Color.FromArgb(30, 148, 163, 184));
    private static readonly Brush OtherFg = BrushFactory.Frozen(Color.FromRgb(203, 213, 225));
    private static readonly Brush AppBg = BrushFactory.Frozen(Color.FromArgb(30, 45, 212, 191));
    private static readonly Brush AppFg = BrushFactory.Frozen(Color.FromRgb(94, 234, 212));
    private static readonly Brush AccentBrush = BrushFactory.Frozen(Color.FromRgb(34, 211, 238));
    private static readonly Brush SuccessBrush = BrushFactory.Frozen(Color.FromRgb(52, 211, 153));
    private static readonly Brush DangerBrush = BrushFactory.Frozen(Color.FromRgb(251, 113, 133));

    private readonly long _size;
    private string _fileName;
    private string _fullPath;
    private string _extensionText;
    private Brush _iconBackground;
    private Brush _iconForeground;
    private Brush _progressBrush = AccentBrush;
    private string _statusText = "Передача";
    private string _speedText = string.Empty;
    private string _timeText = "сейчас";
    private double _progress;
    private bool _isActive = true;
    private bool _isCompleted;
    private bool _isFailed;
    private ImageSource? _thumbnail;

    public FileItemViewModel(TransferInfo info)
    {
        Id = info.Id;
        _fileName = info.FileName;
        _fullPath = info.FullPath;
        _size = info.Size;
        StartedAt = info.StartedAt;
        _extensionText = "FILE";
        _iconBackground = OtherBg;
        _iconForeground = OtherFg;
        ApplyVisual();
    }

    public FileItemViewModel(ActiveTransferInfo info)
        : this(new TransferInfo(
            info.Id,
            info.FileName,
            string.Empty,
            info.Size,
            info.StartedAt,
            null,
            0,
            null))
    {
        ApplyProgress(info);
    }

    /// <summary>Rebuilds a row of the received-files list from the saved history.</summary>
    public static FileItemViewModel FromHistory(HistoryEntry entry)
    {
        var info = new TransferInfo(
            "h:" + entry.FullPath.GetHashCode().ToString("x"),
            entry.FileName,
            entry.FullPath,
            entry.Size,
            entry.CompletedAt,
            entry.CompletedAt,
            entry.Speed,
            null);

        var item = new FileItemViewModel(info);
        item.Complete(info);
        return item;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; }
    public DateTime StartedAt { get; }
    public DateTime? CompletedAt { get; private set; }
    public long Size => _size;
    public bool IsActive => _isActive;
    public bool IsCompleted => _isCompleted;
    public bool IsFailed => _isFailed;

    public string FileName
    {
        get => _fileName;
        private set => SetField(ref _fileName, value);
    }

    public string FullPath
    {
        get => _fullPath;
        private set => SetField(ref _fullPath, value);
    }

    public string SizeText => UploadManager.FormatBytes(_size);
    public string ExtensionText => _extensionText;
    public Brush IconBackground => _iconBackground;
    public Brush IconForeground => _iconForeground;
    public Brush ProgressBrush => _progressBrush;
    public string StatusText => _statusText;
    public string SpeedText => _speedText;
    public string TimeText => _timeText;
    public double Progress => _progress;
    public string ProgressText => $"{_progress:0}%";
    public string Tooltip => string.IsNullOrWhiteSpace(_fullPath) ? FileName : _fullPath;
    public string AutomationName => $"{FileName}, {SizeText}, {StatusText}";

    /// <summary>Small preview of a received image; null until it is decoded.</summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        private set
        {
            if (ReferenceEquals(_thumbnail, value)) return;
            _thumbnail = value;
            Notify(nameof(Thumbnail));
            Notify(nameof(ThumbnailVisibility));
            Notify(nameof(IconVisibility));
        }
    }

    public Visibility ThumbnailVisibility => _thumbnail is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility IconVisibility => _thumbnail is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Decodes a small preview in the background so a folder of photos stays responsive.</summary>
    public void LoadThumbnail()
    {
        if (_thumbnail is not null) return;
        if (string.IsNullOrEmpty(_fullPath) || !File.Exists(_fullPath)) return;
        if (!FileCategories.IsImage(_fileName)) return;

        var path = _fullPath;
        _ = Task.Run(() =>
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                image.DecodePixelWidth = 96;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();

                // The property is bound from the UI, but WPF marshals property change
                // notifications for frozen images fine; setting it from the pool is safe.
                Thumbnail = image;
            }
            catch
            {
                // A broken or unsupported image simply keeps the letter icon.
            }
        });
    }

    public void ApplyProgress(ActiveTransferInfo info)
    {
        if (_isCompleted || _isFailed) return;
        _isActive = true;
        _progress = info.Size > 0
            ? Math.Clamp(info.ReceivedBytes * 100.0 / info.Size, 0, 100)
            : 0;
        _statusText = "Передача";
        _speedText = FormatSpeed(info.Speed);
        _progressBrush = AccentBrush;
        _timeText = "сейчас";
        Notify(nameof(Progress));
        Notify(nameof(ProgressText));
        Notify(nameof(StatusText));
        Notify(nameof(SpeedText));
        Notify(nameof(ProgressBrush));
        Notify(nameof(TimeText));
        Notify(nameof(IsActive));
    }

    public void Complete(TransferInfo info)
    {
        FileName = info.FileName;
        FullPath = info.FullPath;
        var completedAt = info.CompletedAt ?? DateTime.Now;
        CompletedAt = completedAt.Kind == DateTimeKind.Utc ? completedAt.ToLocalTime() : completedAt;
        _isActive = false;
        _isCompleted = true;
        _isFailed = false;
        _progress = 100;
        _statusText = "Готово";
        _speedText = FormatSpeed(info.AvgBytesPerSecond);
        _progressBrush = SuccessBrush;
        _timeText = CompletedAt.Value.ToString("HH:mm", CultureInfo.CurrentCulture);
        ApplyVisual();
        Notify(nameof(IsActive));
        Notify(nameof(IsCompleted));
        Notify(nameof(IsFailed));
        Notify(nameof(Progress));
        Notify(nameof(ProgressText));
        Notify(nameof(StatusText));
        Notify(nameof(SpeedText));
        Notify(nameof(ProgressBrush));
        Notify(nameof(TimeText));
        Notify(nameof(Tooltip));

        LoadThumbnail();
    }

    public void Fail(string reason)
    {
        _isActive = false;
        _isCompleted = false;
        _isFailed = true;
        _statusText = "Не удалось";
        _speedText = string.IsNullOrWhiteSpace(reason) ? "Ошибка" : reason;
        _progressBrush = DangerBrush;
        Notify(nameof(IsActive));
        Notify(nameof(IsCompleted));
        Notify(nameof(IsFailed));
        Notify(nameof(StatusText));
        Notify(nameof(SpeedText));
        Notify(nameof(ProgressBrush));
        Notify(nameof(AutomationName));
    }

    private void ApplyVisual()
    {
        var extension = Path.GetExtension(_fileName).TrimStart('.').ToLowerInvariant();
        _extensionText = string.IsNullOrEmpty(extension)
            ? "FILE"
            : extension[..Math.Min(4, extension.Length)].ToUpperInvariant();

        // One category source for the icon and for the "sort by type" folder.
        (_iconBackground, _iconForeground) = FileCategories.Detect(_fileName) switch
        {
            FileCategory.Photos => (ImageBg, ImageFg),
            FileCategory.Videos => (VideoBg, VideoFg),
            FileCategory.Audio => (AudioBg, AudioFg),
            FileCategory.Documents => (DocBg, DocFg),
            FileCategory.Archives => (ArchiveBg, ArchiveFg),
            FileCategory.Apps => (AppBg, AppFg),
            _ => (OtherBg, OtherFg),
        };

        Notify(nameof(ExtensionText));
        Notify(nameof(IconBackground));
        Notify(nameof(IconForeground));
        Notify(nameof(FileName));
        Notify(nameof(SizeText));
        Notify(nameof(AutomationName));
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return "0 МБ/с";
        var mb = bytesPerSecond / (1024 * 1024);
        if (mb >= 1024) return $"{mb / 1024:0.0} ГБ/с";
        if (mb >= 1) return $"{mb:0.0} МБ/с";
        return $"{bytesPerSecond / 1024:0} КБ/с";
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Notify(propertyName);
    }

    private void Notify([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
