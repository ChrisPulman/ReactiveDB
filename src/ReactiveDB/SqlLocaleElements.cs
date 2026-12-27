// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Growable collation elements of one string.</summary>
/// <param name="initial">Caller-owned storage used before renting.</param>
internal ref struct SqlLocaleElements(Span<uint> initial)
{
    /// <summary>Capacity multiplier when the storage is full.</summary>
    private const int GrowthFactor = 2;

    /// <summary>Current storage.</summary>
    private Span<uint> _storage = initial;

    /// <summary>Rented storage, or null while the initial storage suffices.</summary>
    private uint[]? _rented;

    /// <summary>Number of elements.</summary>
    private int _count;

    /// <summary>Gets the appended elements.</summary>
    internal readonly ReadOnlySpan<uint> Items => _storage[.._count];

    /// <summary>Appends elements.</summary>
    /// <param name="elements">Packed elements.</param>
    internal void Add(params ReadOnlySpan<uint> elements)
    {
        if (elements.Length > _storage.Length - _count)
        {
            Grow(elements.Length);
        }

        elements.CopyTo(_storage[_count..]);
        _count += elements.Length;
    }

    /// <summary>Returns rented storage.</summary>
    internal readonly void Release()
    {
        if (_rented is null)
        {
            return;
        }

        ArrayPool<uint>.Shared.Return(_rented);
    }

    /// <summary>Moves the elements to larger storage.</summary>
    /// <param name="required">Additional elements.</param>
    private void Grow(int required)
    {
        var next = ArrayPool<uint>.Shared.Rent(checked((_count * GrowthFactor) + required));
        Items.CopyTo(next);
        Release();
        _rented = next;
        _storage = next;
    }
}
