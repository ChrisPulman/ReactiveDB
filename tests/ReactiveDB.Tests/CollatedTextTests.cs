// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which text searches use a collation and which reject it.</summary>
public sealed class CollatedTextTests
{
    /// <summary>Patterns, prefixes, suffixes and substrings compare the characters of the collation, in every spelling.</summary>
    /// <param name="sql">Collated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT 'ABC' COLLATE nocase LIKE 'a%', 'ABC' LIKE 'a%' COLLATE nocase, 'ABC' LIKE 'a%'", "True, True, False")]
    [Arguments("SELECT 'ABC' COLLATE nocase NOT LIKE 'a_c', 'ABC' COLLATE binary LIKE 'a%'", "False, False")]
    [Arguments("SELECT 'a%c' COLLATE nocase LIKE 'A!%C' ESCAPE '!', 'abc' COLLATE nocase LIKE 'A!%C' ESCAPE '!'", "True, False")]
    [Arguments("SELECT 'a%c' COLLATE nocase LIKE 'AX%C' ESCAPE 'X', 'a!c' COLLATE nocase LIKE 'A!C', 'a_!' COLLATE nocase LIKE 'A#_!' ESCAPE '#'", "True, True, True")]
    [Arguments("SELECT 'é!b' COLLATE noaccent LIKE 'e!%', 'é' COLLATE noaccent LIKE '_', 'e' || chr(769) COLLATE nfc LIKE 'é'", "True, True, True")]
    [Arguments("SELECT 'É' COLLATE noaccent ILIKE 'e', 'É' ILIKE 'e'", "True, False")]
    [Arguments("SELECT like_escape('a%' COLLATE nocase, 'A#%', '#'), not_like_escape('a%', 'A#%' COLLATE nocase, '#')", "True, False")]
    [Arguments("SELECT ilike_escape('É' COLLATE noaccent, 'e', '#'), not_ilike_escape('É' COLLATE noaccent, 'e', '#')", "True, False")]
    [Arguments("SELECT 'A' COLLATE nocase LIKE NULL, NULL LIKE 'a' COLLATE nocase, contains(NULL, 'a' COLLATE nocase)", "NULL, NULL, NULL")]
    [Arguments("SELECT contains('xAbx' COLLATE nocase, 'aB'), contains('xAbx', 'aB' COLLATE nocase), contains('xAbx', 'aB')", "True, True, False")]
    [Arguments("SELECT starts_with('Abc' COLLATE nocase, 'aB'), prefix('é' COLLATE noaccent, 'e'), 'Abc' COLLATE nocase ^@ 'aB'", "True, True, True")]
    [Arguments("SELECT ends_with('aBC' COLLATE nocase, 'bc'), suffix('xé' COLLATE noaccent, 'e')", "True, True")]
    [Arguments("SELECT 'A' COLLATE nocase ~~ 'a', 'A' COLLATE nocase !~~ 'a', 'É' COLLATE noaccent ~~* 'e', 'É' COLLATE noaccent !~~* 'e'", "True, False, True, False")]
    [Arguments("SELECT x FROM (VALUES ('Ab'), ('b')) t(x) WHERE x COLLATE nocase LIKE 'a%'", "Ab")]
    [Arguments("SELECT (SELECT max('A' LIKE t.x) FROM (VALUES (1)) i(z)) FROM (SELECT 'a' COLLATE nocase AS x) t", "True")]
    [Arguments("SELECT (SELECT max(contains('A', t.x)) FROM (VALUES (1)) i(z)) FROM (VALUES ('a'), ('A')) t(x)", "False; True")]
    [Arguments("SELECT instr('a' COLLATE binary, 'a'), 'a' COLLATE binary GLOB 'a*', replace('a' COLLATE binary, 'a', 'b'), 'a' COLLATE binary ~ 'a'", "1, True, b, True")]
    [Arguments("SELECT hash('a' COLLATE nocase) = hash('A' COLLATE nocase), hash('a', 1) = hash('A', 1), hash(NULL COLLATE nocase) = hash(NULL)", "True, False, True")]
    [Arguments("SELECT create_sort_key('a' COLLATE nocase, 'ASC NULLS LAST') = create_sort_key('A' COLLATE nocase, 'ASC NULLS LAST')", "True")]
    [Arguments("SELECT create_sort_key('a' COLLATE nocase, 'ASC NULLS LAST') < create_sort_key('B' COLLATE nocase, 'ASC NULLS LAST')", "True")]
    [Arguments("SELECT create_sort_key('a' COLLATE binary, 'DESC NULLS LAST') = create_sort_key('a', 'DESC NULLS LAST')", "True")]
    [Arguments("SELECT lower('A' COLLATE nocase) = 'A', trim(' A ' COLLATE nocase) = 'a', concat('A' COLLATE nocase) = 'a', CAST('A' COLLATE nocase AS VARCHAR) = 'a'", "False, False, False, False")]
    [Arguments("SELECT 'abc' ^@ 'ab', 'abc' ^@ 'b', 'abc' ^@ '', NULL ^@ 'a'", "True, False, True, NULL")]
    [Arguments("SELECT 'abc' ~~ 'a%', 'abc' !~~ 'a%', 'abc' ~~* 'A%', 'abc' !~~* 'A%'", "True, False, True, False")]
    [Arguments("SELECT 'a%' ~~ 'a#%' ESCAPE '#'", "True")]
    [Arguments("SELECT 'abc' ~ 'ab.', 'abc' ~ 'ab', 'abc' !~ 'ab', 'abc' ~ NULL", "True, False, True, NULL")]
    [Arguments("SELECT ~~5, 5 - ~~5, 2 ^ ~~1, ~5", "5, 0, 2, -6")]
    [Arguments("SELECT NOT 'abc' ~~ 'a%', 'a' || 'b' ~~ 'ab' AND 'b' ^@ 'b'", "False, True")]
    [Arguments("SELECT x FROM (VALUES ('ab'), ('b')) t(x) WHERE x ^@ 'a' OR x !~ '[ab]+'", "ab")]
    [Arguments("SELECT list_filter(['ab', 'b'], x -> x ~ 'a.'), 2 ^ unnest([3])", "[ab], 8")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchesUseCollation(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>Operations without a collated meaning name the operation and the collation.</summary>
    /// <param name="call">Expression with a collated operand.</param>
    /// <param name="name">Operation named by the diagnostic.</param>
    /// <param name="collation">Collation named by the diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("'a' COLLATE nocase GLOB 'A'", "GLOB", "nocase")]
    [Arguments("'a' GLOB 'A' COLLATE noaccent", "GLOB", "noaccent")]
    [Arguments("'a' COLLATE nocase SIMILAR TO 'A'", "SIMILAR TO", "nocase")]
    [Arguments("'a' COLLATE nocase ~ 'A'", "~", "nocase")]
    [Arguments("'a' !~ 'A' COLLATE nfc", "~", "nfc")]
    [Arguments("'a' COLLATE sv LIKE 'A'", "LIKE", "sv")]
    [Arguments("'a' COLLATE sv ILIKE 'A'", "ILIKE", "sv")]
    [Arguments("like_escape('a' COLLATE sv, 'A', '#')", "LIKE_ESCAPE", "sv")]
    [Arguments("'a' LIKE 'a' ESCAPE '#' COLLATE nocase", "An escape character", "nocase")]
    [Arguments("contains('a' COLLATE sv, 'A')", "CONTAINS", "sv")]
    [Arguments("starts_with('a' COLLATE sv, 'A')", "STARTS_WITH", "sv")]
    [Arguments("ends_with('a', 'A' COLLATE sv)", "ENDS_WITH", "sv")]
    [Arguments("instr('a' COLLATE nocase, 'A')", "INSTR", "nocase")]
    [Arguments("strpos('a' COLLATE nocase, 'A')", "STRPOS", "nocase")]
    [Arguments("position('A' IN 'a' COLLATE nocase)", "POSITION", "nocase")]
    [Arguments("replace('a' COLLATE nocase, 'A', 'b')", "REPLACE", "nocase")]
    [Arguments("translate('a' COLLATE nocase, 'A', 'b')", "TRANSLATE", "nocase")]
    [Arguments("trim('a' COLLATE nocase, 'A')", "TRIM", "nocase")]
    [Arguments("ltrim('a', 'A' COLLATE nocase)", "LTRIM", "nocase")]
    [Arguments("string_split('a' COLLATE nocase, 'A')", "STRING_SPLIT", "nocase")]
    [Arguments("split_part('a' COLLATE nocase, 'A', 1)", "SPLIT_PART", "nocase")]
    [Arguments("string_split_regex('a' COLLATE nocase, 'A')", "STRING_SPLIT_REGEX", "nocase")]
    [Arguments("regexp_matches('a' COLLATE nocase, 'A')", "REGEXP_MATCHES", "nocase")]
    [Arguments("regexp_extract('a' COLLATE nocase, 'A')", "REGEXP_EXTRACT", "nocase")]
    [Arguments("regexp_replace('a' COLLATE nocase, 'A', 'b')", "REGEXP_REPLACE", "nocase")]
    [Arguments("levenshtein('a' COLLATE nocase, 'A')", "LEVENSHTEIN", "nocase")]
    [Arguments("jaccard('a' COLLATE nocase, 'A')", "JACCARD", "nocase")]
    [Arguments("jaro_similarity('a', 'A' COLLATE nocase)", "JARO_SIMILARITY", "nocase")]
    [Arguments("(SELECT max(instr('A', t.x)) FROM (VALUES (1)) i(z)) FROM (SELECT 'a' COLLATE nocase AS x) t", "INSTR", "nocase")]
    [Arguments("(SELECT max(contains('A', t.x)) FROM (VALUES (1)) i(z)) FROM (SELECT 'a' COLLATE sv AS x) t", "CONTAINS", "sv")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsUnsupportedOperations(string call, string name, string collation) =>
        CollationAssertions.RejectAsync($"SELECT {call}", $"{name} does not support the {collation} collation. Use COLLATE binary to compare the original text.");

    /// <summary>Two explicit collations conflict in a search as in a comparison.</summary>
    /// <param name="call">Search with two collations.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("'a' COLLATE nocase LIKE 'a' COLLATE noaccent")]
    [Arguments("contains('a' COLLATE nocase, 'a' COLLATE noaccent)")]
    [Arguments("'a' COLLATE nocase ^@ 'a' COLLATE noaccent")]
    [Arguments("list_contains(['a' COLLATE nocase], 'a' COLLATE noaccent)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsConflicts(string call) => CollationAssertions.RejectAsync($"SELECT {call}", "Conflicting collations.");
}
