namespace Coniuga.Data;

public sealed record VerbSummary(string Infinitive, bool HasConjugation, bool? IsIrregular);

public sealed record FormHit(string Infinitive, string TenseName, int Person);

public sealed record VerbForm(int TenseId, int Person, string Value, string? Note, bool Negative, bool? Irregular);

public sealed record Synonym(string Text, string? Target);

public sealed class VerbDetail
{
    public int Id { get; init; }
    public string Infinitive { get; init; } = "";
    public string? Headword { get; init; }
    public string? ConjugationClass { get; init; }
    public bool Reflexive { get; init; }
    public string? Auxiliary { get; init; }
    public string? AuxiliaryRaw { get; init; }
    public bool HasConjugation { get; init; }
    public bool? IsIrregular { get; init; }
    public int? IrregularForms { get; init; }
    public string? BaseInfinitive { get; init; }
    public string? LemmaInfinitive { get; init; }
    public string? Etymology { get; init; }
    public string? Url { get; init; }
    public List<string> Definitions { get; } = [];
    public List<string> Pronunciations { get; } = [];
    public List<Synonym> Synonyms { get; } = [];
    public List<VerbForm> Forms { get; } = [];

    /// <summary>A regular-class verb where almost nothing matches the regular model: the Wiktionary table is most likely broken.</summary>
    public bool LooksUnreliable => IrregularForms >= 40 && ConjugationClass is "are" or "ire-isc";
}

/// <summary>Tense ids are the source group_sort values (see tense table).</summary>
public static class TenseId
{
    public const int Infinitive = 0, Gerund = 2, PresentParticiple = 3, PastParticiple = 4,
        Present = 5, Imperfect = 6, PastHistoric = 7, Future = 8, Conditional = 9,
        SubjPresent = 10, SubjImperfect = 11, Imperative = 12;
}
