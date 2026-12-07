using ParserSites.Model;
using System;
using System.Globalization;
using System.Net;

namespace ParserSites.Classes;

public static class WebViewCookieMapper
{
    public static Cookie ToSystemNetCookie(CookieEntry entry, Uri address)
    {
        if (string.IsNullOrWhiteSpace(entry.Name))
            throw new InvalidOperationException("У одной из cookies не заполнено поле Name.");

        return new Cookie
        {
            Name = entry.Name.Trim(),
            Value = entry.Value,
            Domain = string.IsNullOrWhiteSpace(entry.Domain) ? address.Host : entry.Domain.Trim(),
            Path = string.IsNullOrWhiteSpace(entry.Path) ? "/" : entry.Path.Trim(),
            Expires = ParseExpires(entry.Expires),
            HttpOnly = entry.HttpOnly,
            Secure = entry.Secure
        };
    }

    public static CookieEntry ToCookieEntry(Cookie cookie) => new()
    {
        Name = cookie.Name,
        Value = cookie.Value,
        Domain = cookie.Domain,
        Path = cookie.Path,
        Expires = cookie.Expires == DateTime.MinValue
            ? "Session"
            : cookie.Expires.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
        HttpOnly = cookie.HttpOnly,
        Secure = cookie.Secure,
        SameSite = "Default"
    };

    public static bool AppliesToRequest(Cookie cookie, Uri request)
    {
        var cookieDomain = cookie.Domain.Trim();
        var isDomainCookie = cookieDomain.StartsWith('.');
        var domain = cookieDomain.TrimStart('.');
        var hostMatches = isDomainCookie
            ? request.Host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || request.Host.EndsWith($".{domain}", StringComparison.OrdinalIgnoreCase)
            : request.Host.Equals(domain, StringComparison.OrdinalIgnoreCase);

        if (!hostMatches || domain.Length == 0)
            return false;

        if (cookie.Secure && request.Scheme != Uri.UriSchemeHttps)
            return false;

        if (cookie.Expires != DateTime.MinValue && cookie.Expires.ToUniversalTime() <= DateTime.UtcNow)
            return false;

        var cookiePath = string.IsNullOrWhiteSpace(cookie.Path) ? "/" : cookie.Path;
        var requestPath = request.AbsolutePath;

        return cookiePath == "/"
            || requestPath.Equals(cookiePath, StringComparison.Ordinal)
            || requestPath.StartsWith(cookiePath, StringComparison.Ordinal)
                && (cookiePath.EndsWith('/') || requestPath[cookiePath.Length] == '/');
    }

    private static DateTime ParseExpires(string? value)
    {
        var expires = value?.Trim();
        if (string.IsNullOrWhiteSpace(expires)
            || expires.Equals("Session", StringComparison.OrdinalIgnoreCase))
        {
            return DateTime.MinValue;
        }

        if (double.TryParse(expires, NumberStyles.Float, CultureInfo.InvariantCulture, out var unixTime))
        {
            if (unixTime > 100000000000d)
                unixTime /= 1000d;

            return DateTimeOffset.FromUnixTimeSeconds((long)unixTime).UtcDateTime;
        }

        if (DateTimeOffset.TryParse(
                expires,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var invariantDate)
            || DateTimeOffset.TryParse(
                expires,
                CultureInfo.CurrentCulture,
                DateTimeStyles.AssumeUniversal,
                out invariantDate))
        {
            return invariantDate.UtcDateTime;
        }

        throw new InvalidOperationException($"Не удалось распознать срок действия cookie: '{expires}'. Оставьте поле пустым для сессионной cookie.");
    }
}
