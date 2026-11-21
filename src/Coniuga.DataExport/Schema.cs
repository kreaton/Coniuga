namespace Coniuga.DataExport;

public static class Schema
{
    public const string Sql = """
        PRAGMA page_size = 4096;
        PRAGMA journal_mode = DELETE;

        CREATE TABLE meta (
            key   TEXT PRIMARY KEY,
            value TEXT
        ) WITHOUT ROWID;

        -- 13 source groups minus "auxiliaryverb" (that one lives in verb.auxiliary).
        -- id = source group_sort, so ORDER BY id gives the Wiktionary table order.
        CREATE TABLE tense (
            id      INTEGER PRIMARY KEY,
            code    TEXT NOT NULL UNIQUE,   -- e.g. 'indicative/pasthistoric'
            mood    TEXT NOT NULL,          -- infinitive | gerund | participle | indicative | conditional | subjunctive | imperative
            name_it TEXT NOT NULL,
            name_en TEXT NOT NULL,
            finite  INTEGER NOT NULL        -- 1 = has six persons
        );

        CREATE TABLE person (
            id      INTEGER PRIMARY KEY,    -- 0 = non-finite, 1..6 = s1 s2 s3 p1 p2 p3
            code    TEXT NOT NULL,
            pronoun TEXT NOT NULL
        );

        CREATE TABLE verb (
            id                INTEGER PRIMARY KEY,
            infinitive        TEXT NOT NULL UNIQUE COLLATE NOCASE,
            headword          TEXT,              -- source "description" when it adds labels: 'abbattere (transitive)'
            conjugation_class TEXT,              -- are | ere | ire | ire-isc | ire-mixed | other; NULL = no table
            reflexive         INTEGER NOT NULL,  -- 1 for -arsi/-ersi/-irsi
            auxiliary         TEXT,              -- avere | essere | avere|essere | NULL
            auxiliary_raw     TEXT,              -- source text when it says more ('avere when transitive, ...')
            has_conjugation   INTEGER NOT NULL,  -- 0 for apocopic/alternative-form entries
            is_irregular      INTEGER,           -- 1 if any primary form deviates from the regular model; NULL = not modelled
            irregular_forms   INTEGER,           -- how many primary forms deviate
            base_id           INTEGER REFERENCES verb(id),  -- lavarsi -> lavare
            lemma_id          INTEGER REFERENCES verb(id),  -- 'Apocopic form of abbandonare' -> abbandonare
            etymology         TEXT,
            page_id           INTEGER,
            url               TEXT
        );

        -- Every form is stored in full (that is how the source has it). A cell with several
        -- variants ("abbatté, abbattette") becomes several rows; variant 0 is the primary one.
        CREATE TABLE form (
            verb_id   INTEGER NOT NULL REFERENCES verb(id),
            tense_id  INTEGER NOT NULL REFERENCES tense(id),
            person    INTEGER NOT NULL REFERENCES person(id),
            variant   INTEGER NOT NULL,
            value     TEXT NOT NULL,
            note      TEXT,              -- 'archaic', 'truncated apocopic form', ...
            negative  INTEGER NOT NULL,  -- 1 for negative imperative 'non parlare'
            irregular INTEGER,           -- 1 = differs from the generated regular form; NULL = not modelled
            PRIMARY KEY (verb_id, tense_id, person, variant)
        ) WITHOUT ROWID;

        CREATE TABLE definition    (verb_id INTEGER NOT NULL, seq INTEGER NOT NULL, text TEXT NOT NULL, PRIMARY KEY (verb_id, seq)) WITHOUT ROWID;
        CREATE TABLE pronunciation (verb_id INTEGER NOT NULL, seq INTEGER NOT NULL, text TEXT NOT NULL, PRIMARY KEY (verb_id, seq)) WITHOUT ROWID;
        CREATE TABLE synonym       (verb_id INTEGER NOT NULL, seq INTEGER NOT NULL, text TEXT NOT NULL, PRIMARY KEY (verb_id, seq)) WITHOUT ROWID;
        CREATE TABLE related       (verb_id INTEGER NOT NULL, seq INTEGER NOT NULL, text TEXT NOT NULL, PRIMARY KEY (verb_id, seq)) WITHOUT ROWID;
        """;
}
