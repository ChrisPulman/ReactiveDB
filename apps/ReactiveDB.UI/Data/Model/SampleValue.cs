// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Fits generated values into the types of columns.</summary>
internal static class SampleValue
{
    /// <summary>Digits after the decimal point when a type does not limit them.</summary>
    private const int UsualScale = 2;

    /// <summary>Most digits after the decimal point.</summary>
    private const int LargestScale = 15;

    /// <summary>Types of the generated values. Other columns get text.</summary>
    private static readonly FrozenDictionary<TypeFamily, Type> Types = new Dictionary<TypeFamily, Type>
    {
        [TypeFamily.Integer] = typeof(long),
        [TypeFamily.Decimal] = typeof(decimal),
        [TypeFamily.Real] = typeof(double),
        [TypeFamily.Boolean] = typeof(bool),
        [TypeFamily.Date] = typeof(DateOnly),
        [TypeFamily.Time] = typeof(TimeOnly),
        [TypeFamily.Timestamp] = typeof(DateTime),
        [TypeFamily.Instant] = typeof(DateTimeOffset),
        [TypeFamily.Binary] = typeof(byte[]),
        [TypeFamily.Identifier] = typeof(Guid),
    }.ToFrozenDictionary();

    /// <summary>Finds the type of the generated values.</summary>
    /// <param name="shape">Values that the column holds.</param>
    /// <returns>The type that <see cref="Fit"/> returns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Type TypeOf(TypeShape shape) => Types.GetValueOrDefault(shape.Family, typeof(string));

    /// <summary>Reports whether a type can hold the values of a generator.</summary>
    /// <param name="shape">Values that the column holds.</param>
    /// <param name="kind">Generator.</param>
    /// <returns>Whether the values fit in most cases.</returns>
    internal static bool Accepts(TypeShape shape, SampleKind kind) => shape.Family switch
    {
        TypeFamily.Text => kind is not SampleKind.Boolean,
        TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Real => kind is SampleKind.Sequence or SampleKind.Number,
        TypeFamily.Boolean => kind is SampleKind.Boolean,
        TypeFamily.Date or TypeFamily.Timestamp or TypeFamily.Instant => kind is SampleKind.Date,
        TypeFamily.Time => kind is SampleKind.Time,
        TypeFamily.Binary or TypeFamily.Identifier => kind is SampleKind.Identifier,
        _ => false,
    };

    /// <summary>Converts a generated value.</summary>
    /// <param name="column">Column for the message.</param>
    /// <param name="shape">Values that the column holds.</param>
    /// <param name="value">Generated number, date, text or identifier.</param>
    /// <returns>The value with the type of the column.</returns>
    /// <exception cref="InputException">The column cannot hold the value.</exception>
    internal static object Fit(string column, TypeShape shape, object value)
    {
        try
        {
            return shape.Family switch
            {
                TypeFamily.Integer => Convert.ToInt64(Number(value), CultureInfo.InvariantCulture),
                TypeFamily.Decimal => decimal.Round(Number(value), Math.Clamp(shape.Scale > LargestScale ? UsualScale : shape.Scale, 0, LargestScale)),
                TypeFamily.Real => Convert.ToDouble(Number(value), CultureInfo.InvariantCulture),
                TypeFamily.Boolean => value is bool ? value : bool.Parse(Text(value)),
                TypeFamily.Binary => value is Guid key ? key.ToByteArray() : System.Text.Encoding.UTF8.GetBytes(Text(value)),
                TypeFamily.Identifier => value is Guid ? value : Guid.Parse(Text(value)),
                TypeFamily.Date or TypeFamily.Time or TypeFamily.Timestamp or TypeFamily.Instant => Moment(shape.Family, value),
                _ => Text(value),
            };
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            throw new InputException($"{column}: its type cannot hold {Text(value)}. Choose another generator.");
        }
    }

    /// <summary>Converts a date or time.</summary>
    /// <param name="family">Kind of the column.</param>
    /// <param name="value">Generated value.</param>
    /// <returns>The date, time or both.</returns>
    private static object Moment(TypeFamily family, object value)
    {
        var moment = value as DateTime?;
        var text = Text(value);
        return family switch
        {
            TypeFamily.Date => moment is { } day ? DateOnly.FromDateTime(day) : DateOnly.Parse(text, CultureInfo.InvariantCulture),
            TypeFamily.Time => moment is { } time ? TimeOnly.FromDateTime(time) : TimeOnly.Parse(text, CultureInfo.InvariantCulture),
            TypeFamily.Instant => new DateTimeOffset(moment ?? DateTime.Parse(text, CultureInfo.InvariantCulture), TimeSpan.Zero),
            _ => moment ?? DateTime.Parse(text, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Reads a number.</summary>
    /// <param name="value">Generated value.</param>
    /// <returns>The number.</returns>
    private static decimal Number(object value) => value switch
    {
        decimal number => number,
        bool flag => flag ? 1 : 0,
        _ => decimal.Parse(Text(value), NumberStyles.Float, CultureInfo.InvariantCulture),
    };

    /// <summary>Writes a value.</summary>
    /// <param name="value">Generated value.</param>
    /// <returns>Text.</returns>
    private static string Text(object value) => value switch
    {
        DateTime { TimeOfDay.Ticks: 0 } day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
