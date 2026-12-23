// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers signatures for implemented bit operations.</summary>
internal static class SqlSignaturesBits
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogBitCount = "bit_count";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogInteger = "INTEGER";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogSmallint = "SMALLINT";

    /// <summary>Polymorphic value parameter.</summary>
    private const string Value = "value:ANY";

    /// <summary>Integer position parameter.</summary>
    private const string Position = "position:INTEGER";

    /// <summary>Registers bit scalar and aggregate signatures.</summary>
    /// <param name="registry">Native signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        foreach (var type in new[] { "TINYINT", CatalogSmallint, CatalogInteger, "BIGINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT" })
        {
            registry.Scalar(CatalogBitCount, "TINYINT", $"value:{type}");
        }

        registry.Scalar(CatalogBitCount, CatalogSmallint, "value:HUGEINT");
        registry.Scalar(CatalogBitCount, CatalogSmallint, "value:UHUGEINT");
        registry.Scalar(CatalogBitCount, CatalogInteger, "value:BIGNUM");
        registry.Scalar(CatalogBitCount, "BIGINT", "value:BIT");
        registry.Scalar("xor", "ANY", "left:ANY", "right:ANY");
        registry.Scalar("bitstring", "BIT", Value, "length:INTEGER");
        registry.Scalar("bit_position", CatalogInteger, "needle:ANY", "haystack:ANY");
        registry.Scalar("get_bit", CatalogInteger, Value, Position);
        registry.Scalar("set_bit", "BIT", Value, Position, "bit:INTEGER");
        registry.Aggregate("bit_and bit_or bit_xor", "ANY", Value);
        registry.Aggregate("bitstring_agg", "BIT", "value:BIGINT");
        registry.Aggregate("bitstring_agg", "BIT", "value:BIGINT", "minimum:BIGINT", "maximum:BIGINT");
    }
}
