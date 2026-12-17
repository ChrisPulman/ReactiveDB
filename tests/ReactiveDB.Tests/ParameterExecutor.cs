// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Runs a test callback while a parameterized write scope is active.</summary>
/// <param name="execute">Test callback.</param>
internal sealed class ParameterExecutor(Func<ValueTask<long>> execute) : ISqlExecutor
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken) => execute();
}
