// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace ReactiveDB.Tests;

/// <summary>Produces reproducible byte and JSON mutations from a fixed seed without framework random generators.</summary>
/// <param name="seed">Initial generator state.</param>
internal sealed class BoundedMutator(uint seed)
{
    /// <summary>Maximum edits applied to one input.</summary>
    private const int MaxEdits = 4;

    /// <summary>Longest span removed or duplicated by one edit.</summary>
    private const int MaxSpan = 32;

    /// <summary>Number of bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Offset added to the input length when overwriting a length field past the end.</summary>
    private const int PastEnd = 8;

    /// <summary>A large in-range length that still exceeds any test input.</summary>
    private const int LargeLength = 1 << 20;

    /// <summary>A length just below the signed 32-bit maximum.</summary>
    private const int NearMaximum = 0x7FFF_FFF0;

    /// <summary>Perturbation applied to persisted integers.</summary>
    private const long LargeDelta = 1_000_000;

    /// <summary>Boundary byte values that commonly select alternate decoder paths.</summary>
    private static readonly byte[] BoundaryBytes = [0, 1, 0x7F, 0x80, 0xFE, 0xFF, 0x40];

    /// <summary>Integer perturbations applied to persisted numbers.</summary>
    private static readonly long[] Deltas = [1, -1, LargeDelta, -LargeDelta];

    /// <summary>Replacement values of a different JSON kind or with extreme magnitude.</summary>
    private static readonly Func<JsonNode?>[] Replacements =
    [
        static () => null,
        static () => JsonValue.Create(-1),
        static () => JsonValue.Create(long.MaxValue),
        static () => JsonValue.Create("x"),
        static () => new JsonArray(),
        static () => new JsonObject(),
        static () => JsonValue.Create(true),
        static () => JsonValue.Create(double.MaxValue),
        static () => JsonValue.Create(int.MaxValue),
        static () => JsonValue.Create(string.Empty),
        static () => JsonValue.Create(0),
    ];

    /// <summary>Byte edit operations, created on first use.</summary>
    private Action<List<byte>, int>[]? _edits;

    /// <summary>Current generator state.</summary>
    private uint _state = seed;

    /// <summary>Gets the byte edit operations selected uniformly.</summary>
    private Action<List<byte>, int>[] Edits => _edits ??= [FlipBit, SetBoundary, SetLength, InsertByte, RemoveSpan, Truncate, Duplicate, SetByte];

