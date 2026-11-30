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
    public partial Dictionary<string,List<Tag<object>>> CharData { get; set; } = new();
}
