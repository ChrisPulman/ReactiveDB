// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>A buffered merging t-digest with bounded storage and an arcsine scale.</summary>
internal sealed class QuantileDigest
{
    /// <summary>Scale resolution controlling centroid precision.</summary>
    private const int Compression = 200;

    /// <summary>Maximum buffered centroid storage.</summary>
    private const int Capacity = 2048;

    /// <summary>Initial slots for small groups.</summary>
    private const int InitialCapacity = 16;

    /// <summary>Resize multiplier.</summary>
    private const int Growth = 2;

    /// <summary>Offset of an observation center.</summary>
    private const double Half = 0.5;

    /// <summary>Centroid means and buffered observations.</summary>
    private double[] _means = new double[InitialCapacity];

    /// <summary>Observation count per centroid.</summary>
    private double[] _weights = new double[InitialCapacity];

    /// <summary>Occupied slots.</summary>
    private int _used;

    /// <summary>Total mass.</summary>
    private double _count;

    /// <summary>Smallest observation.</summary>
    private double _minimum = double.PositiveInfinity;

    /// <summary>Largest observation.</summary>
    private double _maximum = double.NegativeInfinity;

    /// <summary>Whether newly added observations need compression.</summary>
    private bool _dirty;

    /// <summary>Adds a finite observation.</summary>
    /// <param name="value">The observation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Add(double value) => Add(value, 1);

    /// <summary>Combines weighted centroids while preserving exact extrema and the source state.</summary>
    /// <param name="other">Independent partition.</param>
    /// <exception cref="ArgumentException">The source and destination are the same digest.</exception>
    internal void Merge(QuantileDigest other)
    {
        if (ReferenceEquals(this, other))
        {
            throw new ArgumentException("A digest cannot merge itself.", nameof(other));
        }

        for (var i = 0; i < other._used; i++)
        {
            Add(other._means[i], other._weights[i]);
        }

        _minimum = Math.Min(_minimum, other._minimum);
        _maximum = Math.Max(_maximum, other._maximum);
    }

    /// <summary>Estimates a quantile from weighted centroid centers.</summary>
    /// <param name="fraction">A fraction between zero and one.</param>
    /// <returns>The estimated value, preserving the exact extrema.</returns>
    internal double Quantile(double fraction)
    {
        if (_dirty)
        {
            Compress();
        }

        var rank = Math.Clamp((fraction * _count) - Half, 0, _count - 1);
        var previousRank = 0.0;
        var previousValue = _minimum;
        var cumulative = 0.0;
        for (var i = 0; i < _used; i++)
        {
            var center = cumulative + ((_weights[i] - 1) * Half);
            if (rank <= center)
            {
                return center <= previousRank ? _means[i] : Interpolate(previousValue, _means[i], (rank - previousRank) / (center - previousRank));
            }

            previousRank = center;
            previousValue = _means[i];
            cumulative += _weights[i];
        }

        return Interpolate(previousValue, _maximum, (rank - previousRank) / (_count - 1 - previousRank));
    }

    /// <summary>Maps cumulative mass to the arcsine scale.</summary>
    /// <param name="fraction">Cumulative mass fraction.</param>
    /// <returns>Scaled rank.</returns>
    private static double Scale(double fraction) => Compression * Math.Asin((Math.Clamp(fraction, 0, 1) / Half) - 1) / Math.PI;

    /// <summary>Interpolates finite values without overflowing.</summary>
    /// <param name="left">Lower value.</param>
    /// <param name="right">Upper value.</param>
    /// <param name="fraction">Interpolation fraction.</param>
    /// <returns>Interpolated value.</returns>
    private static double Interpolate(double left, double right, double fraction)
    {
        if (fraction <= 0)
        {
            return left;
        }

        if (fraction >= 1)
        {
            return right;
        }

        // Opposite signs can overflow subtraction; same signs can overflow addition.
        return Math.Sign(left) != Math.Sign(right)
            ? (left * (1 - fraction)) + (right * fraction)
            : left + ((right - left) * fraction);
    }

    /// <summary>Buffers a weighted centroid using the same bounded storage as observations.</summary>
    /// <param name="value">Centroid mean.</param>
    /// <param name="weight">Centroid mass.</param>
    private void Add(double value, double weight)
    {
        if (_used == _means.Length)
        {
            if (_means.Length < Capacity)
            {
                Array.Resize(ref _means, _means.Length * Growth);
                Array.Resize(ref _weights, _weights.Length * Growth);
            }
            else
            {
                Compress();
            }
        }

        _means[_used] = value;
        _weights[_used] = weight;
        _used++;
        _count += weight;
        _minimum = Math.Min(_minimum, value);
        _maximum = Math.Max(_maximum, value);
        _dirty = true;
    }

    /// <summary>Sorts and merges buffered observations into bounded centroids.</summary>
    private void Compress()
    {
        Array.Sort(_means, _weights, 0, _used);
        var output = 0;
        var cumulative = 0.0;
        var limit = Limit(cumulative);
        for (var i = 1; i < _used; i++)
        {
            var combined = _weights[output] + _weights[i];
            if (cumulative + combined <= limit)
            {
                _means[output] = Interpolate(_means[output], _means[i], _weights[i] / combined);
                _weights[output] = combined;
            }
            else
            {
                cumulative += _weights[output];
                limit = Limit(cumulative);
                output++;
                _means[output] = _means[i];
                _weights[output] = _weights[i];
            }
        }

        _used = output + 1;
        _dirty = false;
    }

    /// <summary>Inverts the scale once per centroid to bound its cumulative mass.</summary>
    /// <param name="mass">Mass preceding the new centroid.</param>
    /// <returns>Largest cumulative mass within one scale unit.</returns>
    private double Limit(double mass)
    {
        var angle = (Scale(mass / _count) + 1) * Math.PI / Compression;
        return (Math.Sin(Math.Min(angle, Math.PI * Half)) + 1) * Half * _count;
    }
}
