# Locale collations

A locale collation orders and compares text by the rules of one language. The rules are compiled into the library, so results do not depend on the operating system, the .NET globalization mode or the current culture.

```sql
SELECT name FROM people ORDER BY name COLLATE sv;
SELECT 'İ' COLLATE tr.nocase = 'i';
SELECT count(DISTINCT name COLLATE de.primary) FROM people;
```

## Syntax

`COLLATE <locale>[.<modifier>...]`. Names are not case sensitive.

| Locale | Order | Accepted aliases |
| --- | --- | --- |
| `root` | Root order | none |
| `en` | Root order | `en_us`, `en_gb`, `en_ca`, `en_au`, `en_ie`, `en_nz`, `en_za`, `en_in` |
| `de` | Root order | `de_de`, `de_at`, `de_ch`, `de_li`, `de_lu`, `de_be` |
| `fr` | Root order | `fr_fr`, `fr_be`, `fr_ch`, `fr_lu`, `fr_mc` |
| `it` | Root order | `it_it`, `it_ch`, `it_sm`, `it_va` |
| `nl` | Root order | `nl_nl`, `nl_be` |
| `pt` | Root order | `pt_pt`, `pt_br` |
| `es` | Tailored | `es_es`, `es_mx`, `es_ar`, `es_co`, `es_cl`, `es_pe`, `es_us` |
| `sv` | Tailored | `sv_se`, `sv_fi` |
| `da` | Tailored, capitals first, `aa` sorts as `å` | `da_dk`, `da_gl` |
| `nb` | Tailored, `aa` sorts as `å` | `nb_no` |
| `fi` | Tailored | `fi_fi` |
| `pl` | Tailored | `pl_pl` |
| `cs` | Tailored, `ch` sorts after `h` | `cs_cz` |
| `tr` | Tailored, dotted and dotless i are different letters | `tr_tr`, `tr_cy` |

Every other name fails with `Unsupported collation: ...`. `fr_CA` is rejected because its rules compare accents from the end of the text, which is not implemented.

| Modifier | Compares | Canonical name |
| --- | --- | --- |
| none or `tertiary` | letters, accents, case and variants | `sv` |
| `secondary` or `nocase` | letters and accents | `sv.secondary` |
| `noaccent` | letters, case and variants | `sv.noaccent` |
| `primary` or `nocase.noaccent` | letters | `sv.primary` |

A strength name cannot be combined with another modifier, and a modifier cannot be repeated. Different canonical names conflict in one comparison, even if their locales share the root order.

## Behavior

- Text is compared after canonical decomposition. Composed and decomposed spellings are equal at every strength.
- Spaces, punctuation and symbols are compared and sort before digits and letters. Control and format characters are ignored, so `'a'` and `'a'` followed by a zero character are equal.
- Case is part of the third level, together with variants such as full-width and circled forms. `nocase` ignores all of them.
- `noaccent` keeps third-level differences. Ligatures such as `æ` therefore stay different from `ae`; use `primary` to match them.
- An unpaired surrogate counts as U+FFFD, as in binary comparison.
- Equality, `IN`, `BETWEEN`, `DISTINCT`, grouping, joins, set operations, windows, sorting, `min`, `max`, `arg_min`, `arg_max`, `mode`, `list_contains`, `NULLIF`, simple `CASE`, `greatest` and `least` use the same weights.
- `= ALL`, `<> ANY` and range comparisons with `ANY` or `ALL` need the collation on the subquery column, as in `v > ALL (SELECT x COLLATE sv FROM t)`. Only a collation on the left side fails with an error.
- Histograms, pattern matching (`LIKE`, `GLOB`, `SIMILAR TO`) and text search (`contains`, `starts_with`, `ends_with`) reject a locale collation with an error. [Explicit text comparison policies](explicit-collate.md) lists every operation.

`icu_sort_key(text, name)` returns a binary key whose byte order matches the collation. Keys of locale collations start with the byte `2`; keys of the other collations start with `1`. Keys are not portable across data versions.

`LOAD icu` and `INSTALL icu` succeed and can be repeated. They add no functions. Locale collations and `icu_sort_key` also work without them, because stored definitions need them during recovery.

## Data

| Item | Value |
| --- | --- |
| Data version | `cldr-46` (Unicode collation algorithm 16.0.0) |
| Resource | `src/ReactiveDB/Generated/Collations.generated.bin`, 15,613 bytes |
| Root order | <https://github.com/unicode-org/cldr/blob/release-46/common/uca/allkeys_CLDR.txt> |
| Tailorings | `https://raw.githubusercontent.com/unicode-org/cldr/release-46/common/collation/<locale>.xml` |

Norwegian (`nb`) takes its rules from `no.xml`, its CLDR parent.

The embedded data covers Latin, Greek and Cyrillic, combining marks, punctuation, ASCII digits and their variants, currency signs, symbols and emoji. The exact ranges are in `scripts/CollationCompiler.cs`. All other characters get the implicit weights of the Unicode collation algorithm: they sort after the covered scripts, ideographs before other scripts, and by code point within each group. That order is stable but is not the usual order of those languages, and their digits do not sort with ASCII digits.

The persistent identity of a collation contains its locale, strength, normalization, case behavior and data version. Change `SqlCollation.LocaleDataVersion` with every change to the data or the algorithm, so that dependent orderings are rebuilt.

## Regenerate

Download `allkeys_CLDR.txt` and the XML files of `root`, `en`, `de`, `fr`, `it`, `nl`, `pt`, `es`, `sv`, `da`, `no`, `fi`, `pl`, `cs` and `tr` from the CLDR release. The generator does not use the network. It stops if a rule cannot be represented exactly.

```text
dotnet run --file scripts/GenerateCollationData.cs -- <allkeys_CLDR.txt> <folder of XML files>
```

Then update the header in `scripts/CollationCompiler.cs`, the version constant and the hash in `LocaleCollationAgreementTests`.

## Third-party notice

The embedded table is derived from Unicode CLDR data files under the Unicode License v3. The ReactiveDB package contains this notice as `THIRD-PARTY-NOTICES.txt`. `scripts/TestPackageConsumer.cs` checks it.

```text
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 2004-2024 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.

SPDX-License-Identifier: Unicode-3.0
```
