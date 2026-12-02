using CommunityToolkit.Mvvm.ComponentModel;
using ParserSites.Model;
using System.Collections.Generic;

namespace ParserSites.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial List<Tag<object>> GetSite { get; set; } = new List<Tag<object>>();

    [ObservableProperty]
    public partial Tag<object> SelectedTag { get; set; }

    [ObservableProperty] 
    public partial List<object> CharData { get; set; } = [];

    [ObservableProperty]
    public partial List<Tag<object>> SelectedCharData { get; set; } = new List<Tag<object>>();

    [ObservableProperty]
    public partial Dictionary<string, int> AnalysisCharData { get; set; } = new();
}
