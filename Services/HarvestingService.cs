using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>Loads the universal harvesting reference once and matches a stat block by type, size and CR.</summary>
public sealed class HarvestingService
{
    private readonly IWebHostEnvironment environment;
    private readonly SemaphoreSlim loading = new(1, 1);
    private HarvestingCatalog? cached;

    public HarvestingService(IWebHostEnvironment environment) => this.environment = environment;

    public async Task<HarvestingCatalog> GetCatalogAsync()
    {
        if (cached is not null) return cached;
        await loading.WaitAsync();
        try
        {
            if (cached is not null) return cached;
            var root = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
            var path = Path.Combine(root, "data", "harvesting", "helianas-guide.json");
            var json = await File.ReadAllTextAsync(path);
            cached = JsonSerializer.Deserialize<HarvestingCatalog>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("Harvesting catalog is empty.");
            return cached;
        }
        finally { loading.Release(); }
    }

    public static HarvestType? FindType(HarvestingCatalog catalog, string? creatureType)
    {
        if (string.IsNullOrWhiteSpace(creatureType)) return null;
        // Detect the 14 actual D&D creature types, ignoring subtype text in parentheses.
        // "swarm of Tiny beasts" and "fiend (devil)" are supported.
        var main = creatureType.Split('(')[0];
        foreach (var type in catalog.Types)
        {
            var pattern = $@"\b{Regex.Escape(type.Name)}s?\b";
            if (Regex.IsMatch(main, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return type;
        }
        return null;
    }

    public static HarvestSize? FindSize(HarvestingCatalog catalog, string? creatureSize)
    {
        if (string.IsNullOrWhiteSpace(creatureSize)) return null;
        var knownSize = catalog.Sizes.FirstOrDefault(s => Regex.IsMatch(creatureSize,
            $@"\b{Regex.Escape(s.Name)}\b", RegexOptions.IgnoreCase));
        if (knownSize is not null) return knownSize;

        // Homebrew size categories above Gargantuan inherit its harvesting
        // time and helper limit. Do not downgrade unrecognised small sizes.
        var oversize = new[] { "Colossal", "Tremendous", "Titanic", "Superplanetary",
            "Leviathan", "Planetary", "Mountainous", "Kaiju", "Gigantic", "Supermassive" };
        return oversize.Any(name => Regex.IsMatch(creatureSize,
            $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase))
            ? catalog.Sizes.FirstOrDefault(s => s.Name.Equals("Gargantuan", StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>Supports CR12, 12 (8,400 XP), 1/2, 0.25 and ½.</summary>
    public static double? ParseCr(string? cr)
    {
        if (string.IsNullOrWhiteSpace(cr)) return null;
        var value = cr.Trim().Replace('½', '1').Replace('¼', '1').Replace('⅛', '1');
        // Handle unicode fractions separately before parsing numeric tokens.
        if (cr.Trim().StartsWith('½')) return 0.5;
        if (cr.Trim().StartsWith('¼')) return 0.25;
        if (cr.Trim().StartsWith('⅛')) return 0.125;
        var match = Regex.Match(value, @"(?:CR\s*)?(\d+\s*/\s*\d+|\d+(?:\.\d+)?)",
            RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        var number = match.Groups[1].Value.Replace(" ", "");
        var parts = number.Split('/');
        if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Any,
            CultureInfo.InvariantCulture, out var a) && double.TryParse(parts[1], NumberStyles.Any,
            CultureInfo.InvariantCulture, out var b) && b != 0) return a / b;
        return double.TryParse(number, NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    public static HarvestEssence? FindEssence(HarvestingCatalog catalog, double? cr) =>
        cr.HasValue ? catalog.Essences.FirstOrDefault(e => cr.Value >= e.MinCr && cr.Value <= e.MaxCr) : null;

    public static bool AllowsRitualCarving(string type) =>
        new[] { "Aberration", "Celestial", "Elemental", "Fey", "Fiend" }
            .Contains(type, StringComparer.OrdinalIgnoreCase);
}
