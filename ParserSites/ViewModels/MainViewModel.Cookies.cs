using ParserSites.Model;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ParserSites.ViewModels;

public partial class MainViewModel
{
    public MainViewModel()
    {
        SynchronizeCookies();
    }

    public ObservableCollection<CookieEntry> Cookies { get; } = [];

    public int CookieCount => Cookies.Count(cookie => !cookie.IsEmpty);

    public string CookiesButtonText => CookieCount == 0
        ? "Добавить cookies"
        : $"Cookies · {CookieCount}";

    public void SynchronizeCookies()
    {
        var savedCookies = Cookies.Where(cookie => !cookie.IsEmpty).ToList();

        Cookies.Clear();
        foreach (var cookie in savedCookies)
            Cookies.Add(cookie);

        Cookies.Add(new CookieEntry());
        OnPropertyChanged(nameof(CookieCount));
        OnPropertyChanged(nameof(CookiesButtonText));
    }

    public IReadOnlyList<CookieEntry> GetCookiesForAnalysis()
    {
        var cookies = Cookies.Where(cookie => !cookie.IsEmpty).ToList();

        if (cookies.Any(cookie => string.IsNullOrWhiteSpace(cookie.Name)))
            throw new InvalidOperationException("У одной из cookies не заполнено поле Name.");

        return cookies.Select(cookie => cookie.Clone()).ToList();
    }

    public void ClearCookies()
    {
        Cookies.Clear();
        SynchronizeCookies();
    }

    public int MergeCookies(IEnumerable<CookieEntry> cookies)
    {
        var mergedCookies = Cookies.Where(cookie => !cookie.IsEmpty).ToList();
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

        Cookies.Clear();
        foreach (var cookie in mergedCookies)
            Cookies.Add(cookie);

        SynchronizeCookies();
        return addedCount;
    }
}
