namespace Coniuga.Data;

public enum VerbClass { Are, Ere, Ire, IreIsc, IreMixed, Other }

/// <summary>
/// Generates the textbook regular paradigm for a verb so that every scraped form can be
/// flagged regular/irregular. The source data has no such flag: Wiktionary simply lists
/// every form in full, regular or not. Orthographic adjustments that grammars count as
/// regular (cercare → cerchi, mangiare → mangerò, studiare → studi) are applied here.
/// </summary>
public static class RegularConjugator
{
    public readonly record struct Slot(int Tense, int Person, bool Negative);

    private static readonly string[] ReflexivePronouns = ["", "mi", "ti", "si", "ci", "vi", "si"];

    /// <summary>Splits "lavarsi" into ("lavare", true). Other pronominal verbs (andarsene, farcela) are not modelled.</summary>
    public static (string Base, bool Reflexive) SplitReflexive(string infinitive)
    {
        if (infinitive.Length > 4 && infinitive.EndsWith("rsi", StringComparison.Ordinal))
        {
            var b = infinitive[..^2] + "e";
            if (b.EndsWith("are") || b.EndsWith("ere") || b.EndsWith("ire"))
                return (b, true);
        }
        return (infinitive, false);
    }

    /// <summary>Strips a leading reflexive pronoun from a finite form ("mi lavo" → "lavo").</summary>
    public static string StripProclitic(string form)
    {
        foreach (var p in new[] { "mi ", "ti ", "si ", "ci ", "vi " })
            if (form.StartsWith(p, StringComparison.Ordinal)) return form[p.Length..];
        return form;
    }

    public static VerbClass Classify(string baseInfinitive, IEnumerable<string> presentS1Variants)
    {
        if (baseInfinitive.EndsWith("are")) return VerbClass.Are;
        if (baseInfinitive.EndsWith("ere")) return VerbClass.Ere;
        if (!baseInfinitive.EndsWith("ire")) return VerbClass.Other;

        var stem = baseInfinitive[..^3];
        bool isc = false, plain = false;
        foreach (var v in presentS1Variants.Select(StripProclitic))
        {
            if (v == stem + "isco") isc = true;
            else if (v == stem + "o") plain = true;
        }
        return (isc, plain) switch
        {
            (true, true) => VerbClass.IreMixed,
            (true, false) => VerbClass.IreIsc,
            _ => VerbClass.Ire,
        };
    }

    public static Dictionary<Slot, HashSet<string>>? Generate(string infinitive, VerbClass cls)
    {
        if (cls == VerbClass.Other) return null;
        var (baseInf, reflexive) = SplitReflexive(infinitive);
        var stem = baseInf[..^3];
        var map = new Dictionary<Slot, HashSet<string>>();

        void Add(int tense, int person, IEnumerable<string> forms, bool negative = false)
        {
            var key = new Slot(tense, person, negative);
            if (!map.TryGetValue(key, out var set)) map[key] = set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in forms) set.Add(f);
        }

        var classes = cls == VerbClass.IreMixed ? new[] { VerbClass.Ire, VerbClass.IreIsc } : new[] { cls };
        foreach (var c in classes)
        {
            var e = Endings(c);
            for (var p = 1; p <= 6; p++)
            {
                Add(TenseId.Present, p, J(stem, e.Present[p - 1], c));
                Add(TenseId.Imperfect, p, J(stem, e.Imperfect[p - 1], c));
                Add(TenseId.PastHistoric, p, J(stem, e.PastHistoric[p - 1], c));
                Add(TenseId.Future, p, J(stem, e.Future[p - 1], c));
                Add(TenseId.Conditional, p, J(stem, e.Conditional[p - 1], c));
                Add(TenseId.SubjPresent, p, J(stem, e.SubjPresent[p - 1], c));
                Add(TenseId.SubjImperfect, p, J(stem, e.SubjImperfect[p - 1], c));
            }
            Add(TenseId.Gerund, 0, J(stem, e.Gerund, c));
            Add(TenseId.PresentParticiple, 0, J(stem, e.PresentParticiple, c));
            Add(TenseId.PastParticiple, 0, J(stem, e.PastParticiple, c));
            Add(TenseId.Imperative, 2, J(stem, e.ImperativeS2, c));
        }

        // Imperative borrows from present indicative / subjunctive.
        Add(TenseId.Imperative, 3, map[new(TenseId.SubjPresent, 3, false)]);
        Add(TenseId.Imperative, 4, map[new(TenseId.Present, 4, false)]);
        Add(TenseId.Imperative, 5, map[new(TenseId.Present, 5, false)]);
        Add(TenseId.Imperative, 6, map[new(TenseId.SubjPresent, 6, false)]);
        Add(TenseId.Infinitive, 0, [baseInf]);
        Add(TenseId.Imperative, 2, ["non " + baseInf], negative: true);

