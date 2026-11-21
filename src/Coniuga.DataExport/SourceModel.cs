namespace Coniuga.DataExport;

// Shape of one file in data/wiktionary-verbs.zip (<letter>/<verb>.json), scraped from en.wiktionary.org.
public sealed class SourceVerb
{
    public SourceConjugation[]? conjugations { get; set; }
    public string[]? definitions { get; set; }
    public string? description { get; set; }
    public string? etymology { get; set; }
    public int page_id { get; set; }
    public string[]? pronunciations { get; set; }
    public string[]? related { get; set; }
    public string[]? synonyms { get; set; }
    public string? url { get; set; }
    public string word { get; set; } = "";
}

public sealed class SourceConjugation
{
    public string group { get; set; } = "";
    public string value { get; set; } = "";
    public string? form { get; set; }
}
