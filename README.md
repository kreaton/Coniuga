# Coniuga

[![Live app](https://img.shields.io/badge/live%20app-open-2ea44f)](https://kreaton.github.io/Coniuga/)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![Data: CC BY-SA 4.0](https://img.shields.io/badge/data-CC%20BY--SA%204.0-lightgrey)](#license--authorship)
![Blazor WebAssembly](https://img.shields.io/badge/Blazor-WebAssembly-lightgrey)
![.NET 11](https://img.shields.io/badge/.NET-11-lightgrey)
![SQLite](https://img.shields.io/badge/SQLite-in%20the%20browser-lightgrey)
![Installable web app](https://img.shields.io/badge/PWA-installable-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/Coniuga?style=flat&logo=github&color=yellow)](https://github.com/kreaton/Coniuga/stargazers)

⭐ If Coniuga helps you with your Italian, [star it on GitHub](https://github.com/kreaton/Coniuga). It's free, it's made by one developer, and stars are how other people find it. I'd also be grateful if you [buy me a coffee ☕](https://www.buymeacoffee.com/phejndorf) to show your appreciation.

![Coniuga: every Italian verb, every tense, with the irregular forms in red](images/banner.png)

**Conjugation tables for 13,000 Italian verbs, with the irregular forms in red and every tense explained.**

**Open it: <https://kreaton.github.io/Coniuga/>**

Type a verb and you get its full table: all moods and tenses, the compound tenses with the right
auxiliary, the infinitive, gerund and participles, definitions and pronunciation. Every form that
doesn't follow the regular pattern of its conjugation is shown in red, so *vado, vai, va … vanno* stands
out from *andiamo, andate*.

- **Search by infinitive or by any form.** Typing *vado*, *presi* or *fossero* finds *andare*,
  *prendere* and *essere*, and says which tense and person the form is.
- **Every tense, compound ones included.** *Avere* or *essere* is chosen per verb, the past participle
  agrees (*sono andato/a*, *siamo andati/e*) and reflexive verbs get their pronouns (*mi sono lavato/a*).
- **Irregular forms in red.** Each verb is compared with the regular model of its class, so you
  see exactly which forms you have to learn by heart. The badge counts them.
- **The tenses explained.** The [tense guide](https://kreaton.github.io/Coniuga/guide) says in plain
  English what each mood and tense is used for, how the regular forms are built (with endings for
  *parlare*, *credere* and *dormire*) and gives example sentences. Every table on a verb page links to
  its section.
- **Variants.** Where Italian has two forms, both are shown (*credei / credetti*). Forms Wiktionary
  marks as archaic or literary only appear when you tick a checkbox, and the compound tenses can be
  hidden if you only want the simple ones.
- **Nothing to install.** It's a static web app: the whole database is downloaded once (6.4 MB) and
  queried in the browser with SQLite compiled to WebAssembly. It can be installed as an app on
  Windows, Android and iOS.

## The data

The verbs come from [Wiktionary](https://en.wiktionary.org/), as extracted by
[kaikki.org](https://kaikki.org/) (wiktextract) and turned into SQLite by KaikkiVerbs, a separate tool
that builds the same kind of database for Italian, Spanish, Portuguese, French and German. The app
ships that database as it is (`src/Coniuga/wwwroot/data/verbs.sqlite.gz`, a copy of KaikkiVerbs'
`verbs-it.sqlite.gz`).

What the source has, and what it lacks:

- **Simple tenses only.** Infinitive, gerund, the two participles, the seven simple tenses × six
  persons, the imperative and the negative imperative, plus the auxiliary. The compound tenses
  (*passato prossimo*, *trapassato*, *futuro anteriore*, …) are not there; the app builds them from
  the auxiliary and the past participle.
- **Every form in full.** Regular and irregular forms are stored the same way, with no flag saying
  which is which. Coniuga works that out itself (below).
- **13,061 full tables and 342 alternative forms.** The alternative forms (*mirar*, apocopic form of
  *mirare*) link to the main verb.
- **A cell can hold several forms**, sometimes with a note: *abbatté, abbattette*, or *vo* (archaic).

### What Coniuga adds for Italian

KaikkiVerbs stores what Wiktionary has, in a layout shared by all its languages. `VerbDatabase` reads
it and adds the Italian-specific parts the app needs:

- the app's tense ids, and the negative imperative as *non parlare* (KaikkiVerbs stores the bare
  *parlare* as a tense of its own);
- the plain past participle of reflexive verbs: Wiktionary gives only *lavatosi*, the compound tenses
  need *lavato* (*mi sono lavato*);
- reflexive verbs (*-rsi*) and their base verb, *lavarsi → lavare*, *porsi → porre*;
- the regular/irregular marking, worked out per verb when it is first shown.

### Regular or irregular?

`RegularConjugator` generates the textbook paradigm for each conjugation class (*-are*, *-ere*,
*-ire*, *-ire* with *-isc-*, and the mixed *-ire* verbs that take both), including the regular
spelling rules: *cercare → cerchi, cercherò*; *mangiare → mangi, mangerò*; *studiare → studi* but
*inviare → invii*; reflexive pronouns and enclitics (*lavarsi → lavati!*). Every primary form from
Wiktionary is compared with the generated one; where they differ, the form is marked irregular.

| Class | Verbs | Irregular verbs |
|-------|------:|----------------:|
| -are | 10,302 | 119 |
| -ere | 1,305 | 1,157 |
| -ire | 179 | 116 |
| -ire (-isc-) | 1,009 | 30 |
| -ire (both) | 44 | 2 |

That most *-ere* verbs come out irregular is real: their *passato remoto* and past participle
(*prendere → presi, preso*) usually are. A verb in an otherwise regular class with 40 or more
"irregular" forms almost always means a broken Wiktionary table, and the verb page says so.

### The database

The KaikkiVerbs schema:

| Table | Holds |
|-------|-------|
| `verb` | infinitive, conjugation class, reflexive, auxiliary, alternative-form link (`lemma_id`), etymology, Wiktionary URL |
| `form` | one row per form: verb, tense, person, variant, value, note |
| `tense`, `person` | the tenses (Italian and English names) and persons |
| `definition`, `example`, `pronunciation` | senses with their usage labels, example sentences, IPA |
| `meta` | source, date and licence |

It has 742,924 forms and comes to 21 MB, or 6.4 MB gzipped. The app inflates it into the in-memory
file system of the WebAssembly runtime and opens it read-only with `Microsoft.Data.Sqlite`. There is
no index on the form values: a full scan for the reverse lookup is fast enough.

To update the data, rebuild it with KaikkiVerbs (`download it`, then `build it`) and copy
`data/it/verbs-it.sqlite.gz` over `src/Coniuga/wwwroot/data/verbs.sqlite.gz`.

Compared with the 2021 data the app used before, 98.7% of the shared cells have the same main form,
and 98.5% of the verbs keep their regular/irregular flag. The differences are Wiktionary edits since
then. Headwords with labels (*abbattere (transitive)*), the free-text auxiliary notes and the synonyms
are not in the new data, so the verb page no longer shows them.

## Run

```powershell
dotnet workload install wasm-tools
dotnet run --project src/Coniuga
```

The app then runs at http://localhost:5038. The `wasm-tools` workload is needed because the native
SQLite library is linked into the WebAssembly runtime (`WasmBuildNative`).

## Icons

The app icon (iOS home screen, Windows/Android install via the web app manifest, and the browser
favicon) is drawn by a script into `src/Coniuga/wwwroot/icons` and `wwwroot/favicon.ico`:

```powershell
powershell -File tools\make-icons.ps1
```

The README banner (`images/banner.png`) is `tools/banner.html` rendered by headless Edge, using the
app's own stylesheet:

```powershell
powershell -File tools\make-banner.ps1
```

## Version

`Directory.Build.props` sets the version: Major.Minor by hand, and the patch is the GitHub Actions
run number (0 for local builds). The footer shows the version, build time and git commit.

## Deploy

`.github/workflows/deploy.yml` publishes to [GitHub Pages](https://kreaton.github.io/Coniuga/) on every
push to `main` (or manually from the Actions tab).

The app has real routes (`/verb/andare`, `/guide`), so the `<base href>` can't be relative: the
workflow sets it to `/Coniuga/` and copies `index.html` to `404.html`, so that deep links and reloads
work on GitHub Pages.

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/Coniuga/blob/changelog/CHANGELOG.md) for what changed in each deployed version. It is rebuilt from the commit history after every deploy (`.github/workflows/changelog.yml`).

## License & Authorship

The code in this repository is distributed under the terms of the [MIT License](LICENSE).

The verb data (`src/Coniuga/wwwroot/data/verbs.sqlite.gz`) comes from
[Wiktionary](https://en.wiktionary.org/), via [kaikki.org](https://kaikki.org/), and is licensed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), not MIT. If you reuse
it, credit Wiktionary and share it under the same licence. The compound tenses and the
regular/irregular marking are derived by Coniuga.

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

Coniuga is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Microsoft, the Wikimedia Foundation or any other rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library, data source and online service the project uses, with version, licence, source and whether it was modified. It also records where the icons and images came from and how they are licensed.
<!-- notices:end -->
