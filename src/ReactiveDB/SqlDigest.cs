// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Maps SQL observations to centroid coordinates and restores their result type.</summary>
internal sealed class SqlDigest : IQuantileInput
{
    /// <summary>Canonical aggregate spelling.</summary>
    internal const string Name = "APPROX_QUANTILE";

    /// <summary>Bounded distribution of finite input values.</summary>
    private readonly QuantileDigest _digest = new();

    /// <summary>Representative value of the common SQL type.</summary>
    private object? _sample;

    /// <summary>Gets a value indicating whether any finite observation was accepted.</summary>
    internal bool HasValues => _sample is not null;

    /// <inheritdoc/>
    public object At(decimal index)
    {
        var value = _digest.Quantile((double)index);
        var rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return _sample switch
        {
            DateOnly => DateOnly.FromDayNumber((int)rounded),
            DateTime stamp => new DateTime(Math.Min((long)rounded, DateTime.MaxValue.Ticks), stamp.Kind),
            TimeOnly => new TimeOnly(Math.Min((long)rounded, TimeOnly.MaxValue.Ticks)),
            decimal => decimal.CreateSaturating(value),
            double => value,
            float => (float)value,
            Int128 => Int128.CreateSaturating(rounded),
            long => long.CreateSaturating(rounded),
            ulong => ulong.CreateSaturating(rounded),
            uint => uint.CreateSaturating(rounded),
            _ => Narrow(rounded, _sample!),
        };
    }

    /// <summary>Accepts numeric and temporal observations.</summary>
    /// <param name="value">Non-null SQL input.</param>
    /// <exception cref="FormatException">Unsupported observation.</exception>
    internal void Add(object value)
    {
        var coordinate = value switch
        {
            DateOnly date => date.DayNumber,
            DateTime stamp => stamp.Ticks,
            TimeOnly time => time.Ticks,
            _ when SqlComparison.IsNumber(value) => SqlWideMath.ToDouble(value),
            _ => throw new FormatException("Approximate quantiles require numeric or temporal values."),
        };

        if (!double.IsFinite(coordinate))
        {
            return;
        }

        var prior = _sample?.GetType();
        if (SqlInferredType.CommonType(prior, value.GetType()) != prior)
        {
            _sample = value;
        }

        _digest.Add(coordinate);
    }

    /// <summary>Restores integral coordinates up to signed 32 bits.</summary>
    /// <param name="rounded">Rounded coordinate.</param>
    /// <param name="sample">Representative of the common type.</param>
    /// <returns>Typed result.</returns>
    private static object Narrow(double rounded, object sample) => sample switch
    {
        byte => (object)byte.CreateSaturating(rounded),
        sbyte => sbyte.CreateSaturating(rounded),
        short => short.CreateSaturating(rounded),
        ushort => ushort.CreateSaturating(rounded),
        _ => int.CreateSaturating(rounded),
    };
}
