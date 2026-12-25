// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>Encodes the values of one type.</summary>
/// <param name="Type">Exact type of the values.</param>
/// <param name="Write">Writes a value.</param>
/// <param name="Read">Reads a value.</param>
internal sealed record CellFormat(Type Type, Action<CellWriter, object> Write, CellRead Read)
{
    /// <summary>Creates the encoding of a type.</summary>
    /// <typeparam name="T">Exact type.</typeparam>
    /// <param name="write">Writes a value.</param>
    /// <param name="read">Reads a value.</param>
    /// <returns>The encoding.</returns>
    internal static CellFormat For<T>(Action<CellWriter, T> write, CellRead read) => new(typeof(T), (writer, value) => write(writer, (T)value), read);
}
