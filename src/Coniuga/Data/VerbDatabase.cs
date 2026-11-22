using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Coniuga.Data;

/// <summary>
/// Read-only access to verbs.sqlite, the Italian database built by KaikkiVerbs from Wiktionary
/// (kaikki.org). The gzipped file is downloaded once per page load, inflated into the in-memory
/// Emscripten file system and opened with Microsoft.Data.Sqlite. Blazor WebAssembly is
/// single-threaded, so one shared connection is enough.
/// </summary>
/// <remarks>
/// KaikkiVerbs stores what Wiktionary has, in a layout shared by all its languages. The Italian
/// specifics Coniuga needs are worked out here: the app's tense ids, the negative imperative as
/// "non parlare", the plain past participle of reflexive verbs (lavato beside lavatosi), and the
/// regular/irregular marking from <see cref="RegularConjugator"/>.
/// </remarks>
public sealed class VerbDatabase(HttpClient http)
{
    private const string DataUrl = "data/verbs.sqlite.gz";
    private const string LocalPath = "/verbs.sqlite";

    /// <summary>KaikkiVerbs tense id → Coniuga <see cref="TenseId"/>. 41 (negative imperative) is handled separately.</summary>
    private static readonly Dictionary<int, int> TenseMap = new()
    {
        [1] = TenseId.Infinitive, [2] = TenseId.Gerund, [3] = TenseId.PresentParticiple, [4] = TenseId.PastParticiple,
        [10] = TenseId.Present, [11] = TenseId.Imperfect, [12] = TenseId.PastHistoric, [13] = TenseId.Future,
        [20] = TenseId.Conditional, [30] = TenseId.SubjPresent, [31] = TenseId.SubjImperfect, [40] = TenseId.Imperative,
    };
    private const int NegativeImperative = 41;

    private static readonly Dictionary<int, string> TenseNames = new()
    {
        [TenseId.Infinitive] = "infinito", [TenseId.Gerund] = "gerundio", [TenseId.PresentParticiple] = "participio presente",
        [TenseId.PastParticiple] = "participio passato", [TenseId.Present] = "presente", [TenseId.Imperfect] = "imperfetto",
        [TenseId.PastHistoric] = "passato remoto", [TenseId.Future] = "futuro semplice", [TenseId.Conditional] = "condizionale presente",
        [TenseId.SubjPresent] = "congiuntivo presente", [TenseId.SubjImperfect] = "congiuntivo imperfetto", [TenseId.Imperative] = "imperativo",
    };

    private Task? _loading;
    private SqliteConnection? _db;
    private Dictionary<(string Aux, int Tense, int Person), string>? _auxForms;
    private readonly Dictionary<int, Analysis> _analyses = [];

    public int VerbCount { get; private set; }

    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    private async Task LoadAsync()
    {
        var bytes = await http.GetByteArrayAsync(DataUrl);

        // GitHub Pages serves the .gz as-is; a dev server may already have decoded it.
        var isGzip = bytes.Length > 2 && bytes[0] == 0x1f && bytes[1] == 0x8b;
        await using (var file = File.Create(LocalPath))
        {
            if (isGzip)
            {
                await using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
                await gz.CopyToAsync(file);
            }
            else
            {
                await file.WriteAsync(bytes);
            }
        }

        _db = new SqliteConnection($"Data Source={LocalPath};Mode=ReadOnly;Pooling=False");
        _db.Open();
        VerbCount = Scalar<long>("SELECT count(*) FROM verb WHERE has_conjugation = 1") is var n ? (int)n : 0;
    }

    private SqliteConnection Db => _db ?? throw new InvalidOperationException("Database not loaded; call EnsureLoadedAsync first.");

