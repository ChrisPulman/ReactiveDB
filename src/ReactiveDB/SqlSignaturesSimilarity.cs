// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented edit, similarity and portable pathname signatures.</summary>
internal static class SqlSignaturesSimilarity
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogDouble = "DOUBLE";

    /// <summary>Registers supported arities without evaluating function expressions.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string text = "VARCHAR";
        const string first = "left:VARCHAR";
        const string second = "right:VARCHAR";
        const string path = "path:VARCHAR";
        const string separator = "separator:VARCHAR";
        const string filename = "parse_filename";
        const string similarity = "jaro_similarity jaro_winkler_similarity";
        registry.Scalar("levenshtein editdist3 damerau_levenshtein hamming mismatches", "BIGINT", first, second);
        registry.Scalar(similarity, CatalogDouble, first, second);
        registry.Scalar(similarity, CatalogDouble, first, second, "score_cutoff:DOUBLE");
        registry.Scalar("jaccard", CatalogDouble, first, second);
        registry.Scalar("parse_path", "VARCHAR[]", path);
        registry.Scalar("parse_path", "VARCHAR[]", path, separator);
        registry.Scalar("parse_dirname parse_dirpath", text, path);
        registry.Scalar("parse_dirname parse_dirpath", text, path, separator);
        registry.Scalar(filename, text, path);
        registry.Scalar(filename, text, path, separator);
        registry.Scalar(filename, text, path, "trim_extension:BOOLEAN");
        registry.Scalar(filename, text, path, "trim_extension:BOOLEAN", separator);
    }
}
