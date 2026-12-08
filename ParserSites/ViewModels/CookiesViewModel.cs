using CommunityToolkit.Mvvm.ComponentModel;
using ParserSites.Model;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ParserSites.ViewModels;

public sealed class CookiesViewModel : ObservableObject
{
    public CookiesViewModel()
    {
        SynchronizeCookies();
    }

    public string? SiteAddress { get; set; }

    public ObservableCollection<CookieEntry> Entries { get; } = [];

    public int CookieCount => Entries.Count(cookie => !cookie.IsEmpty);

    public string CookiesButtonText => CookieCount == 0
        ? "Добавить cookies"
        : $"Cookies · {CookieCount}";

    public void SynchronizeCookies()
    {
        var savedCookies = Entries.Where(cookie => !cookie.IsEmpty).ToList();

        Entries.Clear();
        foreach (var cookie in savedCookies)
            Entries.Add(cookie);

        Entries.Add(new CookieEntry());
        OnPropertyChanged(nameof(CookieCount));
        OnPropertyChanged(nameof(CookiesButtonText));
    }

    public IReadOnlyList<CookieEntry> GetCookiesForAnalysis()
    {
        var cookies = Entries.Where(cookie => !cookie.IsEmpty).ToList();

        if (cookies.Any(cookie => string.IsNullOrWhiteSpace(cookie.Name)))
            throw new InvalidOperationException("У одной из cookies не заполнено поле Name.");

        return cookies.Select(cookie => cookie.Clone()).ToList();
    }

    public void ClearCookies()
    {
        Entries.Clear();
        SynchronizeCookies();
    }

    public int MergeCookies(IEnumerable<CookieEntry> cookies)
    {
        var mergedCookies = Entries.Where(cookie => !cookie.IsEmpty).ToList();
        var addedCount = 0;

        foreach (var cookie in cookies.Where(cookie => !cookie.IsEmpty))
        {
            if (mergedCookies.Any(existing =>
                    existing.Name.Equals(cookie.Name, StringComparison.Ordinal)
                    && existing.Domain.Equals(cookie.Domain, StringComparison.OrdinalIgnoreCase)
                    && existing.Path.Equals(cookie.Path, StringComparison.Ordinal)))
            {
                continue;
            }

            mergedCookies.Add(cookie);
            addedCount++;
        }

        Entries.Clear();
        foreach (var cookie in mergedCookies)
            Entries.Add(cookie);

        SynchronizeCookies();
        return addedCount;
    }
}
