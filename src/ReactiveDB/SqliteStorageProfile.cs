// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB;

/// <summary>Profiles physical SQLite values for a lossless imported column declaration.</summary>
internal record struct SqliteStorageProfile
{
    /// <summary>Observed physical storage family.</summary>
    private Storage _storage;

    /// <summary>Whether an observed integer cannot be represented exactly as a double.</summary>
    private bool _inexactInteger;

    /// <summary>Physical families accepted by an imported column.</summary>
    private enum Storage
    {
        /// <summary>No nonnull values observed.</summary>
        None = 0,

        /// <summary>Signed integer values.</summary>
        Integer = 1,

        /// <summary>Real values, possibly mixed with exactly representable integers.</summary>
        Real = 2,

        /// <summary>Text values.</summary>
        Text = 3,

        /// <summary>Binary values.</summary>
        Blob = 4,
    }

    /// <summary>Observes one physical value and rejects incompatible storage families.</summary>
    /// <param name="value">SQLite storage value, or null.</param>
    /// <exception cref="InvalidDataException">Storage is unsupported or cannot share a lossless declaration.</exception>
    internal void Observe(object? value)
    {
        if (value is null)
        {
            return;
        }

        var storage = Classify(value);
        if (value is long integer)
        {
            _inexactInteger |= (Int128)(double)integer != integer;
        }

        if (_storage == Storage.None || _storage == storage)
        {
            _storage = storage;
            return;
        }

        if ((_storage is Storage.Integer or Storage.Real) && (storage is Storage.Integer or Storage.Real) && !_inexactInteger)
        {
            _storage = Storage.Real;
            return;
        }

        throw new InvalidDataException("SQLite physical storage values cannot share a lossless column declaration.");
    }

    /// <summary>Returns the observed declaration, using affinity only for an entirely null column.</summary>
    /// <param name="affinity">Declared source affinity.</param>
    /// <returns>A lossless imported scalar declaration.</returns>
    internal readonly string Declaration(SqliteAffinity affinity) => _storage switch
    {
        Storage.Integer => "BIGINT",
        Storage.Real => "DOUBLE",
        Storage.Text => "VARCHAR",
        Storage.Blob => "BLOB",
        _ => affinity switch
        {
            SqliteAffinity.Integer => "BIGINT",
            SqliteAffinity.Numeric or SqliteAffinity.Real => "DOUBLE",
            SqliteAffinity.Text => "VARCHAR",
            _ => "BLOB"
        }
    };

    /// <summary>Identifies the materialized SQLite storage class.</summary>
    /// <param name="value">Non-null logical field.</param>
    /// <returns>Profile family.</returns>
    /// <exception cref="InvalidDataException">The field has an unknown storage class.</exception>
    private static Storage Classify(object value) => value switch
    {
        long => Storage.Integer,
        double => Storage.Real,
        string => Storage.Text,
        byte[] => Storage.Blob,
        _ => throw new InvalidDataException("Unsupported SQLite physical storage value.")
    };
}
