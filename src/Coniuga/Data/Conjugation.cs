namespace Coniuga.Data;

/// <summary>One displayed piece of text; irregular pieces are highlighted.</summary>
public sealed record Piece(string Text, bool Irregular);

public sealed class Row
{
    public string Pronoun { get; init; } = "";
    public List<Piece> Primary { get; } = [];
    public List<VerbForm> Variants { get; } = [];
}

public sealed class TenseCard
{
    public string Name { get; init; } = "";
    public string English { get; init; } = "";
    public bool Compound { get; init; }
    public List<Row> Rows { get; } = [];
    public string? Footnote { get; set; }
}

public sealed class MoodSection
{
    public string Name { get; init; } = "";
    public List<TenseCard> Cards { get; } = [];
}

public sealed class NonFinite
{
    public string Name { get; init; } = "";
    public List<Piece> Primary { get; } = [];
    public List<VerbForm> Variants { get; } = [];
}

public sealed class ConjugationView
{
    public List<NonFinite> NonFinite { get; } = [];
    public List<MoodSection> Moods { get; } = [];
    public string? AuxiliaryNote { get; set; }
}

/// <summary>
/// Arranges the stored simple-tense forms into tables and builds the compound tenses
/// (not in the source data) from the auxiliary and the past participle.
/// </summary>
public static class ConjugationBuilder
{
    private static readonly string[] Plain = ["", "io", "tu", "lui/lei", "noi", "voi", "loro"];
    private static readonly string[] Subj = ["", "che io", "che tu", "che lui/lei", "che noi", "che voi", "che loro"];
    private static readonly string[] Imper = ["", "", "(tu)", "(Lei)", "(noi)", "(voi)", "(Loro)"];
    private static readonly string[] Clitic = ["", "mi", "ti", "si", "ci", "vi", "si"];

