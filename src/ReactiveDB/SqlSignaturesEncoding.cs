// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers native binary encoding and scalar digest signatures.</summary>
internal static class SqlSignaturesEncoding
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogValueBlob = "value:BLOB";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogValueVarchar = "value:VARCHAR";

    /// <summary>Text result type.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Binary result type.</summary>
    private const string Binary = "BLOB";

    /// <summary>Accepted digest input types.</summary>
    private static readonly string[] DigestInputs = [CatalogValueVarchar, CatalogValueBlob];

    /// <summary>Registers the supported signatures and aliases.</summary>
    /// <param name="registry">Native signature catalog.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        foreach (var input in DigestInputs)
        {
            registry.Scalar("sha256 sha1 md5", Text, input);
            registry.Scalar("md5_number", "UHUGEINT", input);
            registry.Scalar("md5_number_lower md5_number_upper", "UBIGINT", input);
        }

        registry.Add("hash", "scalar", "UBIGINT", ["value:ANY"], "ANY");
        registry.Scalar("hex to_hex bin to_binary", Text, "value:ANY");
        registry.Scalar("unhex from_hex unbin from_binary", Binary, CatalogValueVarchar);
        registry.Scalar("encode", Binary, CatalogValueVarchar);
        registry.Scalar("decode", Text, CatalogValueBlob);
        registry.Scalar("decode", Text, CatalogValueBlob, "errors:VARCHAR");
        registry.Scalar("base64 to_base64", Text, CatalogValueBlob);
        registry.Scalar("from_base64", Binary, CatalogValueVarchar);
        registry.Scalar("octet_length", "BIGINT", CatalogValueBlob);
    }
}
