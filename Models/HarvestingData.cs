namespace Website_of_Everything.Models;

/// <summary>Transcribed reference tables from the user-supplied Harvesting chapter.</summary>
public sealed class HarvestingCatalog
{
    public string Source { get; set; } = string.Empty;
    public List<HarvestSize> Sizes { get; set; } = new();
    public List<HarvestEssence> Essences { get; set; } = new();
    public List<HarvestType> Types { get; set; } = new();
    public List<HarvestRandomRow> OozeRandomComponents { get; set; } = new();
}

public sealed class HarvestSize
{
    public string Name { get; set; } = string.Empty;
    public string Time { get; set; } = string.Empty;
    public int MaxHelpers { get; set; }
}

public sealed class HarvestEssence
{
    public double MinCr { get; set; }
    public double MaxCr { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Dc { get; set; }
    public string Rarity { get; set; } = string.Empty;
    public int Sell { get; set; }
    public int Buy { get; set; }
    public int SellWithSupplies { get; set; }
    public int BuyWithSupplies { get; set; }
}

public sealed class HarvestType
{
    public string Name { get; set; } = string.Empty;
    public string Skill { get; set; } = string.Empty;
    public List<HarvestComponent> Components { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public string ValueNote { get; set; } = string.Empty;
    public string Special { get; set; } = string.Empty;
}

public sealed class HarvestComponent
{
    public string Name { get; set; } = string.Empty;
    public int Dc { get; set; }
    public bool Edible { get; set; }
    public bool Crafting { get; set; } = true;
    public bool Volatile { get; set; }
    public bool MonsterForgedOnly { get; set; }
    public string Note { get; set; } = string.Empty;
}

public sealed class HarvestRandomRow
{
    public string Roll { get; set; } = string.Empty;
    public string Component { get; set; } = string.Empty;
}
