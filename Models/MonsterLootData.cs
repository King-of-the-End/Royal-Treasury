using System.Text.Json;

namespace Website_of_Everything.Models;

/// <summary>Optional, creature-specific loot from either the outer creature sheet or a stat-block variant.</summary>
public sealed class MonsterLootSection
{
    public string Title { get; set; } = "Unique loot";
    public string Description { get; set; } = string.Empty;
    public List<MonsterLootItem> Items { get; set; } = new();
    public List<MonsterLootTable> Tables { get; set; } = new();
}

public sealed class MonsterLootItem
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Quantity { get; set; } = string.Empty;
    public string Dc { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
}

public sealed class MonsterLootTable
{
    public string Title { get; set; } = string.Empty;
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

/// <summary>
/// Reads optional loot in flexible shapes. Does not fabricate rewards for monster files that have none.
/// Expected examples: "Loot": "..."; "Unique Loot": ["...", {...}];
/// "Loot": {"description":"...","items":[...],"tables":[{"headers":[...],"rows":[...]}]}.
/// </summary>
public static class MonsterLootParser
{
    private static readonly HashSet<string> LootKeys = new(StringComparer.Ordinal)
    {
        "loot", "uniqueloot", "monsterloot", "treasure", "drops", "harvestloot",
        "harvestingloot", "harvestableloot", "lootdrops", "lootinformation",
        "harvesting", "harvestables", "harvestcomponents", "loottable",
        "harvesttable", "uniquedrops", "specialloot"
    };

    private static string Key(string name) => new(name.Where(char.IsLetterOrDigit)
        .Select(char.ToLowerInvariant).ToArray());

    public static List<MonsterLootSection> Parse(JsonElement parent)
    {
        var sections = new List<MonsterLootSection>();
        if (parent.ValueKind != JsonValueKind.Object) return sections;
        foreach (var property in parent.EnumerateObject())
        {
            if (Key(property.Name) == "additionalsections" && property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in property.Value.EnumerateArray())
                {
                    var sectionType = First(child, "section_type", "type", "title");
                    if (!LootKeys.Contains(Key(sectionType))) continue;
                    var extra = new MonsterLootSection { Title = sectionType };
                    Populate(extra, child);
                    if (extra.Items.Count > 0 || extra.Tables.Count > 0 ||
                        !string.IsNullOrWhiteSpace(extra.Description)) sections.Add(extra);
                }
                continue;
            }
            if (!LootKeys.Contains(Key(property.Name))) continue;
            if (property.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) continue;
            var section = new MonsterLootSection { Title = property.Name.Replace('_', ' ') };
            Populate(section, property.Value);
            if (section.Items.Count != 0 || section.Tables.Count != 0 ||
                !string.IsNullOrWhiteSpace(section.Description)) sections.Add(section);
        }
        return sections;
    }

    public static void AddDistinct(List<MonsterLootSection> target, IEnumerable<MonsterLootSection> source)
    {
        foreach (var section in source)
        {
            var signature = JsonSerializer.Serialize(section);
            if (!target.Any(x => JsonSerializer.Serialize(x) == signature)) target.Add(section);
        }
    }

