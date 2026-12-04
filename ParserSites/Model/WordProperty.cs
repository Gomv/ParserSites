using Avalonia;
using System;
using System.Collections.Generic;

namespace ParserSites.Model;

/// <summary>
/// Базовые сведения об элементе разобранного документа.
/// </summary>
/// <typeparam name="T">Тип содержимого элемента.</typeparam>
public abstract class WordProperty<T>
{
    public string Name { get; set; } = string.Empty;

    public T? Value { get; set; }

    public int Position { get; set; } = -1;

    public int EndPosition { get; set; } = -1;

    public int Depth { get; set; }

    public Thickness Margin => new(Depth * 16, 1, 0, 1);
}

public class Tag<T> : WordProperty<T>
{
    // Название оставлено без переименования для совместимости с текущими моделями и привязками.
    public List<Atribute> Atribute { get; set; } = [];

    public bool IsSelfClosing { get; set; }
}

public class Atribute : WordProperty<string>
{
    private static readonly HashSet<string> LinkAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "href", "src", "poster", "data", "action"
    };

    public string DisplayValue => Value?.Trim().Trim('"', '\'') ?? string.Empty;

    public bool IsLink
    {
        get
        {
            var value = DisplayValue;
            if (string.IsNullOrWhiteSpace(value) || value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length != 1)
                return false;

            if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return LinkAttributes.Contains(Name)
                && (value.StartsWith('/') || value.StartsWith("./", StringComparison.Ordinal)
                    || value.StartsWith("../", StringComparison.Ordinal));
        }
    }
}

public class Word : WordProperty<string>
{
}
