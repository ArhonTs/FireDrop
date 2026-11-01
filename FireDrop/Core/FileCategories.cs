namespace FireDrop.Core;

/// <summary>Broad file groups used for the "sort by type" option and for sorting hints.</summary>
public enum FileCategory
{
    Other = 0,
    Photos,
    Videos,
    Audio,
    Documents,
    Archives,
    Apps,
}

/// <summary>
/// Maps a file name to its category. The same lists drive the folder the received
/// file is saved into and the icon the window shows for it.
/// </summary>
public static class FileCategories
{
    private static readonly string[] Photos =
    {
        "jpg", "jpeg", "png", "gif", "webp", "heic", "heif", "bmp", "svg", "tif", "tiff", "avif", "raw", "dng",
    };

    private static readonly string[] Videos =
    {
        "mp4", "mov", "mkv", "avi", "webm", "m4v", "3gp", "mts", "m2ts", "wmv", "flv",
    };

    private static readonly string[] Audio =
    {
        "mp3", "wav", "flac", "aac", "m4a", "ogg", "opus", "wma", "amr", "mid",
    };

    private static readonly string[] Documents =
    {
        "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "rtf", "csv", "epub",
        "md", "odt", "ods", "odp", "json", "xml", "html", "log", "ics", "vcf",
    };

    private static readonly string[] Archives =
    {
        "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "iso", "dmg", "zst", "tgz",
    };

    private static readonly string[] Apps =
    {
        "apk", "exe", "msi", "msix", "appx", "deb", "rpm", "appimage", "xapk", "apks",
    };

    public static FileCategory Detect(string fileName)
    {
        var extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (extension.Length == 0) return FileCategory.Other;

        if (Photos.Contains(extension)) return FileCategory.Photos;
        if (Videos.Contains(extension)) return FileCategory.Videos;
        if (Audio.Contains(extension)) return FileCategory.Audio;
        if (Documents.Contains(extension)) return FileCategory.Documents;
        if (Archives.Contains(extension)) return FileCategory.Archives;
        if (Apps.Contains(extension)) return FileCategory.Apps;
        return FileCategory.Other;
    }

    /// <summary>Localized folder name for a category, or null when the file stays where it is.</summary>
    public static string? FolderName(FileCategory category) => category switch
    {
        FileCategory.Photos => L10n.Get("ui.type.photos"),
        FileCategory.Videos => L10n.Get("ui.type.videos"),
        FileCategory.Audio => L10n.Get("ui.type.audio"),
        FileCategory.Documents => L10n.Get("ui.type.documents"),
        FileCategory.Archives => L10n.Get("ui.type.archives"),
        FileCategory.Apps => L10n.Get("ui.type.apps"),
        _ => null,
    };

    public static bool IsImage(string fileName) => Detect(fileName) == FileCategory.Photos;
}
