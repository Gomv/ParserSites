using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;

namespace ParserSites.Model;

public partial class CookieEntry : ObservableObject
{
    private static readonly string[] AvailableSameSiteValues = ["Default", "Lax", "Strict", "None"];

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Domain { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Path { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Expires { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HttpOnly { get; set; }

    [ObservableProperty]
    public partial bool Secure { get; set; }

    [ObservableProperty]
    public partial string SameSite { get; set; } = "Default";

    public IReadOnlyList<string> SameSiteOptions => AvailableSameSiteValues;

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Name)
        && string.IsNullOrWhiteSpace(Value)
        && string.IsNullOrWhiteSpace(Domain)
        && string.IsNullOrWhiteSpace(Path)
        && string.IsNullOrWhiteSpace(Expires);

    public CookieEntry Clone() => new()
    {
        Name = Name,
        Value = Value,
        Domain = Domain,
        Path = Path,
        Expires = Expires,
        HttpOnly = HttpOnly,
        Secure = Secure,
        SameSite = SameSite
    };
}