    public List<VerbSummary> SearchInfinitives(string prefix, int limit = 12)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = """
            SELECT id, infinitive, has_conjugation FROM verb
            WHERE infinitive LIKE $p || '%' ESCAPE '\'
            ORDER BY infinitive = $exact DESC, has_conjugation DESC, length(infinitive), infinitive
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$p", EscapeLike(prefix));
        cmd.Parameters.AddWithValue("$exact", prefix);
        cmd.Parameters.AddWithValue("$limit", limit);
        var rows = new List<(int Id, string Infinitive, bool HasConjugation)>();
        using (var r = cmd.ExecuteReader())
            while (r.Read()) rows.Add((r.GetInt32(0), r.GetString(1), r.GetBoolean(2)));
        return rows.Select(x => new VerbSummary(x.Infinitive, x.HasConjugation,
            x.HasConjugation ? Analyze(x.Id, x.Infinitive).IsIrregular : null)).ToList();
    }

    /// <summary>Reverse lookup: which verbs have this exact conjugated form ("vado" → andare). A full scan.</summary>
    public List<FormHit> FindForm(string value, int limit = 8)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = """
            SELECT v.infinitive, f.tense_id, f.person
            FROM form f JOIN verb v ON v.id = f.verb_id
            WHERE f.value IN ($v, 'mi ' || $v, 'ti ' || $v, 'si ' || $v, 'ci ' || $v, 'vi ' || $v)
              AND f.tense_id NOT IN (1, 41)
            GROUP BY v.id, f.tense_id, f.person
            ORDER BY min(f.variant), v.infinitive, f.tense_id, f.person
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$v", value);
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<FormHit>();
        while (r.Read())
            if (TenseMap.TryGetValue(r.GetInt32(1), out var tense))
                list.Add(new(r.GetString(0), TenseNames[tense], r.GetInt32(2)));
        return list;
    }

    public string? RandomInfinitive()
    {
        // Skip tables that are probably broken in the source (almost nothing matches the regular model).
        for (var attempt = 0; attempt < 20; attempt++)
        {
            int id;
            string infinitive;
            using (var cmd = Db.CreateCommand())
            {
                cmd.CommandText = "SELECT id, infinitive FROM verb WHERE has_conjugation = 1 ORDER BY random() LIMIT 1";
                using var r = cmd.ExecuteReader();
                if (!r.Read()) return null;
                (id, infinitive) = (r.GetInt32(0), r.GetString(1));
            }
            if ((Analyze(id, infinitive).IrregularForms ?? 0) < 40) return infinitive;
        }
        return null;
    }

    public VerbDetail? GetVerb(string infinitive)
    {
        int id;
        string? auxiliary, etymology, url, lemma;
        bool hasConjugation;
        using (var cmd = Db.CreateCommand())
        {
            cmd.CommandText = """
                SELECT v.id, v.infinitive, v.auxiliary, v.has_conjugation, l.infinitive, v.etymology, v.url
                FROM verb v LEFT JOIN verb l ON l.id = v.lemma_id
                WHERE v.infinitive = $inf
                """;
            cmd.Parameters.AddWithValue("$inf", infinitive);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            id = r.GetInt32(0);
            infinitive = r.GetString(1);
            auxiliary = Str(r, 2);
            hasConjugation = r.GetBoolean(3);
            lemma = Str(r, 4);
            etymology = Str(r, 5);
            url = Str(r, 6);
        }

        var (reflexive, baseInfinitive) = Reflexive(infinitive);
        var analysis = hasConjugation ? Analyze(id, infinitive) : null;
        var verb = new VerbDetail
        {
            Id = id,
            Infinitive = infinitive,
            ConjugationClass = analysis?.Class,
            Reflexive = reflexive,
            Auxiliary = auxiliary,
            HasConjugation = hasConjugation,
            IsIrregular = analysis?.IsIrregular,
            IrregularForms = analysis?.IrregularForms,
            // lavarsi → lavare; porsi, condursi → porre, condurre
            BaseInfinitive = !reflexive ? null
                : Exists(baseInfinitive) ? baseInfinitive
                : Exists(infinitive[..^2] + "re") ? infinitive[..^2] + "re"
                : null,
            LemmaInfinitive = lemma,
            Etymology = etymology,
            Url = url,
        };
        if (analysis is not null) verb.Forms.AddRange(analysis.Forms);

        ReadTexts("SELECT text FROM definition WHERE verb_id = $id ORDER BY seq", id, verb.Definitions);
        ReadTexts("SELECT ipa FROM pronunciation WHERE verb_id = $id ORDER BY seq", id, verb.Pronunciations);
        return verb;
    }

    /// <summary>Primary forms of avere/essere, used to build the compound tenses.</summary>
    public IReadOnlyDictionary<(string Aux, int Tense, int Person), string> AuxiliaryForms()
    {
        if (_auxForms is not null) return _auxForms;
        _auxForms = [];
        using var cmd = Db.CreateCommand();
        cmd.CommandText = """
            SELECT v.infinitive, f.tense_id, f.person, f.value FROM form f JOIN verb v ON v.id = f.verb_id
            WHERE v.infinitive IN ('avere', 'essere') AND f.variant = 0
            """;
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (TenseMap.TryGetValue(r.GetInt32(1), out var tense))
                _auxForms[(r.GetString(0), tense, r.GetInt32(2))] = r.GetString(3);
        return _auxForms;
    }

    private sealed record Analysis(List<VerbForm> Forms, string? Class, bool? IsIrregular, int? IrregularForms);

    /// <summary>A verb's forms in Coniuga's terms, each compared with the regular paradigm (cached per verb).</summary>
    private Analysis Analyze(int id, string infinitive)
    {
        if (_analyses.TryGetValue(id, out var cached)) return cached;

        var cells = new List<(int Tense, int Person, List<(string Value, string? Note, bool Negative)> Forms)>();
        using (var cmd = Db.CreateCommand())
        {
            cmd.CommandText = "SELECT tense_id, person, value, note FROM form WHERE verb_id = $id ORDER BY tense_id, person, variant";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var (tenseId, person, value, note) = (r.GetInt32(0), r.GetInt32(1), r.GetString(2), Str(r, 3));
                var negative = tenseId == NegativeImperative;
                int tense;
                if (negative)
                {
                    // Coniuga shows the negative imperative for tu only ("non parlare"); for the other
                    // persons it is "non" + the affirmative form.
                    if (person != 2) continue;
                    (tense, value) = (TenseId.Imperative, "non " + value);
                }
                else if (!TenseMap.TryGetValue(tenseId, out tense)) continue;

                var cell = cells.FindIndex(c => c.Tense == tense && c.Person == person);
                if (cell < 0) { cells.Add((tense, person, [])); cell = cells.Count - 1; }
                cells[cell].Forms.Add((value, note, negative));
            }
        }

        // Reflexive verbs list only the reflexive participle (lavatosi); the compound tenses need lavato.
        var baseInf = RegularConjugator.SplitReflexive(infinitive).Base;
        if (Reflexive(infinitive).Reflexive && cells.FirstOrDefault(c => c.Tense == TenseId.PastParticiple).Forms is { Count: > 0 } pp
            && pp.All(f => f.Value.EndsWith("si", StringComparison.Ordinal)))
            pp.Insert(0, (pp[0].Value[..^2], null, false));

        var s1 = cells.FirstOrDefault(c => c.Tense == TenseId.Present && c.Person == 1).Forms?.Select(f => f.Value) ?? [];
        var cls = RegularConjugator.Classify(baseInf, s1);
        var model = RegularConjugator.Generate(infinitive, cls);

        var forms = new List<VerbForm>();
        var irregularPrimary = 0;
        foreach (var (tense, person, list) in cells)
        {
            var n = 0;
            foreach (var (value, note, negative) in list.OrderBy(f => f.Negative))
            {
                bool? irregular = model is not null && model.TryGetValue(new(tense, person, negative), out var expected)
                    ? !expected.Contains(value) : null;
                if (n == 0 && irregular == true && tense != TenseId.Infinitive) irregularPrimary++;
                forms.Add(new VerbForm(tense, person, value, note, negative, irregular));
                n++;
            }
        }

        var className = cls switch
        {
            VerbClass.Are => "are", VerbClass.Ere => "ere", VerbClass.Ire => "ire",
            VerbClass.IreIsc => "ire-isc", VerbClass.IreMixed => "ire-mixed", _ => "other",
        };
        return _analyses[id] = new Analysis(forms, className,
            model is null ? null : irregularPrimary > 0, model is null ? null : irregularPrimary);
    }

    /// <summary>
    /// lavarsi, porsi, condursi: the -rsi verbs, whose forms carry mi/ti/si and whose compound tenses
    /// take essere. Pronominal verbs such as andarsene or farcela are not treated as reflexive.
    /// </summary>
    private static (bool Reflexive, string Base) Reflexive(string infinitive) =>
        infinitive.Length > 4 && infinitive.EndsWith("rsi", StringComparison.Ordinal)
            ? (true, infinitive[..^2] + "e")   // lavarsi → lavare (porsi → porre is tried in GetVerb)
            : (false, infinitive);

    private bool Exists(string infinitive)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM verb WHERE infinitive = $w";
        cmd.Parameters.AddWithValue("$w", infinitive);
        return cmd.ExecuteScalar() is not null;
    }

    private void ReadTexts(string sql, int verbId, List<string> target)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", verbId);
        using var r = cmd.ExecuteReader();
        while (r.Read()) target.Add(r.GetString(0));
    }

    private T? Scalar<T>(string sql)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar() is T t ? t : default;
    }

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