    /// <summary>Returns the next value in [0, bound).</summary>
    /// <param name="bound">Exclusive positive upper bound.</param>
    /// <returns>The bounded value.</returns>
    internal int Next(int bound)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        _state = unchecked((_state * multiplier) + increment);
        return (int)((_state >> ByteBits) % (uint)bound);
    }

    /// <summary>Mutates each seed in turn until the requested count is reached.</summary>
    /// <param name="seeds">Valid inputs.</param>
    /// <param name="count">Number of mutants.</param>
    /// <returns>The finite mutant corpus.</returns>
    internal byte[][] MutateEach(IReadOnlyList<byte[]> seeds, int count)
    {
        var result = new byte[count][];
        for (var index = 0; index < count; index++)
        {
            result[index] = Mutate(seeds[index % seeds.Count]);
        }

        return result;
    }

    /// <summary>Applies bit flips, boundary bytes, 32-bit length overwrites, insertions, deletions, truncation and duplication.</summary>
    /// <param name="input">Unmodified input.</param>
    /// <returns>A new mutated copy.</returns>
    internal byte[] Mutate(byte[] input)
    {
        var data = new List<byte>(input);
        var edits = 1 + Next(MaxEdits);
        for (var edit = 0; edit < edits; edit++)
        {
            var operation = Edits[Next(Edits.Length)];
            operation(data, data.Count == 0 ? 0 : Next(data.Count));
        }

        return [.. data];
    }

    /// <summary>Replaces, removes, duplicates or perturbs nodes while keeping the document syntactically valid.</summary>
    /// <param name="root">Mutable document root.</param>
    /// <returns>The edited root, or a replacement when the root has no children.</returns>
    internal JsonNode? Mutate(JsonNode? root)
    {
        var slots = new List<(JsonNode Parent, object Key)>();
        Collect(root, slots);
        if (slots.Count == 0)
        {
            return Replacement();
        }

        var edits = 1 + Next(MaxEdits - 1);
        for (var edit = 0; edit < edits; edit++)
        {
            var (parent, key) = slots[Next(slots.Count)];
            if (parent is JsonObject members)
            {
                EditMember(members, (string)key);
            }
            else
            {
                EditItem((JsonArray)parent, (int)key);
            }
        }

        return root;
    }

    /// <summary>Records every addressable child slot in document order.</summary>
    /// <param name="node">Current node.</param>
    /// <param name="slots">Destination slots.</param>
    private static void Collect(JsonNode? node, List<(JsonNode Parent, object Key)> slots)
    {
        if (node is JsonObject members)
        {
            foreach (var (name, value) in members)
            {
                slots.Add((members, name));
                Collect(value, slots);
            }

            return;
        }

        if (node is not JsonArray items)
        {
            return;
        }

        for (var index = 0; index < items.Count; index++)
        {
            slots.Add((items, index));
            Collect(items[index], slots);
        }
    }

    /// <summary>Truncates the input at the selected position.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">New length.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Truncate(List<byte> data, int position) => data.RemoveRange(position, data.Count - position);

    /// <summary>Removes or replaces an object member that still exists.</summary>
    /// <param name="members">Object.</param>
    /// <param name="name">Member name.</param>
    private void EditMember(JsonObject members, string name)
    {
        if (!members.ContainsKey(name))
        {
            return;
        }

        if (Next(MaxEdits) == 0)
        {
            _ = members.Remove(name);
            return;
        }

        members[name] = Replacement();
    }

    /// <summary>Removes, duplicates, perturbs or replaces an array item that still exists.</summary>
    /// <param name="items">Array.</param>
    /// <param name="index">Item index.</param>
    private void EditItem(JsonArray items, int index)
    {
        if (index >= items.Count)
        {
            return;
        }

        var operation = Next(MaxEdits);
        if (operation == 0)
        {
            items.RemoveAt(index);
        }
        else if (operation == 1)
        {
            items.Add(items[index]?.DeepClone());
        }
        else if (items[index] is JsonValue value && value.TryGetValue<long>(out var number) && Next(MaxEdits) == 0)
        {
            items[index] = number + Deltas[Next(Deltas.Length)];
        }
        else
        {
            items[index] = Replacement();
        }
    }

    /// <summary>Selects a value of a different JSON kind or an extreme number.</summary>
    /// <returns>The replacement node.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private JsonNode? Replacement() => Replacements[Next(Replacements.Length)]();

    /// <summary>Flips one bit.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    private void FlipBit(List<byte> data, int position)
    {
        if (data.Count != 0)
        {
            data[position] ^= (byte)(1 << Next(ByteBits));
        }
    }

    /// <summary>Writes a boundary byte.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    private void SetBoundary(List<byte> data, int position)
    {
        if (data.Count != 0)
        {
            data[position] = BoundaryBytes[Next(BoundaryBytes.Length)];
        }
    }

    /// <summary>Overwrites four bytes with a length or count that is zero, negative, huge or just past the input.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Unused; a whole-word offset is selected instead.</param>
    private void SetLength(List<byte> data, int position)
    {
        _ = position;
        if (data.Count < sizeof(int))
        {
            return;
        }

        int[] words = [0, -1, int.MaxValue, int.MinValue, NearMaximum, LargeLength, data.Count, data.Count + PastEnd];
        var offset = Next(data.Count - sizeof(int) + 1);
        _ = BitConverter.TryWriteBytes(CollectionsMarshal.AsSpan(data)[offset..], words[Next(words.Length)]);
    }

    /// <summary>Inserts one arbitrary byte.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void InsertByte(List<byte> data, int position) => data.Insert(position, (byte)Next(byte.MaxValue + 1));

    /// <summary>Removes a short span.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    private void RemoveSpan(List<byte> data, int position)
    {
        if (data.Count != 0)
        {
            data.RemoveRange(position, Math.Min(data.Count - position, 1 + Next(MaxSpan / MaxEdits)));
        }
    }

    /// <summary>Copies a span to another position.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    private void Duplicate(List<byte> data, int position)
    {
        if (data.Count != 0)
        {
            data.InsertRange(Next(data.Count), data.GetRange(position, Math.Min(data.Count - position, 1 + Next(MaxSpan))));
        }
    }

    /// <summary>Overwrites one byte with an arbitrary value.</summary>
    /// <param name="data">Mutable bytes.</param>
    /// <param name="position">Selected position.</param>
    private void SetByte(List<byte> data, int position)
    {
        if (data.Count != 0)
        {
            data[position] = (byte)Next(byte.MaxValue + 1);
        }
    }
}