    private static void Populate(MonsterLootSection section, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
            case JsonValueKind.Number:
                section.Description = Show(element);
                return;
            case JsonValueKind.Array:
                foreach (var row in element.EnumerateArray()) AddItemOrTable(section, row);
                return;
            case JsonValueKind.Object:
                if (TryGet(element, "title", out var title) && title.ValueKind == JsonValueKind.String)
                    section.Title = title.GetString() ?? section.Title;
                if (TryGet(element, "description", out var description)) section.Description = Show(description);
                else if (TryGet(element, "text", out var text)) section.Description = Show(text);
                if (TryGet(element, "raw_text", out var raw) && !string.IsNullOrWhiteSpace(Show(raw)))
                    section.Description = string.IsNullOrWhiteSpace(section.Description)
                        ? Show(raw) : section.Description + "\n" + Show(raw);
                if (TryGet(element, "notes", out var notes) &&
                    notes.ValueKind is JsonValueKind.String or JsonValueKind.Array)
                {
                    var noteText = notes.ValueKind == JsonValueKind.Array
                        ? string.Join("\n", notes.EnumerateArray().Select(Show)) : Show(notes);
                    section.Description = string.IsNullOrWhiteSpace(section.Description)
                        ? noteText : section.Description + "\n" + noteText;
                }
                if (TryGet(element, "headers", out _) && TryGet(element, "rows", out _))
                    section.Tables.Add(ParseTable(element));
                foreach (var property in element.EnumerateObject())
                {
                    switch (Key(property.Name))
                    {
                        case "items": case "entries": case "components": case "drops":
                        case "rewards": case "uniqueloot":
                            if (property.Value.ValueKind == JsonValueKind.Array)
                                foreach (var item in property.Value.EnumerateArray()) AddItemOrTable(section, item);
                            else AddItemOrTable(section, property.Value);
                            break;
                        case "table": case "tables":
                            if (property.Value.ValueKind == JsonValueKind.Array)
                                foreach (var tbl in property.Value.EnumerateArray())
                                    if (tbl.ValueKind == JsonValueKind.Object) section.Tables.Add(ParseTable(tbl));
                            else if (property.Value.ValueKind == JsonValueKind.Object)
                                section.Tables.Add(ParseTable(property.Value));
                            break;
                        case "title": case "description": case "text": case "notes":
                        case "rawtext": case "sectiontype":
                        case "headers": case "rows": break;
                        default:
                            // Also support "Loot": {"Gemstones":"2d4","Heart":{...}}.
                            if (property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                                section.Items.Add(new MonsterLootItem { Name = property.Name, Description = Show(property.Value) });
                            else if (property.Value.ValueKind == JsonValueKind.Object)
                                AddItemOrTable(section, property.Value, property.Name);
                            break;
                    }
                }
                break;
        }
    }

    private static void AddItemOrTable(MonsterLootSection section, JsonElement item, string? fallbackName = null)
    {
        if (item.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return;
        if (item.ValueKind != JsonValueKind.Object)
        {
            section.Items.Add(new MonsterLootItem { Name = fallbackName ?? Show(item) });
            return;
        }
        if (TryGet(item, "rows", out _) && TryGet(item, "headers", out _))
        {
            section.Tables.Add(ParseTable(item)); return;
        }
        var name = First(item, "name", "item", "component", "title", "loot");
        var detail = First(item, "description", "text", "effect", "notes", "details");
        var amount = First(item, "quantity", "amount", "count");
        var dc = First(item, "component_dc", "harvest_dc", "dc");
        var imageUrl = First(item, "image_url", "imageUrl", "image", "picture", "thumbnail");
        if (!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(detail) || fallbackName != null)
        {
            section.Items.Add(new MonsterLootItem {
                Name = name.Length > 0 ? name : fallbackName ?? "Loot entry",
                Description = detail, Quantity = amount, Dc = dc, ImageUrl = imageUrl
            });
        }
        else
        {
            foreach (var property in item.EnumerateObject())
                section.Items.Add(new MonsterLootItem { Name = property.Name, Description = Show(property.Value) });
        }
    }

    private static MonsterLootTable ParseTable(JsonElement element)
    {
        var table = new MonsterLootTable { Title = First(element, "title", "name", "caption") };
        if (TryGet(element, "headers", out var h) && h.ValueKind == JsonValueKind.Array)
            table.Headers = h.EnumerateArray().Select(Show).ToList();
        if (TryGet(element, "rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind == JsonValueKind.Array)
                    table.Rows.Add(row.EnumerateArray().Select(Show).ToList());
                else if (row.ValueKind == JsonValueKind.Object)
                    table.Rows.Add(table.Headers.Count > 0
                        ? table.Headers.Select(k => TryGet(row, k, out var v) ? Show(v) : "").ToList()
                        : row.EnumerateObject().Select(p => Show(p.Value)).ToList());
                else table.Rows.Add(new List<string> { Show(row) });
            }
        return table;
    }

    private static string First(JsonElement root, params string[] fields)
    {
        foreach (var field in fields)
            if (TryGet(root, field, out var value)) return Show(value);
        return string.Empty;
    }

    private static bool TryGet(JsonElement root, string name, out JsonElement result)
    {
        if (root.ValueKind == JsonValueKind.Object)
            foreach (var property in root.EnumerateObject())
                if (Key(property.Name) == Key(name)) { result = property.Value; return true; }
        result = default; return false;
    }

    private static string Show(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.True => "Yes",
        JsonValueKind.False => "No",
        _ => value.GetRawText()
    };
}
