// Builds the app's verb database from the Wiktionary data in data/wiktionary-verbs.zip:
//   data/coniuga.sqlite                       the database, for inspection (not committed)
//   src/Coniuga/wwwroot/data/verbs.sqlite.gz  what the app downloads
//
// usage: dotnet run --project src/Coniuga.DataExport [-- --report report.txt]
//   --report writes every form that deviates from the regular model, for tuning RegularConjugator.

using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coniuga.DataExport;
using Microsoft.Data.Sqlite;

var reportIdx = Array.IndexOf(args, "--report");
var reportPath = reportIdx >= 0 && reportIdx + 1 < args.Length ? args[reportIdx + 1] : null;

var root = FindRepositoryRoot();
var sourceZip = Path.Combine(root, "data", "wiktionary-verbs.zip");
var outputPath = Path.Combine(root, "data", "coniuga.sqlite");
var gzPath = Path.Combine(root, "src", "Coniuga", "wwwroot", "data", "verbs.sqlite.gz");

Console.WriteLine($"Reading  {sourceZip}");
var sw = Stopwatch.StartNew();

List<SourceVerb> sources;
using (var zip = ZipFile.OpenRead(sourceZip))
{
    sources = zip.Entries
        .Where(e => e.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        .Select(e =>
        {
            using var s = e.Open();
            return JsonSerializer.Deserialize<SourceVerb>(s)!;
        })
        .OrderBy(v => v.word, StringComparer.Ordinal)
        .ToList();
}
Console.WriteLine($"Parsed   {sources.Count} files in {sw.Elapsed.TotalSeconds:F1}s");

if (File.Exists(outputPath)) File.Delete(outputPath);

using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = outputPath, Pooling = false, ForeignKeys = false }.ToString()))
{
    db.Open();
    Exec(db, Schema.Sql);

    using var tx = db.BeginTransaction();

    Exec(db, "INSERT INTO meta(key, value) VALUES ('schema_version', '1'), ('source', 'en.wiktionary.org (scraped 2021), CC BY-SA 4.0'), ('generated_utc', $t)",
        ("$t", DateTime.UtcNow.ToString("O")));
    foreach (var t in Tenses.All)
        Exec(db, "INSERT INTO tense VALUES ($id, $code, $mood, $it, $en, $finite)",
            ("$id", t.Id), ("$code", t.Code), ("$mood", t.Mood), ("$it", t.NameIt), ("$en", t.NameEn), ("$finite", t.Finite));
    for (var p = 0; p < Tenses.PersonCodes.Length; p++)
        Exec(db, "INSERT INTO person VALUES ($id, $code, $pronoun)", ("$id", p), ("$code", Tenses.PersonCodes[p]), ("$pronoun", Tenses.Pronouns[p]));

    var ids = sources.Select((v, i) => (v.word, id: i + 1)).ToDictionary(x => x.word, x => x.id, StringComparer.Ordinal);

    var insVerb = Prepare(db, """
        INSERT INTO verb(id, infinitive, headword, conjugation_class, reflexive, auxiliary, auxiliary_raw,
                         has_conjugation, is_irregular, irregular_forms, base_id, lemma_id, etymology, page_id, url)
        VALUES ($id, $inf, $head, $cls, $refl, $aux, $auxraw, $has, $irr, $irrn, $base, $lemma, $ety, $page, $url)
        """);
    var insForm = Prepare(db, "INSERT INTO form VALUES ($v, $t, $p, $n, $value, $note, $neg, $irr)");
    var insText = new Dictionary<string, SqliteCommand>();
    foreach (var table in new[] { "definition", "pronunciation", "synonym", "related" })
        insText[table] = Prepare(db, $"INSERT INTO {table} VALUES ($v, $n, $text)");

    var lemmaRx = new Regex(@"\bof ([\p{L}']+)\s*$", RegexOptions.CultureInvariant);
    var report = new Report();
    long formCount = 0;

    foreach (var src in sources)
    {
        var id = ids[src.word];
        var conj = src.conjugations ?? [];
        var (baseInf, reflexive) = RegularConjugator.SplitReflexive(src.word);

        // Parse all cells.
        string? auxRaw = null;
        var cells = new List<(int Tense, int Person, List<ParsedForm> Forms)>();
        foreach (var c in conj)
        {
            if (c.group == "auxiliaryverb") { auxRaw = c.value.Trim(); continue; }
            var tense = Tenses.ByCode[c.group];
            var person = Tenses.PersonFromForm(c.form);
            cells.Add((tense.Id, person, FormParser.Parse(c.value)));
        }

        VerbClass? cls = null;
        Dictionary<RegularConjugator.Slot, HashSet<string>>? model = null;
        if (conj.Length > 0)
        {
            var s1 = cells.FirstOrDefault(x => x.Tense == Tenses.Present && x.Person == 1).Forms?.Select(f => f.Value) ?? [];
            cls = RegularConjugator.Classify(baseInf, s1);
            model = RegularConjugator.Generate(src.word, cls.Value);
        }

        var irregularPrimary = 0;
        foreach (var (tense, person, forms) in cells)
        {
            for (var n = 0; n < forms.Count; n++)
            {
                var f = forms[n];
                bool? irregular = null;
                HashSet<string>? expected = null;
                if (model?.TryGetValue(new(tense, person, f.Negative), out expected) == true)
                    irregular = !expected!.Contains(f.Value);

                if (n == 0 && irregular == true && tense != Tenses.Infinitive)
                {
                    irregularPrimary++;
                    report.Deviation(cls!.Value, tense, person, src.word, f.Value, expected!);
                }

                Bind(insForm, ("$v", id), ("$t", tense), ("$p", person), ("$n", n), ("$value", f.Value),
                    ("$note", f.Note), ("$neg", f.Negative), ("$irr", irregular));
                insForm.ExecuteNonQuery();
                formCount++;
            }
        }
        if (model is not null) report.Verb(cls!.Value, irregularPrimary > 0);

        int? lemmaId = null;
        if (conj.Length == 0 && src.definitions is { Length: > 0 } defs)
        {
            var m = lemmaRx.Match(defs[0]);
            if (m.Success && ids.TryGetValue(m.Groups[1].Value, out var l) && l != id) lemmaId = l;
        }
        int? baseId = reflexive && ids.TryGetValue(baseInf, out var b) ? b : null;

        var aux = auxRaw is null ? null : FormParser.NormalizeAuxiliary(auxRaw);
        Bind(insVerb,
            ("$id", id), ("$inf", src.word),
            ("$head", src.description != src.word ? src.description : null),
            ("$cls", cls switch
            {
                null => null, VerbClass.Are => "are", VerbClass.Ere => "ere", VerbClass.Ire => "ire",
                VerbClass.IreIsc => "ire-isc", VerbClass.IreMixed => "ire-mixed", _ => "other",
            }),
            ("$refl", reflexive), ("$aux", aux),
            ("$auxraw", auxRaw is not null && auxRaw != aux ? auxRaw : null),
            ("$has", conj.Length > 0),
            ("$irr", model is null ? null : irregularPrimary > 0),
            ("$irrn", model is null ? null : irregularPrimary),
            ("$base", baseId), ("$lemma", lemmaId),
            ("$ety", src.etymology), ("$page", src.page_id), ("$url", src.url));
        insVerb.ExecuteNonQuery();

        InsertTexts(insText["definition"], id, src.definitions);
        InsertTexts(insText["pronunciation"], id, src.pronunciations);
        InsertTexts(insText["synonym"], id, src.synonyms);
        InsertTexts(insText["related"], id, src.related);
    }

    tx.Commit();

    // Rows reference verbs inserted later (lemma/base), so FKs are checked once at the end.
    using (var check = Prepare(db, "PRAGMA foreign_key_check"))
    using (var r = check.ExecuteReader())
        if (r.Read()) throw new InvalidDataException($"Foreign key violation in table {r.GetString(0)}");

    // No index on form.value: the app's reverse lookup ("vado" -> andare) scans the table in
    // ~150 ms, and the index would add 15 MB (35 instead of 20 MB, 10.5 instead of 5.8 MB gzipped).
    Exec(db, "ANALYZE");
    Exec(db, "VACUUM");
    Console.WriteLine($"Wrote    {sources.Count} verbs, {formCount} forms in {sw.Elapsed.TotalSeconds:F1}s");
    Console.Write(report.Summary());
    if (reportPath is not null) { File.WriteAllText(reportPath, report.Details()); Console.WriteLine($"Report   {reportPath}"); }
}
SqliteConnection.ClearAllPools();