    public static ConjugationView Build(VerbDetail verb, IReadOnlyDictionary<(string Aux, int Tense, int Person), string> auxForms)
    {
        var view = new ConjugationView();
        var cells = verb.Forms
            .GroupBy(f => (f.TenseId, f.Person))
            .ToDictionary(g => g.Key, g => g.ToList());

        List<VerbForm> Cell(int tense, int person) => cells.GetValueOrDefault((tense, person)) ?? [];

        // Auxiliary + past participle for the compound tenses.
        var aux = verb.Reflexive ? "essere" : verb.Auxiliary switch
        {
            "essere" => "essere",
            _ => "avere",
        };
        view.AuxiliaryNote = verb.Reflexive ? null : verb.Auxiliary switch
        {
            "avere|essere" => "Compound tenses shown with avere; this verb also takes essere" +
                              (verb.AuxiliaryRaw is { } raw ? $" ({raw})." : "."),
            null => "The source gives no auxiliary; compound tenses are shown with avere.",
            _ => null,
        };

        var participle = Cell(TenseId.PastParticiple, 0).FirstOrDefault(f => !f.Value.EndsWith("si"));
        var ppSingular = participle is null ? null : Agree(participle.Value, aux, plural: false);
        var ppPlural = participle is null ? null : Agree(participle.Value, aux, plural: true);

        // Non-finite forms.
        view.NonFinite.Add(Simple("infinito", Cell(TenseId.Infinitive, 0)));
        if (participle is not null)
        {
            var inf = verb.Reflexive ? "essersi" : aux;
            view.NonFinite.Add(Compound("infinito passato", inf, ppSingular!, participle.Irregular == true));
        }
        view.NonFinite.Add(Simple("gerundio", Cell(TenseId.Gerund, 0)));
        if (participle is not null)
        {
            var ger = verb.Reflexive ? "essendosi" : aux == "essere" ? "essendo" : "avendo";
            view.NonFinite.Add(Compound("gerundio passato", ger, ppSingular!, participle.Irregular == true));
        }
        view.NonFinite.Add(Simple("participio presente", Cell(TenseId.PresentParticiple, 0)));
        view.NonFinite.Add(Simple("participio passato", Cell(TenseId.PastParticiple, 0)));
        view.NonFinite.RemoveAll(n => n.Primary.Count == 0);

        TenseCard SimpleCard(int tense, string name, string english, string[] pronouns)
        {
            var card = new TenseCard { Name = name, English = english };
            for (var p = 1; p <= 6; p++)
            {
                var forms = Cell(tense, p).Where(f => !f.Negative).ToList();
                if (tense == TenseId.Imperative && p == 1) continue;
                var row = new Row { Pronoun = pronouns[p] };
                if (forms.Count > 0)
                {
                    row.Primary.Add(new(forms[0].Value, forms[0].Irregular == true));
                    row.Variants.AddRange(forms.Skip(1));
                }
                card.Rows.Add(row);
            }
            return card;
        }

        TenseCard? CompoundCard(int auxTense, string name, string english, string[] pronouns)
        {
            if (participle is null) return null;
            var card = new TenseCard { Name = name, English = english, Compound = true };
            for (var p = 1; p <= 6; p++)
            {
                var row = new Row { Pronoun = pronouns[p] };
                // Defective verbs (accadere: only 3rd person) get compounds only where the simple tense exists.
                if (Cell(TenseId.Present, p).Count > 0 && auxForms.TryGetValue((aux, auxTense, p), out var a))
                {
                    var prefix = verb.Reflexive ? $"{Clitic[p]} {a} " : $"{a} ";
                    row.Primary.Add(new(prefix, false));
                    row.Primary.Add(new(p <= 3 ? ppSingular! : ppPlural!, participle.Irregular == true));
                }
                card.Rows.Add(row);
            }
            return card.Rows.Any(r => r.Primary.Count > 0) ? card : null;
        }

        var indicative = new MoodSection { Name = "Indicativo" };
        indicative.Cards.Add(SimpleCard(TenseId.Present, "presente", "present", Plain));
        indicative.Cards.AddIfNotNull(CompoundCard(TenseId.Present, "passato prossimo", "present perfect", Plain));
        indicative.Cards.Add(SimpleCard(TenseId.Imperfect, "imperfetto", "imperfect", Plain));
        indicative.Cards.AddIfNotNull(CompoundCard(TenseId.Imperfect, "trapassato prossimo", "pluperfect", Plain));
        indicative.Cards.Add(SimpleCard(TenseId.PastHistoric, "passato remoto", "past historic", Plain));
        indicative.Cards.AddIfNotNull(CompoundCard(TenseId.PastHistoric, "trapassato remoto", "past anterior", Plain));
        indicative.Cards.Add(SimpleCard(TenseId.Future, "futuro semplice", "future", Plain));
        indicative.Cards.AddIfNotNull(CompoundCard(TenseId.Future, "futuro anteriore", "future perfect", Plain));

        var subjunctive = new MoodSection { Name = "Congiuntivo" };
        subjunctive.Cards.Add(SimpleCard(TenseId.SubjPresent, "presente", "present", Subj));
        subjunctive.Cards.AddIfNotNull(CompoundCard(TenseId.SubjPresent, "passato", "perfect", Subj));
        subjunctive.Cards.Add(SimpleCard(TenseId.SubjImperfect, "imperfetto", "imperfect", Subj));
        subjunctive.Cards.AddIfNotNull(CompoundCard(TenseId.SubjImperfect, "trapassato", "pluperfect", Subj));

        var conditional = new MoodSection { Name = "Condizionale" };
        conditional.Cards.Add(SimpleCard(TenseId.Conditional, "presente", "present", Plain));
        conditional.Cards.AddIfNotNull(CompoundCard(TenseId.Conditional, "passato", "perfect", Plain));

        var imperative = new MoodSection { Name = "Imperativo" };
        var imp = SimpleCard(TenseId.Imperative, "imperativo", "imperative", Imper);
        var negative = Cell(TenseId.Imperative, 2).Where(f => f.Negative).Select(f => f.Value).ToList();
        if (negative.Count > 0) imp.Footnote = "negativo (tu): " + string.Join(", ", negative);
        imperative.Cards.Add(imp);

        view.Moods.AddRange([indicative, subjunctive, conditional, imperative]);
        foreach (var mood in view.Moods)
            mood.Cards.RemoveAll(c => c.Rows.All(r => r.Primary.Count == 0));
        view.Moods.RemoveAll(m => m.Cards.Count == 0);
        return view;
    }

    /// <summary>With essere the participle agrees: andato → andato/a, andati/e.</summary>
    private static string Agree(string pp, string aux, bool plural)
    {
        if (aux != "essere" || !pp.EndsWith('o')) return pp;
        var stem = pp[..^1];
        return plural ? $"{stem}i/e" : $"{stem}o/a";
    }

    private static NonFinite Simple(string name, List<VerbForm> forms)
    {
        var n = new NonFinite { Name = name };
        if (forms.Count > 0)
        {
            n.Primary.Add(new(forms[0].Value, forms[0].Irregular == true));
            n.Variants.AddRange(forms.Skip(1));
        }
        return n;
    }

    private static NonFinite Compound(string name, string aux, string pp, bool irregular)
    {
        var n = new NonFinite { Name = name };
        n.Primary.Add(new(aux + " ", false));
        n.Primary.Add(new(pp, irregular));
        return n;
    }

    private static void AddIfNotNull<T>(this List<T> list, T? item) where T : class
    {
        if (item is not null) list.Add(item);
    }
}
