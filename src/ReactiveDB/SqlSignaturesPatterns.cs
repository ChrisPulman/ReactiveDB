// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers signatures for scalar pattern matching functions.</summary>
internal static class SqlSignaturesPatterns
{
    /// <summary>Text input parameter.</summary>
    private const string Input = "string:VARCHAR";

    /// <summary>Pattern parameter.</summary>
    private const string Pattern = "pattern:VARCHAR";

    /// <summary>Pattern options parameter.</summary>
    private const string Options = "options:VARCHAR";

    /// <summary>Capture group parameter.</summary>
    private const string Group = "group:INTEGER";

    /// <summary>Character result declaration.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Boolean result declaration.</summary>
    private const string Boolean = "BOOLEAN";

    /// <summary>Text list result declaration.</summary>
    private const string TextList = "VARCHAR[]";

    /// <summary>Replacement text parameter.</summary>
    private const string Replacement = "replacement:VARCHAR";

    /// <summary>Regular expression predicate names.</summary>
    private const string Predicates = "regexp_matches regexp_full_match";

    /// <summary>Regular expression split names.</summary>
    private const string Split = "string_split_regex str_split_regex regexp_split_to_array";

    /// <summary>Scalar capture extraction name.</summary>
    private const string Extract = "regexp_extract";

    /// <summary>Repeated capture extraction name.</summary>
    private const string ExtractAll = "regexp_extract_all";

    /// <summary>Replacement function name.</summary>
    private const string Replace = "regexp_replace";

    /// <summary>Registers supported pattern signatures.</summary>
    /// <param name="registry">Target registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Scalar("like_escape not_like_escape ilike_escape not_ilike_escape", Boolean, Input, Pattern, "escape:VARCHAR");
        registry.Scalar(Predicates, Boolean, Input, Pattern);
        registry.Scalar(Predicates, Boolean, Input, Pattern, Options);
        registry.Scalar(Extract, Text, Input, Pattern);
        registry.Scalar(Extract, Text, Input, Pattern, Group);
        registry.Scalar(Extract, Text, Input, Pattern, Group, Options);
        registry.Scalar(ExtractAll, TextList, Input, Pattern);
        registry.Scalar(ExtractAll, TextList, Input, Pattern, Group);
        registry.Scalar(ExtractAll, TextList, Input, Pattern, Group, Options);
        registry.Scalar(Replace, Text, Input, Pattern, Replacement);
        registry.Scalar(Replace, Text, Input, Pattern, Replacement, Options);
        registry.Scalar(Split, TextList, Input, Pattern);
        registry.Scalar(Split, TextList, Input, Pattern, Options);
        registry.Scalar("regexp_escape", Text, Input);
    }
}
