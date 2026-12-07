using Avalonia.Media.Imaging;

namespace ParserSites.Model;

/// <summary>
/// Результат безопасного предпросмотра содержимого ссылки.
/// </summary>
public sealed class LinkPreview
{
    public required string Url { get; init; }

    public required string Kind { get; init; }

    public string? Text { get; init; }

    public string? FullText { get; init; }

    public bool IsTextTruncated { get; init; }

    public Bitmap? Image { get; init; }

    public string? Details { get; init; }

    public bool HasText => !string.IsNullOrWhiteSpace(Text);

    public bool CanExpandText => IsTextTruncated && !string.IsNullOrWhiteSpace(FullText);

    public bool HasImage => Image is not null;

    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
}
