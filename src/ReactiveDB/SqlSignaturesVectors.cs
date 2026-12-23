// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers implemented numeric vector metric signatures.</summary>
internal static class SqlSignaturesVectors
{
    /// <summary>Registers binary list and array metrics and the three-component cross product.</summary>
    /// <param name="registry">Native signature registry.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string first = "left:ANY";
        const string second = "right:ANY";
        registry.Scalar(
            "list_distance array_distance list_cosine_similarity array_cosine_similarity list_cosine_distance array_cosine_distance "
            + "list_inner_product array_inner_product list_dot_product array_dot_product "
            + "list_negative_inner_product array_negative_inner_product list_negative_dot_product array_negative_dot_product",
            "DOUBLE",
            first,
            second);
        registry.Scalar("array_cross_product", "DOUBLE[]", first, second);
    }
}