// GitHub Pages won't serve a pre-compressed file with Content-Encoding, so the app gets a .gz
// and inflates it itself (GZipStream works in browser-wasm).
Directory.CreateDirectory(Path.GetDirectoryName(gzPath)!);
using (var input = File.OpenRead(outputPath))
using (var output = File.Create(gzPath))
using (var gz = new GZipStream(output, CompressionLevel.SmallestSize))
    input.CopyTo(gz);
Console.WriteLine($"Output   {outputPath} ({new FileInfo(outputPath).Length / 1024.0 / 1024:F1} MB)");
Console.WriteLine($"         {gzPath} ({new FileInfo(gzPath).Length / 1024.0 / 1024:F1} MB)");

static void InsertTexts(SqliteCommand cmd, int verbId, string[]? items)
{
    if (items is null) return;
    for (var i = 0; i < items.Length; i++)
    {
        var text = items[i]?.Trim();
        if (string.IsNullOrEmpty(text)) continue;
        Bind(cmd, ("$v", verbId), ("$n", i), ("$text", text));
        cmd.ExecuteNonQuery();
    }
}

static SqliteCommand Prepare(SqliteConnection db, string sql)
{
    var cmd = db.CreateCommand();
    cmd.CommandText = sql;
    return cmd;
}

static void Bind(SqliteCommand cmd, params (string Name, object? Value)[] ps)
{
    foreach (var (name, value) in ps)
    {
        var v = value switch { null => DBNull.Value, bool x => x ? 1 : 0, _ => value };
        if (cmd.Parameters.Contains(name)) cmd.Parameters[name].Value = v;
        else cmd.Parameters.AddWithValue(name, v);
    }
}

static void Exec(SqliteConnection db, string sql, params (string Name, object? Value)[] ps)
{
    using var cmd = Prepare(db, sql);
    Bind(cmd, ps);
    cmd.ExecuteNonQuery();
}

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "data", "wiktionary-verbs.zip"))) return dir.FullName;
    throw new DirectoryNotFoundException("data/wiktionary-verbs.zip not found above " + AppContext.BaseDirectory);
}
