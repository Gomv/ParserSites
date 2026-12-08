using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LiveChartsCore.Drawing;
using LiveChartsCore.SkiaSharpView.Avalonia;
using ParserSites.Model;
using ParserSites.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace ParserSites.Views;

public partial class MainView : UserControl
{
    private static readonly HttpClient LinkPreviewHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly Regex ScriptRegex = new(
        "<script\\b[^>]*>.*?</script\\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex StyleRegex = new(
        "<style\\b[^>]*>.*?</style\\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex HtmlTagRegex = new(
        "<[^>]+>",
        RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex WhitespaceRegex = new(
        "\\s+",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private readonly TextBox _siteAddress;
    private readonly TextBox _searchBox;
    private readonly NativeWebView _parsersSites;
    private readonly Grid _workspaceGrid;
    private readonly Border _sidebarPanel;
    private readonly GridSplitter _sidebarSplitter;
    private readonly Border _detailsPanel;
    private CancellationTokenSource? _navigationTimeout;
    private CancellationTokenSource? _linkPreviewCancellation;
    private Uri? _activeNavigationRequest;
    private int _navigationVersion;
    private int _linkPreviewVersion;
    private bool _navigationHandled;
    private bool? _isCompactLayout;

    public MainView()
    {
        InitializeComponent();

        _siteAddress = GetRequiredControl<TextBox>("SiteAddress");
        _searchBox = GetRequiredControl<TextBox>("SearchBox");
        _parsersSites = GetRequiredControl<NativeWebView>("ParsersSites");
        _workspaceGrid = GetRequiredControl<Grid>("WorkspaceGrid");
        _sidebarPanel = GetRequiredControl<Border>("SidebarPanel");
        _sidebarSplitter = GetRequiredControl<GridSplitter>("SidebarSplitter");
        _detailsPanel = GetRequiredControl<Border>("DetailsPanel");
    }

    private T GetRequiredControl<T>(string name) where T : Control
    {
        return this.FindControl<T>(name)
            ?? throw new InvalidOperationException($"Контрол '{name}' не найден в MainView.axaml.");
    }

    private MainViewModel? _observedViewModel;

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_observedViewModel is not null)
            _observedViewModel.PropertyChanged -= ViewModel_PropertyChanged;

        base.OnDataContextChanged(e);

        _observedViewModel = ViewModel;
        if (_observedViewModel is not null)
            _observedViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTag) && _linkPreviewCancellation is not null)
            CancelLinkPreview();
    }

    private void Analyze_Click(object? sender, RoutedEventArgs e)
    {
        StartAnalysis();
    }

    private async void Cookies_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm || vm.IsBusy)
            return;

        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            vm.ErrorMessage = "Окно cookies доступно только в оконной версии приложения.";
            return;
        }

        vm.Cookies.SiteAddress = vm.SiteAddress;
        var cookiesWindow = new CookiesWindow
        {
            DataContext = vm.Cookies
        };

        await cookiesWindow.ShowDialog(owner);
        vm.Cookies.SynchronizeCookies();
    }

    private void SiteAddress_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        StartAnalysis();
        e.Handled = true;
    }

    private void MainView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm)
            return;

        var commandModifier = KeyModifiers.Control | KeyModifiers.Meta;
        var hasCommandModifier = (e.KeyModifiers & commandModifier) != 0;

        if (hasCommandModifier && e.Key == Key.L)
        {
            _siteAddress.Focus();
            _siteAddress.SelectAll();
            e.Handled = true;
        }
        else if (hasCommandModifier && e.Key == Key.F && vm.HasData)
        {
            _searchBox.Focus();
            _searchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(vm.SearchText))
        {
            vm.ClearFilter();
            e.Handled = true;
        }
    }

    private void StartAnalysis()
    {
        if (ViewModel is not { } vm || vm.IsBusy)
            return;

        if (!TryNormalizeAddress(vm.SiteAddress, out var uri) || uri is null)
        {
            vm.ErrorMessage = "Введите корректный адрес, например https://example.com";
            vm.StatusMessage = "Адрес страницы не указан или имеет неверный формат";
            return;
        }

        IReadOnlyList<CookieEntry> cookies;
        try
        {
            cookies = vm.Cookies.GetCookiesForAnalysis();
        }
        catch (InvalidOperationException exception)
        {
            vm.ErrorMessage = exception.Message;
            return;
        }

        CancelLinkPreview();
        CancelNavigationTimeout();
        _parsersSites.Stop();
        var reloadCurrentPage = _activeNavigationRequest is not null
            && Uri.Compare(
                _activeNavigationRequest,
                uri,
                UriComponents.HttpRequestUrl,
                UriFormat.SafeUnescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
        var navigationVersion = ++_navigationVersion;
        _navigationHandled = false;
        _activeNavigationRequest = uri;

        vm.Clear();
        vm.AnalysisAddress = uri.AbsoluteUri;
        vm.ErrorMessage = null;
        vm.StatusMessage = cookies.Count == 0
            ? $"Загружаем {uri.Host}…"
            : $"Загружаем {uri.Host} с cookies…";
        vm.IsBusy = true;

        _navigationTimeout = new CancellationTokenSource();
        _ = FailNavigationAfterTimeout(navigationVersion, _navigationTimeout.Token);

        try
        {
            if (cookies.Count > 0)
            {
                var cookieManager = _parsersSites.TryGetCookieManager()
                    ?? throw new InvalidOperationException("Менеджер cookies встроенного браузера недоступен.");

                foreach (var cookie in cookies)
                    cookieManager.AddOrUpdateCookie(ParserSites.Classes.WebViewCookieMapper.ToSystemNetCookie(cookie, uri));
            }

            if (reloadCurrentPage)
                _parsersSites.Refresh();
            else
                _parsersSites.Navigate(uri);
        }
        catch (Exception exception)
        {
            CancelNavigationTimeout();
            vm.IsBusy = false;
            vm.ErrorMessage = $"Не удалось начать загрузку: {exception.Message}";
            vm.StatusMessage = "Загрузка не была запущена";
        }
    }

    private static bool TryNormalizeAddress(string? input, out Uri? uri)
    {
        uri = null;
        var address = input?.Trim();

        if (string.IsNullOrWhiteSpace(address))
            return false;

        if (!address.Contains("://", StringComparison.Ordinal))
            address = $"https://{address}";

        if (!Uri.TryCreate(address, UriKind.Absolute, out var parsedUri)
            || (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(parsedUri.Host))
        {
            return false;
        }

        uri = parsedUri;
        return true;
    }

    private void ParsersSites_NavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        if (sender is NativeWebView && ViewModel?.IsBusy == true)
            _activeNavigationRequest = e.Request;
    }

    private async void ParsersSites_NavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        if (ViewModel is not { } vm || sender is not NativeWebView webView)
            return;

        if (_navigationHandled)
            return;

        _navigationHandled = true;
        CancelNavigationTimeout();

        try
        {
            if (!e.IsSuccess)
                throw new InvalidOperationException("Браузер не смог загрузить страницу. Проверьте адрес и подключение к сети.");

            var html = await webView.InvokeScript("document.documentElement.outerHTML");

            if (string.IsNullOrWhiteSpace(html))
                throw new InvalidOperationException("Страница вернула пустой HTML-документ.");

            var tags = await Task.Run(() => AnalysisText(html));
            vm.SetAnalysisResult(tags);

            if ((e.Request ?? _activeNavigationRequest) is { } request)
                await CaptureCookies(vm, webView, request);
        }
        catch (Exception exception)
        {
            vm.ErrorMessage = exception.Message;
            vm.StatusMessage = "Не удалось загрузить или разобрать страницу";
        }
        finally
        {
            vm.IsBusy = false;
        }
    }

    private static async Task CaptureCookies(MainViewModel vm, NativeWebView webView, Uri request)
    {
        try
        {
            var cookieManager = webView.TryGetCookieManager();
            if (cookieManager is null)
            {
                vm.StatusMessage += "; менеджер cookies недоступен";
                return;
            }

            var browserCookies = await cookieManager.GetCookiesAsync();
            var siteCookies = browserCookies
                .Where(cookie => ParserSites.Classes.WebViewCookieMapper.AppliesToRequest(cookie, request))
                .Select(ParserSites.Classes.WebViewCookieMapper.ToCookieEntry)
                .ToList();

            var addedCount = vm.Cookies.MergeCookies(siteCookies);
            vm.StatusMessage += $"; добавлено cookies: {addedCount}";
        }
        catch (Exception)
        {
            vm.StatusMessage += "; не удалось получить cookies";
        }
    }

    private async Task FailNavigationAfterTimeout(int navigationVersion, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (navigationVersion != _navigationVersion || _navigationHandled)
            return;

        _navigationHandled = true;
        _parsersSites.Stop();
        CancelNavigationTimeout();

        if (ViewModel is { } vm)
        {
            vm.IsBusy = false;
            vm.ErrorMessage = "Страница не ответила в течение 45 секунд.";
            vm.StatusMessage = "Загрузка остановлена по таймауту";
        }
    }

    private void CancelNavigationTimeout()
    {
        var timeout = Interlocked.Exchange(ref _navigationTimeout, null);
        timeout?.Cancel();
        timeout?.Dispose();
    }

    /// <summary>
    /// Разибраем полученный сайт на тэги и его атрибуты
    /// </summary>
    /// <param name="text"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    private static List<Tag<object>> AnalysisText(string text)
    {
        var tags = new List<Tag<object>>();
        var positionTag = 0;

        text = JsonSerializer.Deserialize<string>(text) ?? string.Empty;
        text = WebUtility.HtmlDecode(text);

        var endHtml = text.LastIndexOf("</html", StringComparison.Ordinal);
        if (endHtml < 0)
            endHtml = text.Length;

        var maxIterations = Math.Max(1024, text.Length + 1);
        var iterations = 0;

        while (positionTag < endHtml)
        {
            if (++iterations > maxIterations)
                throw new InvalidOperationException("Разбор остановлен: обнаружен цикл в повреждённом HTML.");

            var openTag = text.IndexOf('<', positionTag);
            if (openTag == -1 || openTag >= endHtml)
                break;

            var space = text.IndexOf(' ', openTag);
            if (space == -1)
                space = text.Length;

            positionTag = openTag;

            if (space - openTag == 1)
            {
                positionTag = space + 1;
                continue;
            }

            var nameTag = text[(positionTag + 1)..space].Trim();
            var closeTag = nameTag != "!--"
                ? text.IndexOf('>', positionTag)
                : text.IndexOf("-->", positionTag, StringComparison.Ordinal);

            if (closeTag == -1)
                break;

            if (space > closeTag)
            {
                space = closeTag;
                nameTag = text[(positionTag + 1)..space].Trim();
                closeTag = nameTag != "!--"
                    ? text.IndexOf('>', positionTag)
                    : text.IndexOf("-->", positionTag, StringComparison.Ordinal);
            }

            if (nameTag.Contains('/'))
            {
                positionTag = closeTag + 1;
                continue;
            }

            if (space == closeTag)
            {
                positionTag = closeTag + 1;
                continue;
            }

            tags.Add(new Tag<object>
            {
                Name = nameTag,
                Position = positionTag
            });

            var newIndex = tags.Count - 1;
            var lastIndex = tags.Count - 1;

            if (nameTag != "!--")
            {
                var attributes = text[(positionTag + nameTag.Length + 2)..closeTag].Split(' ');

                try
                {
                    for (var i = 0; i < attributes.Length; i++)
                    {
                        var word = attributes[i];

                        while (word.Contains('='))
                        {
                            var parts = word.Split('=');
                            if (parts.Length != 2)
                                break;

                            word = string.Join("=", parts.Where(part => part.Length > 0));
                            if (word.Split('=')[1].Count(character => character == '"') % 2 != 0)
                            {
                                i++;
                                word += " " + attributes[i];
                            }
                            else
                            {
                                break;
                            }
                        }

                        var attributeParts = word.TrimEnd('/').Split('=');

                        tags[lastIndex].Atribute.Add(new Atribute
                        {
                            Name = attributeParts[0],
                            Value = attributeParts[1]
                        });
                    }
                }
                catch
                {
                    if (IsSelfClosing(text, closeTag))
                    {
                        tags[newIndex].IsSelfClosing = true;
                        tags[newIndex].EndPosition = closeTag + 1;
                        positionTag = closeTag + 1;
                        continue;
                    }

                    tags.RemoveAt(tags.Count - 1);
                    positionTag = closeTag + 1;
                    continue;
                }

                if (IsSelfClosing(text, closeTag))
                {
                    tags[newIndex].IsSelfClosing = true;
                    tags[newIndex].EndPosition = closeTag + 1;
                    positionTag = closeTag + 1;
                    continue;
                }

                var closeNode = FindCloseTag(text, nameTag, positionTag);
                tags[newIndex].EndPosition = closeNode != -1
                    ? closeNode + nameTag.Length + 3
                    : closeTag + 1;

                if (closeNode != -1)
                    tags[lastIndex].Value = text[(closeTag + 1)..closeNode];

                positionTag = closeTag + 1;
            }
            else
            {
                tags[lastIndex].Value = text[positionTag..(closeTag + 3)];
                tags[lastIndex].EndPosition = closeTag + 3;
                positionTag = closeTag + 1;
            }
        }

        FillDepthByPositions(tags);
        return tags;
    }

    private static void FillDepthByPositions(List<Tag<object>> tags)
    {
        var stack = new Stack<int>();

        for (var i = 0; i < tags.Count; i++)
        {
            while (stack.Count > 0 && tags[stack.Peek()].EndPosition < tags[i].Position)
                stack.Pop();

            tags[i].Depth = stack.Count;

            if (!tags[i].IsSelfClosing)
                stack.Push(i);
        }
    }

    private static int FindCloseTag(string text, string nameTag, int positionOpenTag)
    {
        var closePrefix = "</" + nameTag;
        var depth = 1;
        var position = positionOpenTag + 1;
        var maxIterations = Math.Max(1024, text.Length + 1);
        var iterations = 0;

        while (true)
        {
            if (++iterations > maxIterations)
                throw new InvalidOperationException($"Не удалось найти конец тега <{nameTag}>.");

            var leftAngle = text.IndexOf('<', position);
            if (leftAngle == -1)
                return -1;

            var rest = text.AsSpan(leftAngle);

            if (rest.StartsWith(closePrefix) && IsNameBoundary(text, leftAngle + closePrefix.Length))
            {
                depth--;
                if (depth == 0)
                    return leftAngle;

                position = leftAngle + 2;
            }
            else if (rest[0] == '<' && !rest.StartsWith("</")
                     && rest.Length > 1 + nameTag.Length
                     && rest[1..].StartsWith(nameTag)
                     && IsNameBoundary(text, leftAngle + 1 + nameTag.Length))
            {
                depth++;
                position = leftAngle + 1;
            }
            else
            {
                position = leftAngle + 1;
            }
        }
    }

    private static bool IsSelfClosing(string text, int closeTag)
    {
        return closeTag > 0 && text[closeTag - 1] == '/';
    }

    private static bool IsNameBoundary(string text, int index)
    {
        if (index >= text.Length)
            return true;

        var character = text[index];
        return character is '>' or ' ' or '\t' or '\n' or '\r' or '/';
    }

    private void Tags_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is { } vm && sender is ListBox { SelectedItem: Tag<object> tag })
        {
            if (!ReferenceEquals(vm.SelectedTag, tag))
                CancelLinkPreview();

            vm.SelectedTag = tag;
        }
    }

    private void PieChart_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is not { } vm || sender is not PieChart pieChart)
            return;

        var position = e.GetCurrentPoint(pieChart).Position;
        var points = pieChart.GetPointsAt(new LvcPointD((float)position.X, (float)position.Y));
        var clickedSector = points.FirstOrDefault();
        var sectorName = clickedSector?.Context.Series.Name;

        if (!string.IsNullOrWhiteSpace(sectorName))
            vm.SelectTagGroup(sectorName);
    }

    private void TagStatistic_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm && sender is Button { DataContext: TagStatistic statistic })
            vm.SelectTagGroup(statistic.Key);
    }

    private void ClearSearch_Click(object? sender, RoutedEventArgs e)
    {
        CancelLinkPreview();
        ViewModel?.ClearFilter();
    }

    private void ClearAll_Click(object? sender, RoutedEventArgs e)
    {
        CancelLinkPreview();

        if (ViewModel is { } vm)
        {
            vm.Clear();
            vm.Cookies.ClearCookies();
        }
    }

    private async void CopyTag_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedTag is not { } tag)
            return;

        var attributes = string.Concat(tag.Atribute.Select(attribute => $" {attribute.Name}={attribute.Value}"));
        var closing = tag.IsSelfClosing ? " /" : string.Empty;
        await CopyTextAsync($"<{tag.Name}{attributes}{closing}>", "Тег скопирован в буфер обмена");
    }

    private async void CopyValue_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedTag?.Value is not { } value)
            return;

        await CopyTextAsync(value.ToString(), "Содержимое скопировано в буфер обмена");
    }

    private void ToggleLinkPreviewText_Click(object? sender, RoutedEventArgs e)
    {
        ViewModel?.ToggleLinkPreviewText();
    }

    private async Task CopyTextAsync(string? text, string successMessage)
    {
        if (ViewModel is not { } vm || string.IsNullOrEmpty(text))
            return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
                throw new InvalidOperationException("Буфер обмена недоступен на этой платформе.");

            await clipboard.SetTextAsync(text);
            vm.StatusMessage = successMessage;
        }
        catch (Exception exception)
        {
            vm.ErrorMessage = $"Не удалось скопировать данные: {exception.Message}";
        }
    }

    private async void AttributeLink_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm || sender is not Button { DataContext: Atribute attribute })
            return;

        CancelLinkPreview();

        if (!TryNormalizeAddress(vm.AnalysisAddress ?? vm.SiteAddress, out var baseUri) || baseUri is null
            || !Uri.TryCreate(baseUri, attribute.DisplayValue, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            vm.LinkPreviewAddress = attribute.DisplayValue;
            vm.LinkPreviewError = "Ссылка имеет неподдерживаемый формат. Доступны только HTTP и HTTPS.";
            return;
        }

        var cancellation = new CancellationTokenSource();
        _linkPreviewCancellation = cancellation;
        var version = ++_linkPreviewVersion;

        vm.LinkPreviewAddress = uri.AbsoluteUri;
        vm.IsLinkPreviewLoading = true;

        try
        {
            using var response = await LinkPreviewHttpClient.GetAsync(
                uri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellation.Token);
            response.EnsureSuccessStatusCode();

            var preview = await CreateLinkPreview(response, uri, cancellation.Token);
            if (version != _linkPreviewVersion || !ReferenceEquals(ViewModel, vm))
            {
                preview.Image?.Dispose();
                return;
            }

            vm.LinkPreviewAddress = preview.Url;
            vm.SelectedLinkPreview = preview;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Ответ устарел: новое действие уже сбросило или заменило предпросмотр.
        }
        catch (OperationCanceledException)
        {
            if (version == _linkPreviewVersion && ReferenceEquals(ViewModel, vm))
                vm.LinkPreviewError = "Сервер не ответил в течение 20 секунд.";
        }
        catch (Exception exception)
        {
            if (version == _linkPreviewVersion && ReferenceEquals(ViewModel, vm))
                vm.LinkPreviewError = $"Не удалось загрузить содержимое: {exception.Message}";
        }
        finally
        {
            if (version == _linkPreviewVersion && ReferenceEquals(ViewModel, vm))
                vm.IsLinkPreviewLoading = false;

            if (ReferenceEquals(_linkPreviewCancellation, cancellation))
                _linkPreviewCancellation = null;

            cancellation.Dispose();
        }
    }

    private static async Task<LinkPreview> CreateLinkPreview(
        HttpResponseMessage response,
        Uri requestedUri,
        CancellationToken cancellationToken)
    {
        var responseUri = response.RequestMessage?.RequestUri ?? requestedUri;
        var contentType = response.Content.Headers.ContentType;
        var mediaType = contentType?.MediaType ?? string.Empty;

        if (mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await ReadContentLimitedAsync(response.Content, 5 * 1024 * 1024, cancellationToken);
            using var stream = new MemoryStream(bytes, writable: false);
            var image = new Bitmap(stream);

            return new LinkPreview
            {
                Url = responseUri.AbsoluteUri,
                Kind = "Изображение",
                Image = image,
                Details = BuildFileDetails(mediaType, bytes.LongLength, responseUri)
            };
        }

        if (IsTextContent(mediaType))
        {
            var bytes = await ReadContentLimitedAsync(response.Content, 1024 * 1024, cancellationToken);
            var text = DecodeText(bytes, contentType?.CharSet);
            var isHtml = mediaType.Contains("html", StringComparison.OrdinalIgnoreCase);

            if (isHtml)
                text = ExtractHtmlText(text);
            else
                text = text.Trim();

            var fullText = text;
            var truncated = fullText.Length > 400;
            var previewText = truncated
                ? fullText[..400].TrimEnd() + "…"
                : fullText;

            return new LinkPreview
            {
                Url = responseUri.AbsoluteUri,
                Kind = isHtml ? "HTML-документ" : "Текст",
                Text = previewText,
                FullText = fullText,
                IsTextTruncated = truncated,
                Details = BuildFileDetails(mediaType, bytes.LongLength, responseUri)
            };
        }

        return new LinkPreview
        {
            Url = responseUri.AbsoluteUri,
            Kind = "Файл",
            Details = BuildFileDetails(mediaType, response.Content.Headers.ContentLength, responseUri)
        };
    }

    private static bool IsTextContent(string mediaType)
    {
        return mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/javascript", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/x-javascript", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<byte[]> ReadContentLimitedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is long declaredLength && declaredLength > maximumBytes)
            throw new InvalidOperationException($"Файл больше допустимых {maximumBytes / 1024 / 1024} МБ.");

        await using var source = await content.ReadAsStreamAsync(cancellationToken);
        using var destination = new MemoryStream();
        var buffer = new byte[81920];
        var totalBytes = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (bytesRead == 0)
                break;

            totalBytes += bytesRead;
            if (totalBytes > maximumBytes)
                throw new InvalidOperationException($"Файл больше допустимых {maximumBytes / 1024 / 1024} МБ.");

            destination.Write(buffer, 0, bytesRead);
        }

        return destination.ToArray();
    }

    private static string DecodeText(byte[] bytes, string? charSet)
    {
        var encoding = Encoding.UTF8;
        var normalizedCharSet = charSet?.Trim().Trim('"');

        if (!string.IsNullOrWhiteSpace(normalizedCharSet))
        {
            try
            {
                encoding = Encoding.GetEncoding(normalizedCharSet);
            }
            catch (ArgumentException)
            {
                // Если кодировка неизвестна, используем UTF-8.
            }
        }

        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string ExtractHtmlText(string html)
    {
        var withoutScripts = ScriptRegex.Replace(html, string.Empty);
        var withoutStyles = StyleRegex.Replace(withoutScripts, string.Empty);
        var withoutTags = HtmlTagRegex.Replace(withoutStyles, " ");
        var decoded = WebUtility.HtmlDecode(withoutTags);
        return WhitespaceRegex.Replace(decoded, " ").Trim();
    }

    private static string BuildFileDetails(string mediaType, long? size, Uri uri)
    {
        var fileName = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = uri.Host;

        var type = string.IsNullOrWhiteSpace(mediaType) ? "не указан" : mediaType;
        return $"Тип: {type}\nРазмер: {FormatSize(size)}\nИмя: {fileName}";
    }

    private static string FormatSize(long? size)
    {
        if (size is null)
            return "неизвестен";

        if (size >= 1024 * 1024)
            return $"{size / 1024d / 1024d:0.##} МБ";

        if (size >= 1024)
            return $"{size / 1024d:0.##} КБ";

        return $"{size} Б";
    }

    private void CancelLinkPreview()
    {
        _linkPreviewVersion++;
        var cancellation = Interlocked.Exchange(ref _linkPreviewCancellation, null);
        cancellation?.Cancel();
        ViewModel?.ResetLinkPreview();
    }

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm || vm.FilteredTags.Count == 0)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт текстовой структуры сайта",
            SuggestedFileName = $"site-{DateTime.Now:yyyyMMdd-HHmm}",
            FileTypeChoices =
            [
                new FilePickerFileType("Текстовый документ (.txt)") { Patterns = ["*.txt"] },
                new FilePickerFileType("Word (.docx)") { Patterns = ["*.docx"] },
                new FilePickerFileType("HTML-документ (.html)") { Patterns = ["*.html", "*.htm"] },
                new FilePickerFileType("Markdown (.md)") { Patterns = ["*.md"] }
            ]
        });

        if (file is null)
            return;

        var tags = vm.FilteredTags.ToList();

        try
        {
            await ExportTextDocument(file, tags);
            vm.StatusMessage = $"Экспортировано элементов: {tags.Count}";
        }
        catch (Exception exception)
        {
            vm.ErrorMessage = $"Не удалось экспортировать данные: {exception.Message}";
        }
    }

    private static async Task ExportTextDocument(IStorageFile file, IReadOnlyCollection<Tag<object>> tags)
    {
        var text = BuildTextExport(tags);
        var extension = Path.GetExtension(file.Name);

        switch (extension.ToLowerInvariant())
        {
            case ".docx":
                await ExportDocx(file, text);
                break;
            case ".html":
            case ".htm":
                await WriteTextFile(file, BuildHtmlExport(text));
                break;
            case ".md":
                await WriteTextFile(file, $"```html{Environment.NewLine}{text}```{Environment.NewLine}");
                break;
            default:
                await WriteTextFile(file, text);
                break;
        }
    }

    private static string BuildTextExport(IEnumerable<Tag<object>> tags)
    {
        var builder = new StringBuilder();

        foreach (var node in tags)
        {
            var indentation = Math.Max(0, node.Depth);
            builder.Append('\t', indentation);
            builder.Append('<').Append(node.Name);

            foreach (var attribute in node.Atribute)
            {
                builder.Append(' ').Append(attribute.Name);
                if (!string.IsNullOrEmpty(attribute.Value))
                    builder.Append('=').Append(attribute.Value);
            }

            builder.Append(node.IsSelfClosing ? " />" : ">");

            var value = node.Value?.ToString();
            if (!string.IsNullOrWhiteSpace(value) && !value.Contains('<'))
            {
                var lines = value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                if (lines.Length == 1)
                {
                    builder.Append(lines[0].Trim(' '));
                    if (!node.IsSelfClosing)
                        builder.Append("</").Append(node.Name).Append('>');
                }
                else
                {
                    foreach (var line in lines)
                    {
                        builder.AppendLine();
                        builder.Append('\t', indentation + 1);
                        builder.Append(line.TrimEnd(' '));
                    }

                    if (!node.IsSelfClosing)
                    {
                        builder.AppendLine();
                        builder.Append('\t', indentation);
                        builder.Append("</").Append(node.Name).Append('>');
                    }
                }
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static string BuildHtmlExport(string text)
    {
        return "<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n"
            + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n"
            + "<title>Структура сайта</title>\n"
            + "<style>body{background:#111827;color:#e5e7eb;padding:24px;font-family:Consolas,monospace;}"
            + "pre{white-space:pre-wrap;tab-size:4;line-height:1.5;}</style>\n</head>\n<body><pre>"
            + WebUtility.HtmlEncode(text)
            + "</pre></body>\n</html>\n";
    }

    private static async Task WriteTextFile(IStorageFile file, string content)
    {
        await using var stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
            stream.SetLength(0);

        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await writer.WriteAsync(content);
    }

    private static async Task ExportDocx(IStorageFile file, string text)
    {
        const string contentTypes = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml" />
              <Default Extension="xml" ContentType="application/xml" />
              <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml" />
            </Types>
            """;

        const string relationships = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml" />
            </Relationships>
            """;

        await using var stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
            stream.SetLength(0);

        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        await WriteZipEntry(archive, "[Content_Types].xml", contentTypes);
        await WriteZipEntry(archive, "_rels/.rels", relationships);
        await WriteZipEntry(archive, "word/document.xml", BuildDocxDocument(text));
    }

    private static string BuildDocxDocument(string text)
    {
        var body = new StringBuilder();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                body.Append("<w:p />");
                continue;
            }

            body.Append("<w:p><w:r><w:rPr><w:rFonts w:ascii=\"Consolas\" w:hAnsi=\"Consolas\" />")
                .Append("<w:sz w:val=\"20\" /></w:rPr>");

            var segments = line.Split('\t');
            for (var i = 0; i < segments.Length; i++)
            {
                if (i > 0)
                    body.Append("<w:tab />");

                if (segments[i].Length > 0)
                {
                    body.Append("<w:t xml:space=\"preserve\">")
                        .Append(EscapeXml(segments[i]))
                        .Append("</w:t>");
                }
            }

            body.Append("</w:r></w:p>");
        }

        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
            + body
            + "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\" />"
            + "<w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\" w:header=\"708\" w:footer=\"708\" w:gutter=\"0\" />"
            + "</w:sectPr></w:body></w:document>";
    }

    private static string EscapeXml(string value)
    {
        var validCharacters = new string(value.Where(XmlConvert.IsXmlChar).ToArray());
        return WebUtility.HtmlEncode(validCharacters);
    }

    private static async Task WriteZipEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await writer.WriteAsync(content);
    }

    private void MainView_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0)
            return;

        var useCompactLayout = e.NewSize.Width < 960;
        if (_isCompactLayout == useCompactLayout)
            return;

        _isCompactLayout = useCompactLayout;
        ApplyLayout(useCompactLayout);
    }

    private void ApplyLayout(bool compact)
    {
        if (compact)
        {
            Grid.SetColumn(_sidebarPanel, 0);
            Grid.SetColumn(_sidebarSplitter, 0);
            Grid.SetColumn(_detailsPanel, 0);
            Grid.SetRow(_sidebarPanel, 0);
            Grid.SetRow(_sidebarSplitter, 1);
            Grid.SetRow(_detailsPanel, 2);

            _workspaceGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            _workspaceGrid.ColumnDefinitions[0].MinWidth = 0;
            _workspaceGrid.ColumnDefinitions[0].MaxWidth = double.PositiveInfinity;

            _workspaceGrid.ColumnDefinitions[1].Width = new GridLength(0);

            _workspaceGrid.ColumnDefinitions[2].Width = new GridLength(0);
            _workspaceGrid.ColumnDefinitions[2].MinWidth = 0;

            _workspaceGrid.RowDefinitions[0].Height = new GridLength(360);
            _workspaceGrid.RowDefinitions[1].Height = new GridLength(0);
            _workspaceGrid.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);

            _sidebarSplitter.IsVisible = false;
        }
        else
        {
            Grid.SetColumn(_sidebarPanel, 0);
            Grid.SetColumn(_sidebarSplitter, 1);
            Grid.SetColumn(_detailsPanel, 2);
            Grid.SetRow(_sidebarPanel, 0);
            Grid.SetRow(_sidebarSplitter, 0);
            Grid.SetRow(_detailsPanel, 0);

            _workspaceGrid.ColumnDefinitions[0].Width = new GridLength(380);
            _workspaceGrid.ColumnDefinitions[0].MinWidth = 300;
            _workspaceGrid.ColumnDefinitions[0].MaxWidth = 520;

            _workspaceGrid.ColumnDefinitions[1].Width = new GridLength(8);

            _workspaceGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            _workspaceGrid.ColumnDefinitions[2].MinWidth = 420;

            _workspaceGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            _workspaceGrid.RowDefinitions[1].Height = new GridLength(0);
            _workspaceGrid.RowDefinitions[2].Height = new GridLength(0);

            _sidebarSplitter.IsVisible = true;
            _sidebarSplitter.ResizeDirection = GridResizeDirection.Columns;
        }
    }
}
