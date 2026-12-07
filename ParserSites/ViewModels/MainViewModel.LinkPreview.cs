using CommunityToolkit.Mvvm.ComponentModel;
using ParserSites.Model;

namespace ParserSites.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty]
    public partial bool IsLinkPreviewTextExpanded { get; set; }

    public string? LinkPreviewDisplayText => IsLinkPreviewTextExpanded
        ? SelectedLinkPreview?.FullText ?? SelectedLinkPreview?.Text
        : SelectedLinkPreview?.Text;

    public string? LinkPreviewDisplayDetails
    {
        get
        {
            if (SelectedLinkPreview is not { } preview)
                return null;

            return !IsLinkPreviewTextExpanded && preview.IsTextTruncated
                ? $"Показаны первые 400 символов. {preview.Details}"
                : preview.Details;
        }
    }

    public bool CanExpandLinkPreviewText => SelectedLinkPreview?.CanExpandText == true;

    public string LinkPreviewExpandButtonText => IsLinkPreviewTextExpanded
        ? "Свернуть"
        : "Показать больше";

    partial void OnIsLinkPreviewTextExpandedChanged(bool value)
    {
        NotifyLinkPreviewTextState();
    }

    public void ResetLinkPreviewTextExpansion()
    {
        IsLinkPreviewTextExpanded = false;
        OnPropertyChanged(nameof(CanExpandLinkPreviewText));
        NotifyLinkPreviewTextState();
    }

    public void ToggleLinkPreviewText()
    {
        if (CanExpandLinkPreviewText)
            IsLinkPreviewTextExpanded = !IsLinkPreviewTextExpanded;
    }

    private void NotifyLinkPreviewTextState()
    {
        OnPropertyChanged(nameof(LinkPreviewDisplayText));
        OnPropertyChanged(nameof(LinkPreviewDisplayDetails));
        OnPropertyChanged(nameof(LinkPreviewExpandButtonText));
    }
}
