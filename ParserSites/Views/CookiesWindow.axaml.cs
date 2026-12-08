using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using ParserSites.Classes;
using ParserSites.Model;
using ParserSites.ViewModels;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ParserSites.Views;

public partial class CookiesWindow : Window
{
    private CookieEntry? _activeCookie;
    private bool _isUpdatingCookies;

    public CookiesWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, CookiesWindow_KeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void CookieCell_TextChanged(object? sender, TextChangedEventArgs e)
    {
        EnsureTrailingRow(sender as Control);
    }

    private void CookiesBodyScroller_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer bodyScroller)
            return;

        UpdateTableWidth(bodyScroller);

        var headerScroller = this.FindControl<ScrollViewer>("CookiesHeaderScroller");
        if (headerScroller is not null && headerScroller.Offset.X != bodyScroller.Offset.X)
            headerScroller.Offset = new Avalonia.Vector(bodyScroller.Offset.X, headerScroller.Offset.Y);
    }

    private void CookiesBodyScroller_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is ScrollViewer bodyScroller)
            UpdateTableWidth(bodyScroller);
    }

    private void UpdateTableWidth(ScrollViewer bodyScroller)
    {
        if (bodyScroller.Viewport.Width <= 0)
            return;

        var tableWidth = Math.Max(1160, bodyScroller.Viewport.Width);

        if (this.FindControl<Grid>("CookiesHeaderGrid") is { } headerGrid)
            headerGrid.Width = tableWidth;

        if (this.FindControl<ItemsControl>("CookiesRows") is { } rows)
            rows.Width = tableWidth;
    }

    private void CookieCell_GotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Control { DataContext: CookieEntry cookie })
            _activeCookie = cookie;
    }

    private void CookieRow_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: CookieEntry cookie })
            _activeCookie = cookie;
    }

    private void EnsureTrailingRow(Control? control)
    {
        if (_isUpdatingCookies
            || control?.DataContext is not CookieEntry cookie
            || DataContext is not CookiesViewModel vm
            || vm.Entries.LastOrDefault() != cookie
            || cookie.IsEmpty)
        {
            return;
        }

        _isUpdatingCookies = true;
        try
        {
            vm.Entries.Add(new CookieEntry());
        }
        finally
        {
            _isUpdatingCookies = false;
        }
    }

    private async void CookiesWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        var commandModifier = KeyModifiers.Control | KeyModifiers.Meta;
        var hasCommandModifier = (e.KeyModifiers & commandModifier) != 0;

        if (hasCommandModifier && e.Key == Key.V)
        {
            e.Handled = true;
            await PasteCookiesAsync();
        }
        else if (e.Key == Key.Delete && _activeCookie is not null)
        {
            e.Handled = true;
            DeleteActiveCookie();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseCookies();
        }
    }

    private void DeleteActiveCookie()
    {
        if (DataContext is not CookiesViewModel vm || _activeCookie is null)
            return;

        vm.Entries.Remove(_activeCookie);
        _activeCookie = null;

        if (vm.Entries.Count == 0)
            vm.Entries.Add(new CookieEntry());
        else if (!vm.Entries[^1].IsEmpty)
            vm.Entries.Add(new CookieEntry());
    }

    private async Task PasteCookiesAsync()
    {
        if (DataContext is not CookiesViewModel vm)
            return;

        var status = this.FindControl<TextBlock>("CookiePasteStatus");

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
                throw new InvalidOperationException("Буфер обмена недоступен на этой платформе.");

            var text = await clipboard.TryGetTextAsync();
            var defaultDomain = GetSiteDomain(vm.SiteAddress);
            var pastedCookies = CookieClipboardParser.Parse(text, defaultDomain);

            if (pastedCookies.Count == 0)
            {
                if (status is not null)
                    status.Text = "Не удалось распознать cookies. Скопируйте таблицу DevTools или строку name=value.";
                return;
            }

            _isUpdatingCookies = true;
            try
            {
                foreach (var emptyCookie in vm.Entries.Where(cookie => cookie.IsEmpty).ToList())
                    vm.Entries.Remove(emptyCookie);

                foreach (var cookie in pastedCookies)
                    vm.Entries.Add(cookie);

                vm.SynchronizeCookies();
            }
            finally
            {
                _isUpdatingCookies = false;
            }

            if (status is not null)
                status.Text = $"Добавлено cookies: {pastedCookies.Count}.";
        }
        catch (Exception exception)
        {
            if (status is not null)
                status.Text = $"Не удалось вставить cookies: {exception.Message}";
        }
    }

    private static string GetSiteDomain(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
            return string.Empty;

        var normalizedAddress = address.Contains("://", StringComparison.Ordinal)
            ? address
            : $"https://{address}";

        return Uri.TryCreate(normalizedAddress, UriKind.Absolute, out var uri)
            ? uri.Host
            : string.Empty;
    }

    private void ClearCookies_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CookiesViewModel vm)
            return;

        _activeCookie = null;
        vm.Entries.Clear();
        vm.Entries.Add(new CookieEntry());

        if (this.FindControl<TextBlock>("CookiePasteStatus") is { } status)
            status.Text = "Список cookies очищен.";
    }

    private void CloseCookies_Click(object? sender, RoutedEventArgs e)
    {
        CloseCookies();
    }

    private void CloseCookies()
    {
        if (DataContext is CookiesViewModel vm)
            vm.SynchronizeCookies();

        Close();
    }
}
