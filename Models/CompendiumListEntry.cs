namespace Website_of_Everything.Models;

public sealed class CompendiumListEntry
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public List<string> Categories { get; set; } = new();
    public string Prerequisite { get; set; } = string.Empty;
    public string AbilityScores { get; set; } = string.Empty;
    public string Skills { get; set; } = string.Empty;
    public string Tools { get; set; } = string.Empty;
    public string Languages { get; set; } = string.Empty;
    public string Feat { get; set; } = string.Empty;
}
