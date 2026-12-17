// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds random real generation.</summary>
internal static class SqlRandom
{
    /// <summary>Binds a zero-argument random generator.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="count">Argument count.</param>
    /// <returns>Generator, or null for an invalid arity.</returns>
    internal static Func<T, object?>? Bind<T>(int count) => count == 0 ? static _ => new SqlSampleRandom(null).NextDouble() : null;
}