        return reflexive ? MakeReflexive(map, infinitive, baseInf) : map;
    }

    private static Dictionary<Slot, HashSet<string>> MakeReflexive(Dictionary<Slot, HashSet<string>> plain, string infinitive, string baseInf)
    {
        var r = new Dictionary<Slot, HashSet<string>>();
        foreach (var (slot, forms) in plain)
        {
            IEnumerable<string> mapped = slot switch
            {
                { Tense: TenseId.Infinitive } => [infinitive],
                { Tense: TenseId.Gerund or TenseId.PresentParticiple } => forms.Select(f => f + "si"),
                { Tense: TenseId.PastParticiple } => forms.Concat(forms.Select(f => f + "si")),
                { Tense: TenseId.Imperative, Negative: true } => ["non ti " + baseInf, "non " + baseInf[..^1] + "ti"],
                { Tense: TenseId.Imperative, Person: 2 } => forms.Select(f => f + "ti"),
                { Tense: TenseId.Imperative, Person: 4 } => forms.Select(f => f + "ci"),
                { Tense: TenseId.Imperative, Person: 5 } => forms.Select(f => f + "vi"),
                { Tense: TenseId.Imperative } => forms.Select(f => "si " + f),
                _ => forms.Select(f => ReflexivePronouns[slot.Person] + " " + f),
            };
            r[slot] = new HashSet<string>(mapped, StringComparer.Ordinal);
        }
        return r;
    }

    /// <summary>Joins stem + ending (ending may hold alternatives separated by '|') with Italian spelling rules.</summary>
    private static IEnumerable<string> J(string stem, string endings, VerbClass cls)
    {
        foreach (var ending in endings.Split('|'))
        {
            var front = ending.Length > 0 && ending[0] is 'e' or 'i' or 'é' or 'è' or 'ì';
            if (cls == VerbClass.Are && front)
            {
                if (stem.EndsWith("ci") || stem.EndsWith("gi"))
                {
                    // mangiare → mangi, mangerò, mangiamo (the i only softens the consonant)
                    yield return stem[..^1] + ending;
                    if (ending is "i" or "ino") yield return stem + ending; // sciare → scii
                    continue;
                }
                if (stem.EndsWith('c') || stem.EndsWith('g'))
                {
                    yield return stem + "h" + ending; // cercare → cerchi, pagare → pagherò
                    continue;
                }
            }
            if (stem.EndsWith('i') && ending.StartsWith('i'))
            {
                // studiare → studi, studiamo; inviare → invii, inviino (stressed i)
                yield return stem + ending[1..];
                if (!ending.StartsWith("ia")) yield return stem + ending;
                continue;
            }
            yield return stem + ending;
        }
    }

    private sealed record EndingSet(
        string[] Present, string[] Imperfect, string[] PastHistoric, string[] Future, string[] Conditional,
        string[] SubjPresent, string[] SubjImperfect, string Gerund, string PresentParticiple,
        string PastParticiple, string ImperativeS2);

    private static EndingSet Endings(VerbClass c) => c switch
    {
        VerbClass.Are => new(
            ["o", "i", "a", "iamo", "ate", "ano"],
            ["avo", "avi", "ava", "avamo", "avate", "avano"],
            ["ai", "asti", "ò", "ammo", "aste", "arono"],
            ["erò", "erai", "erà", "eremo", "erete", "eranno"],
            ["erei", "eresti", "erebbe", "eremmo", "ereste", "erebbero"],
            ["i", "i", "i", "iamo", "iate", "ino"],
            ["assi", "assi", "asse", "assimo", "aste", "assero"],
            "ando", "ante", "ato", "a"),
        VerbClass.Ere => new(
            ["o", "i", "e", "iamo", "ete", "ono"],
            ["evo", "evi", "eva", "evamo", "evate", "evano"],
            ["ei|etti", "esti", "é|è|ette", "emmo", "este", "erono|ettero"],
            ["erò", "erai", "erà", "eremo", "erete", "eranno"],
            ["erei", "eresti", "erebbe", "eremmo", "ereste", "erebbero"],
            ["a", "a", "a", "iamo", "iate", "ano"],
            ["essi", "essi", "esse", "essimo", "este", "essero"],
            "endo", "ente", "uto", "i"),
        VerbClass.Ire => new(
            ["o", "i", "e", "iamo", "ite", "ono"],
            ["ivo", "ivi", "iva", "ivamo", "ivate", "ivano"],
            ["ii", "isti", "ì", "immo", "iste", "irono"],
            ["irò", "irai", "irà", "iremo", "irete", "iranno"],
            ["irei", "iresti", "irebbe", "iremmo", "ireste", "irebbero"],
            ["a", "a", "a", "iamo", "iate", "ano"],
            ["issi", "issi", "isse", "issimo", "iste", "issero"],
            "endo", "ente|iente", "ito", "i"),
        VerbClass.IreIsc => Endings(VerbClass.Ire) with
        {
            Present = ["isco", "isci", "isce", "iamo", "ite", "iscono"],
            SubjPresent = ["isca", "isca", "isca", "iamo", "iate", "iscano"],
            ImperativeS2 = "isci",
        },
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };
}
