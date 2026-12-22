// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies the current element when its input declaration is bound later.</summary>
internal static class SqlLambdaItemReader
{
    /// <summary>Shared stateless element reader.</summary>
    internal static readonly Func<SqlLambda, object?> Reader = Read;

    /// <summary>Reads the current element.</summary>
    /// <param name="frame">Current lambda invocation.</param>
    /// <returns>Element value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Read(SqlLambda frame) => frame.Item;
}
