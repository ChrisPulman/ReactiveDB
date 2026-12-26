// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers analytic functions that require a window.</summary>
internal static class SqlSignaturesWindows
{
    /// <summary>Catalog declaration for <c>value:ANY</c>.</summary>
    private const string AnyValue = "value:ANY";

    /// <summary>Catalog declaration for <c>ANY</c>.</summary>
    private const string Any = "ANY";

    /// <summary>Adds ranking, navigation and interpolation signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        registry.Window("row_number rank dense_rank rank_dense", "BIGINT");
        registry.Window("percent_rank cume_dist", "DOUBLE");
        registry.Window("ntile", "BIGINT", "buckets:BIGINT");
        registry.Window("first_value last_value fill lag lead", Any, AnyValue);
        registry.Window("nth_value", Any, AnyValue, "position:BIGINT");
        registry.Window("lag lead", Any, AnyValue, "offset:BIGINT");
        registry.Window("lag lead", Any, AnyValue, "offset:BIGINT", "default:ANY");
    }
}
