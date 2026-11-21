namespace Coniuga.DataExport;

public sealed record Tense(int Id, string Code, string Mood, string NameIt, string NameEn, bool Finite);

public static class Tenses
{
    // Id = the source "group_sort" value. group_sort 1 ("auxiliaryverb") is not a form;
    // it goes to verb.auxiliary instead.
    public static readonly Tense[] All =
    [
        new(0,  "infinitive",              "infinitive",  "infinito",               "infinitive",          false),
        new(2,  "gerund",                  "gerund",      "gerundio",               "gerund",              false),
        new(3,  "presentparticiple",       "participle",  "participio presente",    "present participle",  false),
        new(4,  "pastparticiple",          "participle",  "participio passato",     "past participle",     false),
        new(5,  "indicative/present",      "indicative",  "presente",               "present",             true),
        new(6,  "indicative/imperfect",    "indicative",  "imperfetto",             "imperfect",           true),
        new(7,  "indicative/pasthistoric", "indicative",  "passato remoto",         "past historic",       true),
        new(8,  "indicative/future",       "indicative",  "futuro semplice",        "future",              true),
        new(9,  "conditional/present",     "conditional", "condizionale presente",  "present conditional", true),
        new(10, "subjunctive/present",     "subjunctive", "congiuntivo presente",   "present subjunctive", true),
        new(11, "subjunctive/imperfect",   "subjunctive", "congiuntivo imperfetto", "imperfect subjunctive", true),
        new(12, "imperative",              "imperative",  "imperativo",             "imperative",          true),
    ];

    public static readonly Dictionary<string, Tense> ByCode = All.ToDictionary(t => t.Code);

    public const int Infinitive = 0, Gerund = 2, PresentParticiple = 3, PastParticiple = 4,
        Present = 5, Imperfect = 6, PastHistoric = 7, Future = 8, Conditional = 9,
        SubjPresent = 10, SubjImperfect = 11, Imperative = 12;

    // person: 0 = non-finite, 1..6 = io, tu, lui/lei, noi, voi, loro.
    // The source suffixes "-a" (subjunctive) and "-b" (imperative s3/p3) only tell
    // Wiktionary which pronoun header to print, so they are dropped.
    public static int PersonFromForm(string? form) => form?[..2] switch
    {
        null => 0,
        "s1" => 1, "s2" => 2, "s3" => 3,
        "p1" => 4, "p2" => 5, "p3" => 6,
        _ => throw new InvalidDataException($"Unknown form '{form}'"),
    };

    public static readonly string[] PersonCodes = ["", "s1", "s2", "s3", "p1", "p2", "p3"];
    public static readonly string[] Pronouns = ["", "io", "tu", "lui/lei", "noi", "voi", "loro"];
}
