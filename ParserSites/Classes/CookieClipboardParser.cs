using ParserSites.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ParserSites.Classes;

public static class CookieClipboardParser
{
    public static List<CookieEntry> Parse(string? clipboardText, string defaultDomain)
    {
        var text = clipboardText?.Trim();
        if (string.IsNullOrWhiteSpace(text))
            return [];

        if (text.StartsWith('['))
            return ParseJson(text, defaultDomain);

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();

        if (lines.Count > 0 && lines[0].Contains('\t'))
            return ParseTable(lines, defaultDomain);

        return ParseCookieHeader(text, defaultDomain);
    }

    private static List<CookieEntry> ParseTable(IReadOnlyList<string> lines, string defaultDomain)
    {
        var headers = lines[0].Split('\t').Select(NormalizeHeader).ToArray();
        var nameIndex = FindColumn(headers, "name");
        var valueIndex = FindColumn(headers, "value");
        var hasHeader = nameIndex >= 0 && valueIndex >= 0;

        if (!hasHeader)
        {
            nameIndex = 0;
            valueIndex = 1;
        }

        var domainIndex = hasHeader ? FindColumn(headers, "domain") : 2;
        var pathIndex = hasHeader ? FindColumn(headers, "path") : 3;
        var expiresIndex = hasHeader ? FindColumn(headers, "expires", "expiresmaxage") : 4;
        var httpOnlyIndex = hasHeader ? FindColumn(headers, "httponly") : 6;
        var secureIndex = hasHeader ? FindColumn(headers, "secure") : 7;
        var sameSiteIndex = hasHeader ? FindColumn(headers, "samesite") : 8;
        var cookies = new List<CookieEntry>();

        foreach (var line in lines.Skip(hasHeader ? 1 : 0))
        {
            var cells = line.Split('\t');
            var name = Cell(cells, nameIndex);
            if (string.IsNullOrWhiteSpace(name))
                continue;

            cookies.Add(new CookieEntry
            {
                Name = name.Trim(),
                Value = Cell(cells, valueIndex).Trim(),
                Domain = FirstNotEmpty(Cell(cells, domainIndex), defaultDomain),
                Path = Cell(cells, pathIndex).Trim(),
                Expires = Cell(cells, expiresIndex).Trim(),
                HttpOnly = IsChecked(Cell(cells, httpOnlyIndex)),
                Secure = IsChecked(Cell(cells, secureIndex)),
                SameSite = NormalizeSameSite(Cell(cells, sameSiteIndex))
            });
        }

        return cookies;
    }

    private static List<CookieEntry> ParseJson(string text, string defaultDomain)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            return [];

        var cookies = new List<CookieEntry>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var name = JsonString(element, "name");
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var expiration = JsonString(element, "expirationDate", "expires", "expiry");
            cookies.Add(new CookieEntry
            {
                Name = name,
                Value = JsonString(element, "value"),
                Domain = FirstNotEmpty(JsonString(element, "domain"), defaultDomain),
                Path = JsonString(element, "path"),
                Expires = expiration,
                HttpOnly = JsonBoolean(element, "httpOnly"),
                Secure = JsonBoolean(element, "secure"),
                SameSite = NormalizeSameSite(JsonString(element, "sameSite"))
            });
        }

        return cookies;
    }

    private static List<CookieEntry> ParseCookieHeader(string text, string defaultDomain)
    {
        var cookies = new List<CookieEntry>();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
                line = line["Cookie:".Length..].Trim();

            foreach (var pair in line.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = pair.IndexOf('=');
                if (separator <= 0)
                    continue;

                var name = pair[..separator].Trim();
                if (name.Length == 0)
                    continue;

                cookies.Add(new CookieEntry
                {
                    Name = name,
                    Value = pair[(separator + 1)..].Trim(),
                    Domain = defaultDomain
                });
            }
        }

        return cookies;
    }

    private static string NormalizeHeader(string header) => new(header
        .Trim()
        .Where(char.IsLetterOrDigit)
        .Select(char.ToLowerInvariant)
        .ToArray());

    private static int FindColumn(IReadOnlyList<string> headers, params string[] names)
    {
        for (var index = 0; index < headers.Count; index++)
        {
            if (names.Contains(headers[index], StringComparer.OrdinalIgnoreCase))
                return index;
        }

        return -1;
    }

    private static string Cell(IReadOnlyList<string> cells, int index) =>
        index >= 0 && index < cells.Count ? cells[index] : string.Empty;

    private static bool IsChecked(string value) =>
        value.Trim() is "✓" or "✔"
        || bool.TryParse(value, out var boolean) && boolean
        || value.Trim() == "1";

    private static string NormalizeSameSite(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "lax" => "Lax",
        "strict" => "Strict",
        "none" or "no_restriction" => "None",
        _ => "Default"
    };

    private static string FirstNotEmpty(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string JsonString(JsonElement element, params string[] propertyNames)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!propertyNames.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                continue;

            return property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                JsonValueKind.Number => property.Value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => string.Empty
            };
        }

        return string.Empty;
    }

    private static bool JsonBoolean(JsonElement element, string propertyName)
    {
        var value = JsonString(element, propertyName);
        return bool.TryParse(value, out var boolean) && boolean;
    }
}
