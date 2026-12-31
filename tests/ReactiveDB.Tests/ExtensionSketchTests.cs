// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;

namespace ReactiveDB.Tests;

/// <summary>Checks the storage and merge contract of sketches.</summary>
public sealed class ExtensionSketchTests
{
    /// <summary>Algorithm name.</summary>
    private const string Name = "maximum";

    /// <summary>Hash seed.</summary>
    private const ulong Seed = 42;

    /// <summary>Error bound.</summary>
    private const double Error = 0.01;

    /// <summary>Declared confidence.</summary>
    private const double Confidence = 0.95;

    /// <summary>Checksum size.</summary>
    private const int Checksum = 8;

    /// <summary>Offset of the version.</summary>
    private const int VersionOffset = 8;

    /// <summary>Offset of the name length.</summary>
    private const int NameOffset = 36;

    /// <summary>Offset of the payload length.</summary>
    private const int PayloadOffset = 40;

    /// <summary>Compatible sketches merge, also from an earlier version.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CompatibleSketchesMerge()
    {
        const int low = 3;
        const int high = 9;
        const int newer = 2;
        var old = new Maximum(Describe());
        var current = new Maximum(Describe(version: newer));
        var merged = current.Merge(old.Write(low), current.Write(high));
        await Assert.That(current.Read(merged)).IsEqualTo(high);
        await Assert.That(current.LastVersion).IsEqualTo(newer);
        await Assert.That(current.Read(old.Write(low))).IsEqualTo(low);
        await Assert.That(current.LastVersion).IsEqualTo(1);
        await Assert.That(current.Descriptor.Name).IsEqualTo(Name);
    }

    /// <summary>Each differing property refuses the merge and is named.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IncompatibleSketchesAreRefused()
    {
        const double half = 0.5;
        const int newer = 2;
        var sketch = new Maximum(Describe());
        var stored = sketch.Write(1);
        (ExtensionSketchDescriptor Descriptor, string Field)[] others =
        [
            (Describe(name: "minimum"), "name"),
            (Describe(version: newer), "version"),
            (Describe(seed: 1), "hash seed"),
            (Describe(error: half), "error bound"),
            (Describe(confidence: half), "confidence"),
        ];
        foreach (var (descriptor, field) in others)
        {
            var other = new Maximum(descriptor).Write(1);
            var error = await Assert.That(() => sketch.Merge(stored, other)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.SketchIncompatible);
            await Assert.That(error.Message).Contains($"Its {field} differs");
        }

        await Assert.That(() => sketch.Read(Patch(stored, VersionOffset, 0))).Throws<ExtensionException>();
    }

    /// <summary>Damaged bytes are not treated as an incompatible sketch.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DamagedSketchesAreRefused()
    {
        var sketch = new Maximum(Describe());
        var stored = sketch.Write(1);
        var flipped = (byte[])stored.Clone();
        flipped[^1] ^= 1;
        byte[][] damaged = [[], new byte[stored.Length], flipped, stored[..^1], Patch(stored, NameOffset, -1), Patch(stored, NameOffset, int.MaxValue), Patch(stored, PayloadOffset, 0)];
        foreach (var bytes in damaged)
        {
            await Assert.That(() => sketch.Read(bytes)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Descriptors refuse values that cannot describe a sketch.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DescriptorsAreValidated()
    {
        const int tooLong = 129;
        const double tooLarge = 1.5;
        await Assert.That(static () => Describe(name: new('a', tooLong))).Throws<ArgumentException>();
        await Assert.That(static () => Describe(name: "caf\u00e9")).Throws<ArgumentException>();
        await Assert.That(static () => Describe(version: 0)).Throws<ArgumentOutOfRangeException>();
        foreach (var value in new[] { -1, tooLarge, double.NaN })
        {
            await Assert.That(() => Describe(error: value)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => Describe(confidence: value)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Changes one number and repairs the checksum.</summary>
    /// <param name="stored">Stored sketch.</param>
    /// <param name="offset">Position.</param>
    /// <param name="value">Replacement.</param>
    /// <returns>Changed copy.</returns>
    private static byte[] Patch(byte[] stored, int offset, int value)
    {
        var copy = (byte[])stored.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(offset), value);
        BinaryPrimitives.WriteUInt64LittleEndian(copy.AsSpan(copy.Length - Checksum), XxHash64.HashToUInt64(copy.AsSpan(0, copy.Length - Checksum)));
        return copy;
    }

    /// <summary>Creates a contract that differs in chosen properties.</summary>
    /// <param name="name">Algorithm.</param>
    /// <param name="version">Payload version.</param>
    /// <param name="seed">Hash seed.</param>
    /// <param name="error">Error bound.</param>
    /// <param name="confidence">Confidence.</param>
    /// <returns>Merge contract.</returns>
    private static ExtensionSketchDescriptor Describe(string name = Name, int version = 1, ulong seed = Seed, double error = Error, double confidence = Confidence) =>
        new(name, version, seed, error, confidence);

    /// <summary>Keeps the largest number.</summary>
    /// <param name="descriptor">Merge contract.</param>
    private sealed class Maximum(ExtensionSketchDescriptor descriptor) : ExtensionSketch<int>(descriptor)
    {
        /// <summary>Gets the version of the last decoded payload.</summary>
        internal int LastVersion { get; private set; }

        /// <inheritdoc/>
        protected override byte[] Encode(int state) => BitConverter.GetBytes(state);

        /// <inheritdoc/>
        protected override int Decode(ReadOnlySpan<byte> payload, int version)
        {
            LastVersion = version;
            return BitConverter.ToInt32(payload);
        }

        /// <inheritdoc/>
        protected override int Combine(int left, int right) => Math.Max(left, right);
    }
}
