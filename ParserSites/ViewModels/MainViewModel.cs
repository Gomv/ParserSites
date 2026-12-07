using CommunityToolkit.Mvvm.ComponentModel;
using ParserSites.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ParserSites.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private string? _selectedGroupName;

    [ObservableProperty]
    public partial List<Tag<object>> GetSite { get; set; } = [];

    [ObservableProperty]
    public partial List<Tag<object>> FilteredTags { get; set; } = [];

    [ObservableProperty]
    public partial Tag<object>? SelectedTag { get; set; }

    [ObservableProperty]
    public partial List<object> CharData { get; set; } = [];

    [ObservableProperty]
    public partial List<Tag<object>> SelectedCharData { get; set; } = [];

    [ObservableProperty]
    public partial List<TagStatistic> AnalysisCharData { get; set; } = [];

    [ObservableProperty]
    public partial string SiteAddress { get; set; } = string.Empty;

    public string? AnalysisAddress { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Введите адрес сайта, чтобы начать анализ";

    [ObservableProperty]
    public partial int TotalTagCount { get; set; }

    [ObservableProperty]
    public partial int UniqueTagCount { get; set; }

    [ObservableProperty]
    public partial string SelectedChartTitle { get; set; } = "Элементы выбранного тега";

    [ObservableProperty]
    public partial LinkPreview? SelectedLinkPreview { get; set; }

    [ObservableProperty]
    public partial string? LinkPreviewAddress { get; set; }

    [ObservableProperty]
    public partial string? LinkPreviewError { get; set; }

    [ObservableProperty]
    public partial bool IsLinkPreviewLoading { get; set; }

    public bool HasData => TotalTagCount > 0;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasNoResults => HasData && FilteredTags.Count == 0;

    public bool HasSelectedTag => SelectedTag is not null;

    public bool SelectedTagHasAttributes => SelectedTag?.Atribute.Count > 0;

    public bool HasSelectedChartData => SelectedCharData.Count > 0;

    public bool HasLinkPreview => SelectedLinkPreview is not null;

    public bool HasLinkPreviewError => !string.IsNullOrWhiteSpace(LinkPreviewError);

    public bool CanAnalyze => !IsBusy && !string.IsNullOrWhiteSpace(SiteAddress);

    public int SelectedTagOccurrences => SelectedTag is null
        ? 0
        : GetSite.Count(tag => tag.Name.Equals(SelectedTag.Name, StringComparison.OrdinalIgnoreCase));

    partial void OnSiteAddressChanged(string value)
    {
        ErrorMessage = null;
        OnPropertyChanged(nameof(CanAnalyze));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAnalyze));
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnSelectedTagChanged(Tag<object>? value)
    {
        ResetLinkPreview();
        OnPropertyChanged(nameof(HasSelectedTag));
        OnPropertyChanged(nameof(SelectedTagHasAttributes));
        OnPropertyChanged(nameof(SelectedTagOccurrences));
    }

    partial void OnSelectedLinkPreviewChanged(LinkPreview? value)
    {
        ResetLinkPreviewTextExpansion();
        OnPropertyChanged(nameof(HasLinkPreview));
    }

    partial void OnLinkPreviewErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLinkPreviewError));
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_selectedGroupName is not null
            && !value.Equals(_selectedGroupName, StringComparison.OrdinalIgnoreCase))
        {
            _selectedGroupName = null;
            SelectedCharData = [];
            SelectedChartTitle = "Элементы выбранного тега";
            OnPropertyChanged(nameof(HasSelectedChartData));
        }

        ApplyFilter();
    }

    partial void OnFilteredTagsChanged(List<Tag<object>> value)
    {
        OnPropertyChanged(nameof(HasNoResults));
    }

    public void SetAnalysisResult(IReadOnlyCollection<Tag<object>> tags)
    {
        ResetLinkPreview();
        _selectedGroupName = null;
        GetSite = tags.ToList();
        TotalTagCount = GetSite.Count;
        UniqueTagCount = GetSite
            .Select(tag => tag.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        CharData = GetSite
            .GroupBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .Select(group => (object)new KeyValuePair<string, double[]>(
                group.Key,
                [group.Count()]))
            .ToList();

        AnalysisCharData = GetSite
            .GroupBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .Select(group => new TagStatistic
            {
                Key = group.Key,
                Value = group.Count(),
                Percentage = TotalTagCount == 0 ? 0 : group.Count() * 100d / TotalTagCount
            })
            .ToList();

        SearchText = string.Empty;
        FilteredTags = GetSite;
        SelectedTag = GetSite.FirstOrDefault();
        SelectedCharData = [];
        SelectedChartTitle = "Элементы выбранного тега";
        ErrorMessage = null;
        StatusMessage = $"Готово: найдено {TotalTagCount} элементов";

        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(HasSelectedChartData));
    }

    public void SelectTagGroup(string tagName)
    {
        _selectedGroupName = tagName;

        if (SearchText.Equals(tagName, StringComparison.OrdinalIgnoreCase))
            ApplyFilter();
        else
            SearchText = tagName;

        SelectedCharData = GetSite
            .Where(tag => tag.Name.Equals(tagName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        SelectedChartTitle = $"Элементы <{tagName}> · {SelectedCharData.Count}";
        OnPropertyChanged(nameof(HasSelectedChartData));
    }

    public void ClearFilter()
    {
        _selectedGroupName = null;

        if (SearchText.Length == 0)
            ApplyFilter();
        else
            SearchText = string.Empty;

        SelectedCharData = [];
        SelectedChartTitle = "Элементы выбранного тега";
        OnPropertyChanged(nameof(HasSelectedChartData));
    }

    public void Clear()
    {
        ResetLinkPreview();
        _selectedGroupName = null;
        GetSite = [];
        FilteredTags = [];
        CharData = [];
        SelectedCharData = [];
        AnalysisCharData = [];
        SelectedTag = null;
        SearchText = string.Empty;
        TotalTagCount = 0;
        UniqueTagCount = 0;
        SelectedChartTitle = "Элементы выбранного тега";
        AnalysisAddress = null;
        ErrorMessage = null;
        StatusMessage = "Введите адрес сайта, чтобы начать анализ";

        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(HasSelectedChartData));
    }

    public void ResetLinkPreview()
    {
        var previousImage = SelectedLinkPreview?.Image;
        SelectedLinkPreview = null;
        previousImage?.Dispose();
        LinkPreviewAddress = null;
        LinkPreviewError = null;
        IsLinkPreviewLoading = false;
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();

        FilteredTags = _selectedGroupName is not null
            ? GetSite.Where(tag => tag.Name.Equals(_selectedGroupName, StringComparison.OrdinalIgnoreCase)).ToList()
            : string.IsNullOrEmpty(query)
                ? GetSite
                : GetSite.Where(tag => Matches(tag, query)).ToList();

        if (SelectedTag is null || !FilteredTags.Contains(SelectedTag))
            SelectedTag = FilteredTags.FirstOrDefault();
    }

    private static bool Matches(Tag<object> tag, string query)
    {
        return Contains(tag.Name, query)
            || Contains(tag.Value?.ToString(), query)
            || tag.Atribute.Any(attribute =>
                Contains(attribute.Name, query) || Contains(attribute.Value, query));
    }

    private static bool Contains(string? value, string query)
    {
        return value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }
}
