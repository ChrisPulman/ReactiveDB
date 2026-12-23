// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented text manipulation function signatures.</summary>
internal static class SqlSignaturesText
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogStringVarchar = "string:VARCHAR";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogVarchar = "VARCHAR";

    /// <summary>Adds text signatures to the native catalog.</summary>
    /// <param name="registry">Signature collector.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        Slice(registry);
        Transform(registry);
    }

    /// <summary>Adds slicing and ordinal position signatures.</summary>
    /// <param name="registry">Signature collector.</param>
    private static void Slice(SqlSignatureRegistry registry)
    {
        registry.Scalar("reverse", CatalogVarchar, CatalogStringVarchar);
        registry.Scalar("left right left_grapheme right_grapheme", CatalogVarchar, CatalogStringVarchar, "count:BIGINT");
        registry.Scalar("substr substring substr_grapheme substring_grapheme", CatalogVarchar, CatalogStringVarchar, "start:BIGINT");
        registry.Scalar("substr substring substr_grapheme substring_grapheme", CatalogVarchar, CatalogStringVarchar, "start:BIGINT", "length:BIGINT");
        registry.Scalar("instr strpos", "INTEGER", CatalogStringVarchar, "substring:VARCHAR");
        registry.Scalar("split_part", CatalogVarchar, CatalogStringVarchar, "delimiter:VARCHAR", "position:BIGINT");
    }

    /// <summary>Adds trimming, padding and Unicode transformation signatures.</summary>
    /// <param name="registry">Signature collector.</param>
    private static void Transform(SqlSignatureRegistry registry)
    {
        registry.Scalar("trim ltrim rtrim", CatalogVarchar, CatalogStringVarchar);
        registry.Scalar("trim ltrim rtrim", CatalogVarchar, CatalogStringVarchar, "characters:VARCHAR");
        registry.Scalar("lpad rpad", CatalogVarchar, CatalogStringVarchar, "length:BIGINT", "fill:VARCHAR");
        registry.Scalar("repeat", CatalogVarchar, CatalogStringVarchar, "count:BIGINT");
        registry.Scalar("translate", CatalogVarchar, CatalogStringVarchar, "source:VARCHAR", "target:VARCHAR");
        registry.Scalar("nfc_normalize strip_accents", CatalogVarchar, CatalogStringVarchar);
        registry.Scalar("ascii unicode ord length_grapheme", "INTEGER", CatalogStringVarchar);
        registry.Scalar("chr", CatalogVarchar, "code:INTEGER");
    }
}
