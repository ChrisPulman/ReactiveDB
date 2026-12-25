// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Column type names used when a dialect creates a table.</summary>
/// <param name="Boolean">True or false.</param>
/// <param name="Integer">32-bit integer.</param>
/// <param name="Long">64-bit integer.</param>
/// <param name="Double">Binary floating point.</param>
/// <param name="Decimal">Exact number.</param>
/// <param name="Text">Unbounded text.</param>
/// <param name="Binary">Unbounded bytes.</param>
/// <param name="Identifier">UUID.</param>
/// <param name="Date">Calendar date.</param>
/// <param name="Time">Time of day.</param>
/// <param name="Timestamp">Date and time.</param>
/// <param name="Instant">Date and time with an offset.</param>
internal sealed record SqlTypeNames(
    string Boolean,
    string Integer,
    string Long,
    string Double,
    string Decimal,
    string Text,
    string Binary,
    string Identifier,
    string Date,
    string Time,
    string Timestamp,
    string Instant)
{
    /// <summary>Selects a name for a portable CLR type.</summary>
    /// <param name="type">Type produced by <see cref="RowShape"/>.</param>
    /// <returns>The declared SQL type.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string For(Type type) => Names().GetValueOrDefault(type, Text);

    /// <summary>Maps portable types to names.</summary>
    /// <returns>The mapping.</returns>
    private Dictionary<Type, string> Names() => new()
    {
        [typeof(bool)] = Boolean,
        [typeof(int)] = Integer,
        [typeof(long)] = Long,
        [typeof(double)] = Double,
        [typeof(decimal)] = Decimal,
        [typeof(byte[])] = Binary,
        [typeof(Guid)] = Identifier,
        [typeof(DateOnly)] = Date,
        [typeof(TimeOnly)] = Time,
        [typeof(DateTime)] = Timestamp,
        [typeof(DateTimeOffset)] = Instant,
    };
}
