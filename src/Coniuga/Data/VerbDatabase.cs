using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Coniuga.Data;

/// <summary>
/// Read-only access to verbs.sqlite. The gzipped file is downloaded once per page load,
/// inflated into the in-memory Emscripten file system and opened with Microsoft.Data.Sqlite.
/// Blazor WebAssembly is single-threaded, so one shared connection is enough.
/// </summary>
public sealed class VerbDatabase(HttpClient http)
{
    private const string DataUrl = "data/verbs.sqlite.gz";
    private const string LocalPath = "/verbs.sqlite";

    private Task? _loading;
    private SqliteConnection? _db;
    private Dictionary<(string Aux, int Tense, int Person), string>? _auxForms;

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
            SELECT infinitive, has_conjugation, is_irregular FROM verb
            WHERE infinitive LIKE $p || '%' ESCAPE '\'
            ORDER BY infinitive = $exact DESC, has_conjugation DESC, length(infinitive), infinitive
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$p", EscapeLike(prefix));
        cmd.Parameters.AddWithValue("$exact", prefix);
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<VerbSummary>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetBoolean(1), r.IsDBNull(2) ? null : r.GetBoolean(2)));
        return list;
    }

    /// <summary>Reverse lookup: which verbs have this exact conjugated form ("vado" → andare). A full scan, ~150 ms.</summary>
    public List<FormHit> FindForm(string value, int limit = 8)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = """
            SELECT v.infinitive, t.name_it, f.person
            FROM form f JOIN verb v ON v.id = f.verb_id JOIN tense t ON t.id = f.tense_id
            WHERE f.value IN ($v, 'mi ' || $v, 'ti ' || $v, 'si ' || $v, 'ci ' || $v, 'vi ' || $v)
              AND f.tense_id <> 0
            GROUP BY v.id, f.tense_id, f.person
            ORDER BY v.irregular_forms IS NULL, f.variant, v.infinitive, f.tense_id, f.person
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$v", value);
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<FormHit>();
        while (r.Read()) list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2)));
        return list;
    }

    public string? RandomInfinitive()
    {
        // Skip stubs and tables that are probably broken in the source.
        return Scalar<string>("""
            SELECT infinitive FROM verb
            WHERE has_conjugation = 1 AND coalesce(irregular_forms, 0) < 40
            ORDER BY random() LIMIT 1
            """);
    }

    public VerbDetail? GetVerb(string infinitive)
    {
        VerbDetail verb;
        using (var cmd = Db.CreateCommand())
        {
            cmd.CommandText = """
                SELECT v.id, v.infinitive, v.headword, v.conjugation_class, v.reflexive, v.auxiliary, v.auxiliary_raw,
                       v.has_conjugation, v.is_irregular, v.irregular_forms, b.infinitive, l.infinitive, v.etymology, v.url
                FROM verb v
                LEFT JOIN verb b ON b.id = v.base_id
                LEFT JOIN verb l ON l.id = v.lemma_id
                WHERE v.infinitive = $inf
                """;
            cmd.Parameters.AddWithValue("$inf", infinitive);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            verb = new VerbDetail
            {
                Id = r.GetInt32(0),
                Infinitive = r.GetString(1),
                Headword = Str(r, 2),
                ConjugationClass = Str(r, 3),
                Reflexive = r.GetBoolean(4),
                Auxiliary = Str(r, 5),
                AuxiliaryRaw = Str(r, 6),
                HasConjugation = r.GetBoolean(7),
                IsIrregular = r.IsDBNull(8) ? null : r.GetBoolean(8),
                IrregularForms = r.IsDBNull(9) ? null : r.GetInt32(9),
                BaseInfinitive = Str(r, 10),
                LemmaInfinitive = Str(r, 11),
                Etymology = Str(r, 12),
                Url = Str(r, 13),
            };
        }

        using (var cmd = Db.CreateCommand())
        {
            cmd.CommandText = """
                SELECT tense_id, person, value, note, negative, irregular FROM form
                WHERE verb_id = $id ORDER BY tense_id, person, variant
                """;
            cmd.Parameters.AddWithValue("$id", verb.Id);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                verb.Forms.Add(new(r.GetInt32(0), r.GetInt32(1), r.GetString(2), Str(r, 3),
                    r.GetBoolean(4), r.IsDBNull(5) ? null : r.GetBoolean(5)));
        }

        ReadTexts("definition", verb.Id, verb.Definitions);
        ReadTexts("pronunciation", verb.Id, verb.Pronunciations);

        var synonyms = new List<string>();
        ReadTexts("synonym", verb.Id, synonyms);
        using (var cmd = Db.CreateCommand())
        {
            // "mollare (colloquial)" links to mollare when that verb exists.
            cmd.CommandText = "SELECT 1 FROM verb WHERE infinitive = $w AND has_conjugation = 1";
            var p = cmd.Parameters.Add("$w", SqliteType.Text);
            foreach (var s in synonyms)
            {
                var word = s.Split(' ', 2)[0];
                p.Value = word;
                verb.Synonyms.Add(new(s, cmd.ExecuteScalar() is null ? null : word));
            }
        }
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
            WHERE v.infinitive IN ('avere', 'essere') AND f.variant = 0 AND f.negative = 0
            """;
        using var r = cmd.ExecuteReader();
        while (r.Read()) _auxForms[(r.GetString(0), r.GetInt32(1), r.GetInt32(2))] = r.GetString(3);
        return _auxForms;
    }

    private void ReadTexts(string table, int verbId, List<string> target)
    {
        using var cmd = Db.CreateCommand();
        cmd.CommandText = $"SELECT text FROM {table} WHERE verb_id = $id ORDER BY seq";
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
