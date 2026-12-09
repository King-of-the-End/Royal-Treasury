using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

public sealed class SpellService
{
    /*
     * The folder determines the spell level.
     * No Level property is needed in the JSON.
     */
    private static readonly IReadOnlyDictionary<string, int> LevelFolders =
        new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["cantrips"] = 0,
            ["1st"] = 1,
            ["2nd"] = 2,
            ["3rd"] = 3,
            ["4th"] = 4,
            ["5th"] = 5,
            ["6th"] = 6,
            ["7th"] = 7,
            ["8th"] = 8,
            ["9th"] = 9
        };


    private readonly IWebHostEnvironment _environment;


    private readonly JsonSerializerOptions _jsonOptions =
        new()
        {
            PropertyNameCaseInsensitive = true
        };


    /*
     * SpellService is a singleton now, so this cache is shared by
     * every visitor instead of rebuilding the spell catalogue once
     * per Blazor circuit.
     */
    private readonly ConcurrentDictionary<string, SpellData>
        _spellCache =
            new(StringComparer.OrdinalIgnoreCase);


    /*
     * Only one full-catalogue load can run at a time.
     * Everyone else awaits the same task.
     */
    private readonly object _allSpellsLock =
        new();


    private Task<IReadOnlyList<SpellData>>?
        _allSpellsTask;


    /*
     * Lightweight route index used by stat blocks.
     *
     * This deliberately indexes filenames instead of loading every
     * spell JSON file. A monster only needs the spell's level folder
     * and slug in order to create a detail-page link.
     */
    private readonly object _spellRouteIndexLock =
        new();


    private IReadOnlyDictionary<string, SpellRoute>?
        _spellRouteIndex;


    private static readonly Regex
        SpellReferenceAnnotationRegex =
            new(
                @"\s*\((?:\d+(?:st|nd|rd|th)\s+level|self\s+only)\)\s*$",
                RegexOptions.IgnoreCase
                | RegexOptions.CultureInvariant
                | RegexOptions.Compiled);


    public sealed record SpellRoute(
        string LevelFolder,
        string Slug);


    public SpellService(
        IWebHostEnvironment environment)
    {
        _environment = environment;
    }


    // =====================================
    // GET ALL SPELLS
    // =====================================

    public Task<IReadOnlyList<SpellData>>
        GetAllSpellsAsync()
    {
        lock (_allSpellsLock)
        {
            return
                _allSpellsTask
                ??=
                LoadAllSpellsAsync();
        }
    }


    private async Task<IReadOnlyList<SpellData>>
        LoadAllSpellsAsync()
    {
        var results =
            new List<SpellData>();


        var root =
            Path.Combine(
                _environment.WebRootPath,
                "data",
                "spells");


        if (!Directory.Exists(root))
        {
            return results;
        }


        foreach (var level in LevelFolders)
        {
            var folder =
                Path.Combine(
                    root,
                    level.Key);


            if (!Directory.Exists(folder))
            {
                continue;
            }


            foreach (
                var file in
                Directory.EnumerateFiles(
                    folder,
                    "*.json",
                    SearchOption.TopDirectoryOnly))
            {
                if (
                    Path.GetFileName(file)
                        .Equals(
                            "_manifest.json",
                            StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }


                var slug =
                    Path.GetFileNameWithoutExtension(
                        file);


                var cacheKey =
                    BuildCacheKey(
                        level.Key,
                        slug);


                if (
                    _spellCache.TryGetValue(
                        cacheKey,
                        out var cachedSpell))
                {
                    results.Add(
                        cachedSpell);

                    continue;
                }


                var spell =
                    await LoadSpellFileAsync(
                        file,
                        level.Key,
                        level.Value,
                        slug);


                if (spell is null)
                {
                    continue;
                }


                _spellCache.TryAdd(
                    cacheKey,
                    spell);


                results.Add(
                    spell);
            }
        }


        // Load generated type metadata once for the full spell browser.
        // Missing index entries default to Utility so newly created spells
        // remain visible even before the index is regenerated.
        var indexPath = Path.Combine(
            _environment.WebRootPath, "data", "spell-type-index.json");

        Dictionary<string, SpellTypeInfo> typeIndex = new(
            StringComparer.OrdinalIgnoreCase);
        if (File.Exists(indexPath))
        {
            var json = await File.ReadAllTextAsync(indexPath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, SpellTypeInfo>>(
                json, _jsonOptions);
            if (parsed is not null)
            {
                typeIndex = new Dictionary<string, SpellTypeInfo>(
                    parsed, StringComparer.OrdinalIgnoreCase);
            }
        }
        foreach (var spell in results)
        {
            var key = $"{spell.LevelFolder}/{spell.Slug}";
            if (typeIndex.TryGetValue(key, out var info))
            {
                spell.BrowserTypes = info.Types ?? new();
                spell.BrowserDamageMethods = info.DamageMethods ?? new();
                spell.BrowserDamageTypes = info.DamageTypes ?? new();
                spell.BrowserStatuses = info.Statuses ?? new();
            }
            else
            {
                spell.BrowserTypes = new() { "Utility" };
            }
        }

        return
            results
                .OrderBy(
                    spell =>
                        spell.Level)
                .ThenBy(
                    spell =>
                        spell.Name,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
    }


    // =====================================
    // GET ONE SPELL
    //
    // IMPORTANT PERFORMANCE CHANGE:
    //
    // The old version loaded every spell in the site before it could
    // display one spell-detail page. This version opens only the one
    // requested JSON file unless the full catalogue is already cached.
    // =====================================

    public async Task<SpellData?>
        GetSpellAsync(
            string levelFolder,
            string slug)
    {
        if (
            string.IsNullOrWhiteSpace(levelFolder)
            ||
            string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }


        levelFolder =
            levelFolder.Trim();


        slug =
            slug.Trim();


        if (
            !LevelFolders.TryGetValue(
                levelFolder,
                out var level))
        {
            return null;
        }


        if (!IsSafePathPart(levelFolder)
            ||
            !IsSafePathPart(slug))
        {
            return null;
        }


        var cacheKey =
            BuildCacheKey(
                levelFolder,
                slug);


        if (
            _spellCache.TryGetValue(
                cacheKey,
                out var cachedSpell))
        {
            return cachedSpell;
        }


        var folder =
            Path.Combine(
                _environment.WebRootPath,
                "data",
                "spells",
                levelFolder);


        if (!Directory.Exists(folder))
        {
            return null;
        }


        /*
         * Try the normal exact path first. This avoids directory
         * enumeration for the overwhelmingly common case.
         */
        var file =
            Path.Combine(
                folder,
                $"{slug}.json");


        if (!File.Exists(file))
        {
            /*
             * Linux paths are case-sensitive. Keep a small fallback
             * so old links still work if a filename has different case.
             */
            file =
                Directory
                    .EnumerateFiles(
                        folder,
                        "*.json",
                        SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(
                        path =>
                            string.Equals(
                                Path.GetFileNameWithoutExtension(path),
                                slug,
                                StringComparison.OrdinalIgnoreCase));


            if (file is null)
            {
                return null;
            }
        }


        var resolvedSlug =
            Path.GetFileNameWithoutExtension(
                file);


        var spell =
            await LoadSpellFileAsync(
                file,
                levelFolder,
                level,
                resolvedSlug);


        if (spell is null)
        {
            return null;
        }


        _spellCache.TryAdd(
            cacheKey,
            spell);


        /*
         * Also cache the filename-derived spelling in case the incoming
         * route used different casing.
         */
        _spellCache.TryAdd(
            BuildCacheKey(
                levelFolder,
                resolvedSlug),
            spell);


        return spell;
    }


    // =====================================
    // RESOLVE A SPELL REFERENCE TO A ROUTE
    //
    // Used by stat-block spell lists.
    //
    // Examples:
    //
    // healing word
    // -> /spells/1st/healing-word
    //
    // healing word (9th level)
    // -> /spells/1st/healing-word
    //
    // invisibility (self only)
    // -> /spells/2nd/invisibility
    //
    // If Royal Treasury does not actually have a spell JSON file for
    // the reference, null is returned and the stat block leaves the
    // spell as ordinary text rather than creating a broken link.
    // =====================================

    public SpellRoute? ResolveSpellReference(
        string? spellReference)
    {
        if (string.IsNullOrWhiteSpace(spellReference))
        {
            return null;
        }


        var index =
            GetSpellRouteIndex();


        /*
         * First try the text exactly as written. This is important if
         * a future real spell name contains parentheses.
         */
        var exactSlug =
            ToSpellSlug(
                spellReference);


        if (
            !string.IsNullOrWhiteSpace(exactSlug)
            &&
            index.TryGetValue(
                exactSlug,
                out var exactRoute))
        {
            return exactRoute;
        }


        /*
         * Monster spell lists sometimes append casting notes that are
         * not part of the spell name. Remove only the known note forms
         * after exact matching has failed.
         */
        var withoutAnnotation =
            SpellReferenceAnnotationRegex
                .Replace(
                    spellReference.Trim(),
                    string.Empty)
                .Trim();


        if (string.Equals(
            withoutAnnotation,
            spellReference.Trim(),
            StringComparison.Ordinal))
        {
            return null;
        }


        var baseSlug =
            ToSpellSlug(
                withoutAnnotation);


        return
            !string.IsNullOrWhiteSpace(baseSlug)
            &&
            index.TryGetValue(
                baseSlug,
                out var baseRoute)

            ? baseRoute

            : null;
    }


    private IReadOnlyDictionary<string, SpellRoute>
        GetSpellRouteIndex()
    {
        if (_spellRouteIndex is not null)
        {
            return _spellRouteIndex;
        }


        lock (_spellRouteIndexLock)
        {
            if (_spellRouteIndex is not null)
            {
                return _spellRouteIndex;
            }


            var routes =
                new Dictionary<string, SpellRoute>(
                    StringComparer.OrdinalIgnoreCase);


            var root =
                Path.Combine(
                    _environment.WebRootPath,
                    "data",
                    "spells");


            if (Directory.Exists(root))
            {
                foreach (var level in LevelFolders)
                {
                    var folder =
                        Path.Combine(
                            root,
                            level.Key);


                    if (!Directory.Exists(folder))
                    {
                        continue;
                    }


                    foreach (
                        var file in
                        Directory.EnumerateFiles(
                            folder,
                            "*.json",
                            SearchOption.TopDirectoryOnly))
                    {
                        if (
                            Path.GetFileName(file)
                                .Equals(
                                    "_manifest.json",
                                    StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }


                        var slug =
                            Path.GetFileNameWithoutExtension(
                                file);


                        if (string.IsNullOrWhiteSpace(slug))
                        {
                            continue;
                        }


                        routes.TryAdd(
                            slug,
                            new SpellRoute(
                                level.Key,
                                slug));
                    }
                }
            }


            _spellRouteIndex =
                routes;


            return _spellRouteIndex;
        }
    }


    /*
     * Spell filenames in the current catalogue are deterministic slugs
     * of their display names. Keep the conversion here so stat-block
     * references do not require a full spell-catalogue load.
     */
    private static string ToSpellSlug(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }


        var normalized =
            value
                .Trim()
                .Normalize(
                    NormalizationForm.FormD);


        var builder =
            new StringBuilder();


        var separatorPending =
            false;


        foreach (var character in normalized)
        {
            var category =
                CharUnicodeInfo.GetUnicodeCategory(
                    character);


            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }


            /*
             * Apostrophes are removed by the spell filename convention
             * rather than converted into hyphens.
             */
            if (
                character == '\''
                ||
                character == '’'
                ||
                character == '‘')
            {
                continue;
            }


            if (char.IsLetterOrDigit(character))
            {
                if (separatorPending && builder.Length > 0)
                {
                    builder.Append('-');
                }


                builder.Append(
                    char.ToLowerInvariant(
                        character));


                separatorPending =
                    false;


                continue;
            }


            separatorPending =
                builder.Length > 0;
        }


        return
            builder
                .ToString()
                .Trim('-');
    }


    // =====================================
    // READ ONE SPELL FILE
    // =====================================

    private async Task<SpellData?>
        LoadSpellFileAsync(
            string file,
            string levelFolder,
            int level,
            string slug)
    {
        try
        {
            await using var stream =
                new FileStream(
                    file,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 16 * 1024,
                    useAsync: true);


            var spell =
                await JsonSerializer
                    .DeserializeAsync<SpellData>(
                        stream,
                        _jsonOptions);


            if (
                spell is null
                ||
                string.IsNullOrWhiteSpace(
                    spell.Name))
            {
                return null;
            }


            NormalizeSpellMetadata(spell);

            spell.Level =
                level;


            spell.LevelFolder =
                levelFolder;


            spell.Slug =
                slug;


            return spell;
        }
        catch (
            JsonException)
        {
            return null;
        }
        catch (
            IOException)
        {
            return null;
        }
    }


    // =====================================
    // SPELL METADATA SANITY CHECKS
    // =====================================

    private static readonly HashSet<string> ClassNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Artificer", "Bard", "Bladebearer", "Cleric", "Druid",
            "Dusksworn", "Favored Soul", "Inscriptor", "Paladin",
            "Petal Knight", "Ranger", "Sorcerer", "Warlock", "Wizard"
        };

    private static void NormalizeSpellMetadata(SpellData spell)
    {
        spell.Classes ??= new();
        spell.SpellGroups ??= new();
        spell.Tags ??= new();

        foreach (var group in spell.SpellGroups.Where(ClassNames.Contains).ToList())
        {
            if (!spell.Classes.Contains(group, StringComparer.OrdinalIgnoreCase))
            {
                spell.Classes.Add(group);
            }
        }

        // Group fields should never contain class names. Preserve the
        // canonical Ritual group for search/filtering and the title icon.
        var ritual = spell.SpellGroups.Any(group =>
                string.Equals(group, "Ritual", StringComparison.OrdinalIgnoreCase))
            || spell.Tags.Any(tag =>
                string.Equals(tag, "Ritual", StringComparison.OrdinalIgnoreCase));

        spell.SpellGroups = spell.SpellGroups
            .Where(group => !ClassNames.Contains(group))
            .Where(group => !string.Equals(group, "Ritual", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ritual)
        {
            spell.SpellGroups.Add("Ritual");
            if (!spell.Tags.Contains("Ritual", StringComparer.OrdinalIgnoreCase))
            {
                spell.Tags.Add("Ritual");
            }
        }
    }

    // =====================================
    // HELPERS
    // =====================================

    private static string BuildCacheKey(
        string levelFolder,
        string slug)
    {
        return
            $"{levelFolder.Trim().ToLowerInvariant()}/" +
            slug.Trim().ToLowerInvariant();
    }


    private static bool IsSafePathPart(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }


        return
            value.IndexOfAny(
                new[]
                {
                    '/',
                    '\\',
                    ':',
                    '*',
                    '?',
                    '"',
                    '<',
                    '>',
                    '|'
                })
            < 0
            &&
            value != "."
            &&
            value != "..";
    }
}
