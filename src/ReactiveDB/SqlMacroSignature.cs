// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One macro overload with an optional suffix of default expressions.</summary>
/// <param name="Parameters">Ordered names.</param>
/// <param name="Defaults">Defaults for the final parameters.</param>
/// <param name="Table">Whether this signature returns rows.</param>
/// <param name="Body">SQL body.</param>
internal sealed record SqlMacroSignature(string[] Parameters, string[] Defaults, bool Table, string Body)
{
    /// <summary>Gets the minimum number of arguments.</summary>
    internal int Required => Parameters.Length - Defaults.Length;
}
