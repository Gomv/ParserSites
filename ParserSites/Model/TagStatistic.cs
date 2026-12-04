namespace ParserSites.Model;

/// <summary>
/// Сводная статистика по одному типу HTML-тега.
/// </summary>
public sealed class TagStatistic
{
    public required string Key { get; init; }

    public required int Value { get; init; }

    public required double Percentage { get; init; }

    public string DisplayPercentage => $"{Percentage:0.#}%";
}
