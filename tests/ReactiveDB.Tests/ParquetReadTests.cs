// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent footer fixtures and writer interoperability checks.</summary>
public sealed class ParquetReadTests
{
    /// <summary>Schema exceeding the allowed column count.</summary>
    private const int Wire65537 = 65_537;

    /// <summary>Rows spanning two writer groups.</summary>
    private const int MultipleGroupRows = 1025;

    /// <summary>Fixture wire constant 2.</summary>
    private const int Wire2 = 2;

    /// <summary>Fixture wire constant 3.</summary>
    private const int Wire3 = 3;

    /// <summary>Fixture wire constant 4.</summary>
    private const int Wire4 = 4;

    /// <summary>Fixture wire constant 5.</summary>
    private const int Wire5 = 5;

    /// <summary>Fixture wire constant 6.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant 7.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant 8.</summary>
    private const int Wire8 = 8;

    /// <summary>Fixture wire constant 9.</summary>
    private const int Wire9 = 9;

    /// <summary>Fixture wire constant 10.</summary>
    private const int Wire10 = 10;

    /// <summary>Fixture wire constant 11.</summary>
    private const int Wire11 = 11;

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 13.</summary>
    private const int Wire13 = 13;

    /// <summary>Fixture wire constant 14.</summary>
    private const int Wire14 = 14;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant 16.</summary>
    private const int Wire16 = 16;

    /// <summary>Fixture wire constant 17.</summary>
    private const int Wire17 = 17;

    /// <summary>Fixture wire constant 18.</summary>
    private const int Wire18 = 18;

    /// <summary>Fixture wire constant 19.</summary>
    private const int Wire19 = 19;

    /// <summary>Fixture wire constant 20.</summary>
    private const int Wire20 = 20;

    /// <summary>Fixture wire constant 21.</summary>
    private const int Wire21 = 21;

    /// <summary>Fixture wire constant 22.</summary>
    private const int Wire22 = 22;

    /// <summary>Fixture wire constant 23.</summary>
    private const int Wire23 = 23;

    /// <summary>Fixture wire constant 24.</summary>
    private const int Wire24 = 24;

    /// <summary>Fixture wire constant 25.</summary>
    private const int Wire25 = 25;

    /// <summary>Fixture wire constant 26.</summary>
    private const int Wire26 = 26;

    /// <summary>Fixture wire constant 27.</summary>
    private const int Wire27 = 27;

    /// <summary>Fixture wire constant 28.</summary>
    private const int Wire28 = 28;

    /// <summary>Fixture wire constant 29.</summary>
    private const int Wire29 = 29;

    /// <summary>Fixture wire constant 30.</summary>
    private const int Wire30 = 30;

    /// <summary>Fixture wire constant 31.</summary>
    private const int Wire31 = 31;

    /// <summary>Fixture wire constant 32.</summary>
    private const int Wire32 = 32;

    /// <summary>Fixture wire constant 21L.</summary>
    private const long Wire21L = 21L;

    /// <summary>Fixture wire constant 4L.</summary>
    private const long Wire4L = 4L;

    /// <summary>Fixture wire constant 16777217L.</summary>
    private const long Wire16777217L = 16_777_217L;

    /// <summary>Fixture wire constant 2L.</summary>
    private const long Wire2L = 2L;

    /// <summary>Fixture wire constant 3L.</summary>
    private const long Wire3L = 3L;

    /// <summary>Fixture wire constant 268435457L.</summary>
    private const long Wire268435457L = 268_435_457L;

    /// <summary>Fixture wire constant 26L.</summary>
    private const long Wire26L = 26L;

    /// <summary>Fixture wire constant 22L.</summary>
    private const long Wire22L = 22L;

    /// <summary>Fixture wire constant 99.</summary>
    private const int Wire99 = 99;

    /// <summary>Fixture wire constant 63.</summary>
    private const int Wire63 = 63;

    /// <summary>Fixture wire constant 128.</summary>
    private const int Wire128 = 128;

    /// <summary>Fixture wire constant 127.</summary>
    private const int Wire127 = 127;

    /// <summary>Exercises physical widths and both logical annotation generations.</summary>
    /// <param name="physical">The physical type identifier.</param>
    /// <param name="converted">Legacy annotation, or a negative value for absence.</param>
    /// <param name="bits">Logical integer width, zero for string, negative for absence.</param>
    /// <param name="valid">Whether metadata is valid.</param>
    /// <param name="signed">Integer signedness.</param>
    /// <param name="number">Physical integer value.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(1, 13, 32, true, false, 0)]
    [Arguments(2, 14, 64, true, false, 0)]
    [Arguments(1, 11, 8, false, true, 0)]
    [Arguments(1, 11, -1, true, true, 0)]
    [Arguments(1, 12, -1, true, true, 0)]
    [Arguments(1, 13, -1, true, true, 0)]
    [Arguments(2, 14, -1, true, true, 0)]
    [Arguments(1, 15, 8, true, true, 0)]
    [Arguments(1, 16, 16, true, true, 0)]
    [Arguments(1, -1, 8, true, true, 0)]
    [Arguments(1, -1, 16, true, true, 0)]
    [Arguments(1, 15, 16, false, true, 0)]
    [Arguments(2, 11, -1, false, true, 0)]
    [Arguments(1, -1, 7, false, true, 0)]
    [Arguments(1, 14, -1, false, true, 0)]
    [Arguments(6, 11, -1, false, true, 0)]
    [Arguments(6, 15, -1, false, true, 0)]
    [Arguments(2, -1, 8, false, true, 0)]
    [Arguments(2, -1, 16, false, true, 0)]
    [Arguments(6, -1, 32, false, true, 0)]
    [Arguments(6, -1, 64, false, true, 0)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegerAnnotations(int physical, int converted, int bits, bool valid, bool signed, int number) =>
        CheckAnnotations(physical, converted, bits, valid, signed, number);

    /// <summary>Checks narrow integer boundary annotations.</summary>
    /// <param name="physical">Storage.</param>
    /// <param name="converted">Legacy type.</param>
    /// <param name="bits">Width.</param>
    /// <param name="valid">Validity.</param>
    /// <param name="signed">Signedness.</param>
    /// <param name="number">Value.</param>
    /// <returns>Assertion task.</returns>
    [Test]
    [Arguments(1, -1, 16, true, false, 65_535)]
    [Arguments(1, -1, 16, false, false, 65_536)]
    [Arguments(1, -1, 16, true, true, 32_767)]
    [Arguments(1, -1, 16, true, true, -32_768)]
    [Arguments(1, -1, 16, false, true, 32_768)]
    [Arguments(1, -1, 16, false, true, -32_769)]
    [Arguments(1, -1, 8, true, false, 255)]
    [Arguments(1, -1, 8, false, false, 256)]
    [Arguments(1, -1, 8, false, false, -1)]
    [Arguments(1, -1, 8, true, true, -128)]
    [Arguments(1, -1, 8, false, true, -129)]
    [Arguments(1, -1, 8, false, true, 128)]
    [Arguments(1, -1, 32, true, false, -1)]
    [Arguments(2, -1, 64, true, false, -1)]
    [Arguments(1, -1, 8, true, false, 0)]
    [Arguments(1, -1, 16, true, false, 0)]
    [Arguments(1, -1, 32, true, false, 0)]
    [Arguments(2, -1, 64, true, false, 0)]
    [Arguments(1, 11, 8, true, false, 0)]
    [Arguments(1, 12, 16, true, false, 0)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegerBoundaries(int physical, int converted, int bits, bool valid, bool signed, int number) =>
        IntegerAnnotations(physical, converted, bits, valid, signed, number);

    /// <summary>Disposes an enumeration before reaching the end of its row group.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task StopsEarly()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        await using (var enumerator = Parquet.ReadAsync(stream, default).GetAsyncEnumerator())
        {
            await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
            await Assert.That(enumerator.Current["i"]).IsEqualTo(1);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Combines distinct method and enumeration cancellation tokens.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task LinkedCancellation()
    {
        using var methodToken = new CancellationTokenSource();
        using var enumerationToken = new CancellationTokenSource();
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, methodToken.Token).WithCancellation(enumerationToken.Token))
        {
            count += row.Count;
        }

        await Assert.That(count).IsEqualTo(MultipleGroupRows);
    }

    /// <summary>Verifies that legacy INT64 timestamp micros decode with the UTC epoch.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task LegacyTimestampEpoch()
    {
        await using var stream = AnnotationFile(Wire2, Wire10, -1, true, 0);
        var row = await Parquet.ReadAsync(stream, default).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(DateTime.UnixEpoch);
    }

    /// <summary>Checks integer annotation boundaries against each physical storage kind.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task IntegerAnnotationCombinations()
    {
        const int longBits = Wire32 * Wire2;
        foreach (var physical in new[] { 1, Wire2, Wire6 })
        {
            for (var converted = Wire7; converted <= Wire19; converted++)
            {
                var valid = ValidConverted(physical, converted);
                await CheckAnnotations(physical, converted, -1, valid, true, 0);
            }

            foreach (var bits in new[] { 1, Wire7, Wire8, Wire15, Wire16, Wire31, Wire32, Wire63, longBits, (longBits + 1) })
            {
                var valid = (physical, bits) is (1, Wire8 or Wire16 or Wire32) or (Wire2, longBits);
                await CheckAnnotations(physical, -1, bits, valid, true, 0);
            }
        }
    }

    /// <summary>Tests every supported primitive across multiple groups and null rows.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var schema = new Dictionary<string, Type>
        {
            ["b"] = typeof(bool),
            ["i"] = typeof(int),
            ["l"] = typeof(long),
            ["f"] = typeof(float),
            ["d"] = typeof(double),
            ["s"] = typeof(string),
            ["a"] = typeof(byte[]),
        };
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), schema, stream, default);
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            if (count == 0)
            {
                await Assert.That(row["s"]).IsEqualTo("hello");
                await Assert.That(row["i"]).IsEqualTo(1);
            }
            else
            {
                await Assert.That(row["s"]).IsNull();
            }

            count++;
        }

        await Assert.That(count).IsEqualTo(MultipleGroupRows);
        await Assert.That(stream.CanRead).IsTrue();
        await using var empty = new MemoryStream();
        await Parquet.WriteAsync(Empty(), schema, empty, default);
        await Assert.That(await Count(empty)).IsEqualTo(0);
    }

    /// <summary>Checks immediate argument validation and cancellation.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Arguments()
    {
        await Assert.That(static () => Parquet.ReadAsync(null!, default)).Throws<ArgumentNullException>();
        var disposed = new MemoryStream();
        await disposed.DisposeAsync();
        await Assert.That(() => Parquet.ReadAsync(disposed, default)).Throws<ArgumentException>();
        using var token = new CancellationTokenSource();
        await token.CancelAsync();
        await using var stream = new MemoryStream();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Count(stream, token.Token));
    }

    /// <summary>Checks malformed file framing.</summary>
    /// <param name="hex">The complete file bytes.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("5041523100000200000050415231")]
    [Arguments("")]
    [Arguments("000000000000000000000000")]
    [Arguments("504152310000000000000000")]
    [Arguments("504152310000000050415231")]
    [Arguments("50415231FFFFFFFF50415231")]
    [Arguments("504152310100000050415231")]
    [Arguments("50415231000000050050415231")]
    public async Task RejectsFraming(string hex)
    {
        await using var stream = new MemoryStream(Convert.FromHexString(hex));
        await Assert.ThrowsAsync<FormatException>(() => Count(stream));
    }

    /// <summary>Checks footer, schema, column and logical type corruption.</summary>
    /// <param name="scenario">The mutation to apply.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Wire2)]
    [Arguments(Wire3)]
    [Arguments(Wire4)]
    [Arguments(Wire5)]
    [Arguments(Wire6)]
    [Arguments(Wire7)]
    [Arguments(Wire8)]
    [Arguments(Wire9)]
    [Arguments(Wire10)]
    [Arguments(Wire11)]
    [Arguments(Wire12)]
    [Arguments(Wire13)]
    [Arguments(Wire14)]
    [Arguments(Wire15)]
    [Arguments(Wire16)]
    [Arguments(Wire17)]
    [Arguments(Wire18)]
    [Arguments(Wire19)]
    [Arguments(Wire20)]
    [Arguments(Wire21)]
    [Arguments(Wire22)]
    [Arguments(Wire23)]
    [Arguments(Wire24)]
    [Arguments(Wire25)]
    [Arguments(Wire26)]
    [Arguments(Wire27)]
    [Arguments(Wire28)]
    [Arguments(Wire29)]
    [Arguments(Wire30)]
    [Arguments(Wire31)]
    [Arguments(Wire32)]
    [Arguments(33)]
    [Arguments(34)]
    public async Task RejectsMetadata(int scenario)
    {
        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = 0, [Wire4] = "x"u8.ToArray() };
        var root = new Dictionary<int, object> { [Wire5] = 1 };
        var detail = new Dictionary<int, object> { [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = Wire21L, [Wire9] = Wire4L };
        var chunk = new Dictionary<int, object> { [Wire3] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { root, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        Mutate(scenario, metadata, field, root, detail, chunk, group);
        await using var stream = File(metadata);
        await Assert.ThrowsAsync<FormatException>(() => Count(stream));
    }

    /// <summary>Rejects malformed encrypted-footer framing as an authentication failure.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsEncryptedFooterWithInvalidLengthAsAuthenticationFailure()
    {
        await using var stream = new MemoryStream(Convert.FromHexString("504152450000000050415245"));
        var error = await Assert.ThrowsAsync<System.Security.Cryptography.CryptographicException>(() => Count(stream));
        await Assert.That(error!.Message).StartsWith("ParquetAuthenticationFailed:");
    }

    /// <summary>Rejects mixed plaintext and encrypted magic markers as invalid file framing.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsMixedPlaintextAndEncryptedMagicAsFormatError()
    {
        await using var stream = new MemoryStream(Convert.FromHexString("504152310000000050415245"));
        await Assert.ThrowsAsync<FormatException>(() => Count(stream));
    }

    /// <summary>Checks that plaintext-footer encryption metadata is rejected before page decoding.</summary>
    /// <param name="scenario">The encryption marker to add.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Wire2)]
    [Arguments(Wire3)]
    public async Task RejectsEncryptedMetadata(int scenario)
    {
        var (metadata, chunk, _) = EncryptionFixture();
        Action[] changes =
        [
            () => metadata[Wire8] = new Dictionary<int, object> { [1] = new Dictionary<int, object>() },
            () => metadata[Wire9] = "key"u8.ToArray(),
            () => chunk[Wire8] = new Dictionary<int, object> { [1] = new Dictionary<int, object>() },
            () => chunk[Wire9] = "secret"u8.ToArray(),
        ];
        changes[scenario]();
        await using var stream = File(metadata);
        if (scenario == 0)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Count(stream));
            await Assert.That(error!.Message).StartsWith("ParquetKeyRequired:");
            return;
        }

        await Assert.ThrowsAsync<FormatException>(() => Count(stream));
    }

    /// <summary>Checks that malformed row-group shapes still fail as format errors after the encryption scan.</summary>
    /// <param name="scenario">The malformed shape to apply.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Wire2)]
    public async Task EncryptionScanKeepsFormatErrors(int scenario)
    {
        var (metadata, _, group) = EncryptionFixture();
        Action[] changes =
        [
            () => metadata[Wire4] = new List<object> { 0 },
            () => group[1] = 0,
            () => group[1] = new List<object> { 0 },
        ];
        changes[scenario]();
        await using var stream = File(metadata);
        await Assert.ThrowsAsync<FormatException>(() => Count(stream));
    }

    /// <summary>Checks required integer wire pages with legacy and modern annotations.</summary>
    /// <param name="scenario">The annotation variant.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Wire2)]
    [Arguments(Wire3)]
    [Arguments(Wire4)]
    public async Task Required(int scenario)
    {
        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = 0, [Wire4] = "x"u8.ToArray() };
        if (scenario == 1)
        {
            field[Wire6] = Wire17;
        }
        else if (scenario == Wire2)
        {
            field[Wire10] = new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = Wire32, [Wire2] = true } };
        }

        var detail = new Dictionary<int, object> { [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = Wire21L, [Wire9] = Wire4L, [Wire11] = Wire4L };
        var group = new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        if (scenario == Wire3)
        {
            ((List<object>)metadata[Wire2]).Add(field);
            ((Dictionary<int, object>)((List<object>)metadata[Wire2])[0])[Wire5] = Wire2;
            ((List<object>)group[1]).Add(new Dictionary<int, object> { [Wire3] = detail });
        }
        else if (scenario == Wire4)
        {
            metadata[Wire3] = 0L;
            group[Wire3] = 0L;
            detail[Wire5] = 0L;
            detail[Wire7] = 0L;
        }

        await using var stream = File(metadata);
        if (scenario == Wire3)
        {
            await Assert.ThrowsAsync<FormatException>(() => Count(stream));
        }
        else
        {
            await Assert.That(await Count(stream)).IsEqualTo(scenario == Wire4 ? 0 : 1);
        }
    }

    /// <summary>Exercises physical widths and both logical annotation generations.</summary>
    /// <param name="physical">The physical type identifier.</param>
    /// <param name="converted">Legacy annotation, or a negative value for absence.</param>
    /// <param name="bits">Logical integer width, zero for string, negative for absence.</param>
    /// <param name="valid">Whether metadata is valid.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(3, -1, -1, true)]
    [Arguments(7, -1, -1, true)]
    [Arguments(2, 18, 64, true)]
    [Arguments(6, -1, 0, true)]
    [Arguments(2, 17, -1, false)]
    [Arguments(1, 18, -1, false)]
    [Arguments(1, -1, 64, false)]
    [Arguments(2, -1, 32, false)]
    [Arguments(-1, -1, -1, false)]
    [Arguments(8, -1, -1, false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Annotations(int physical, int converted, int bits, bool valid) =>
        CheckAnnotations(physical, converted, bits, valid, true, 0);

    /// <summary>Constructs an annotated integer fixture.</summary>
    /// <param name="physical">Physical storage.</param>
    /// <param name="converted">Legacy annotation.</param>
    /// <param name="bits">Width.</param>
    /// <param name="signed">Signedness.</param>
    /// <param name="number">Stored value.</param>
    /// <returns>Fixture stream.</returns>
    private static MemoryStream AnnotationFile(int physical, int converted, int bits, bool signed, int number)
    {
        var field = new Dictionary<int, object> { [1] = physical, [Wire2] = Wire4, [Wire3] = 0, [Wire4] = "x"u8.ToArray() };
        if (converted >= 0)
        {
            field[Wire6] = converted;
        }

        if (bits >= 0)
        {
            field[Wire10] = bits == 0
                ? new Dictionary<int, object> { [1] = new Dictionary<int, object>() }
                : new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = bits, [Wire2] = signed } };
        }

        var payload = physical switch
        {
            Wire2 => new byte[Wire8],
            Wire3 => Convert.FromHexString("00000000000000008C3D2500"),
            Wire6 => new byte[] { 1, 0, 0, 0, 0 },
            _ => new byte[Wire4],
        };
        if (physical == 1)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload, number);
        }
        else if (physical == Wire2)
        {
            BinaryPrimitives.WriteInt64LittleEndian(payload, number);
        }

        var page = new List<byte> { 0x15, 0, 0x15, (byte)(payload.Length * Wire2), 0x15, (byte)(payload.Length * Wire2) };
        page.AddRange(Convert.FromHexString("2C15021500150615060000"));
        page.AddRange(payload);
        var detail = new Dictionary<int, object> { [1] = physical, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = (long)page.Count, [Wire9] = Wire4L };
        var group = new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        return File(metadata, page.ToArray());
    }

    /// <summary>Specifies supported converted annotations.</summary>
    /// <param name="physical">Storage.</param>
    /// <param name="converted">Annotation.</param>
    /// <returns>Validity.</returns>
    private static bool ValidConverted(int physical, int converted) =>
        (physical, converted) is (1, >= Wire11 and <= Wire13) or (Wire2, Wire9 or Wire10 or Wire14)
        or (1, >= Wire15 and <= Wire17) or (Wire2, Wire18);

    /// <summary>Checks annotated fixture values.</summary>
    /// <param name="physical">Storage.</param>
    /// <param name="converted">Legacy type.</param>
    /// <param name="bits">Width.</param>
    /// <param name="valid">Validity.</param>
    /// <param name="signed">Signedness.</param>
    /// <param name="number">Value.</param>
    /// <returns>Assertion task.</returns>
    private static async Task CheckAnnotations(int physical, int converted, int bits, bool valid, bool signed, int number)
    {
        await using var stream = AnnotationFile(physical, converted, bits, signed, number);
        if (valid)
        {
            var count = 0;
            await foreach (var row in Parquet.ReadAsync(stream, default))
            {
                count++;
                if (bits > 0)
                {
                    await Assert.That(row["x"]!.GetType()).IsEqualTo(IntegerType(bits, signed));
                }

                if (bits <= 0 || signed)
                {
                    continue;
                }

                var expected = physical == Wire2 ? unchecked((ulong)(long)number) : unchecked((uint)number);
                await Assert.That(Convert.ToUInt64(row["x"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
            }

            await Assert.That(count).IsEqualTo(1);
        }
        else
        {
            await Assert.ThrowsAsync<FormatException>(() => Count(stream));
        }
    }

    /// <summary>Expected integer CLR type.</summary>
    /// <param name="bits">Width.</param>
    /// <param name="signed">Signedness.</param>
    /// <returns>Exact CLR type.</returns>
    private static Type IntegerType(int bits, bool signed) => (bits, signed) switch
    {
        (Wire8, true) => typeof(sbyte),
        (Wire8, false) => typeof(byte),
        (Wire16, true) => typeof(short),
        (Wire16, false) => typeof(ushort),
        (Wire32, true) => typeof(int),
        (Wire32, false) => typeof(uint),
        (_, true) => typeof(long),
        _ => typeof(ulong),
    };

    /// <summary>Applies a single malformed metadata condition.</summary>
    /// <param name="scenario">The mutation identifier.</param>
    /// <param name="metadata">File metadata.</param>
    /// <param name="field">Leaf schema.</param>
    /// <param name="root">Root schema.</param>
    /// <param name="detail">Column metadata.</param>
    /// <param name="chunk">Chunk metadata.</param>
    /// <param name="group">Group metadata.</param>
    private static void Mutate(
        int scenario,
        Dictionary<int, object> metadata,
        Dictionary<int, object> field,
        Dictionary<int, object> root,
        Dictionary<int, object> detail,
        Dictionary<int, object> chunk,
        Dictionary<int, object> group)
    {
        Action[] changes =
        [
            () => metadata[Wire2] = new List<object>(),
            () => root[Wire5] = Wire2,
            () => group[Wire3] = -1L,
            () => group[Wire3] = Wire16777217L,
            () => group[1] = new List<object>(),
            () => field[Wire3] = -1,
            () => field[Wire3] = Wire2,
            () => field[Wire5] = 0,
            () => chunk[1] = "other"u8.ToArray(),
            () => detail[1] = Wire2,
            () => detail[Wire3] = new List<object>(),
            () => detail[Wire3] = new List<object> { "y"u8.ToArray() },
            () => detail[Wire5] = Wire2L,
            () => detail[Wire9] = Wire3L,
            () => detail[Wire7] = -1L,
            () => detail[Wire7] = Wire268435457L,
            () => detail[Wire9] = Wire26L,
            () => detail[Wire7] = Wire22L,
            () => metadata[Wire3] = Wire2L,
            () => metadata[Wire4] = 0,
            () => metadata[Wire3] = "bad"u8.ToArray(),
            () => metadata[Wire2] = new List<object> { 0, field },
            () => field[Wire4] = 0,
            () => field[Wire10] = new Dictionary<int, object>(),
            () => field[Wire10] = new Dictionary<int, object> { [Wire2] = new Dictionary<int, object>() },
            () => field[Wire10] = new Dictionary<int, object> { [1] = new Dictionary<int, object>() },
            () => field[Wire6] = 0,
            () => field[Wire6] = Wire99,
            () => field[Wire10] = new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = Wire32, [Wire2] = 0 } },
            () => field[Wire10] = new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = Wire7, [Wire2] = true } },
            () => (field[1], detail[1]) = (Wire3, Wire3),
            () => metadata[Wire2] = LargeSchema(field),
            () => chunk[Wire3] = 0,
            () => field[Wire10] = new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = Wire32 } },
            () => (field[1], detail[1]) = (long.MaxValue, long.MaxValue),
        ];
        changes[scenario]();
    }

    /// <summary>Builds the readable one-column footer used by encryption checks.</summary>
    /// <returns>The footer, its column chunk and its row group.</returns>
    private static (Dictionary<int, object> Metadata, Dictionary<int, object> Chunk, Dictionary<int, object> Group) EncryptionFixture()
    {
        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = 0, [Wire4] = "x"u8.ToArray() };
        var root = new Dictionary<int, object> { [Wire5] = 1 };
        var detail = new Dictionary<int, object> { [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0, [Wire5] = 1L, [Wire7] = Wire21L, [Wire9] = Wire4L };
        var chunk = new Dictionary<int, object> { [Wire3] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire2] = new List<object> { root, field }, [Wire3] = 1L, [Wire4] = new List<object> { group } };
        return (metadata, chunk, group);
    }

    /// <summary>Builds an independent required INT32 page and compact footer.</summary>
    /// <param name="metadata">The footer metadata.</param>
    /// <param name="page">An optional replacement data page.</param>
    /// <returns>A seekable file stream.</returns>
    private static MemoryStream File(Dictionary<int, object> metadata, byte[]? page = null)
    {
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(page ?? Convert.FromHexString("1500150815082C150215001506150600002A000000"));
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Writes explicit compact field identifiers without delta headers.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The structure fields.</param>
    private static void Struct(Stream stream, Dictionary<int, object> value)
    {
        foreach (var (key, item) in value)
        {
            stream.WriteByte(Type(item));
            Varint(stream, (ulong)key * Wire2);
            Value(stream, item);
        }

        stream.WriteByte(0);
    }

    /// <summary>Identifies the compact wire type of fixture values.</summary>
    /// <param name="value">A fixture value.</param>
    /// <returns>The compact wire type.</returns>
    private static byte Type(object value) => value switch
    {
        bool flag => flag ? (byte)1 : (byte)Wire2,
        int => Wire5,
        long => Wire6,
        byte[] => Wire8,
        List<object> => Wire9,
        _ => Wire12,
    };

    /// <summary>Writes a compact payload.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The fixture value.</param>
    private static void Value(Stream stream, object value)
    {
        switch (value)
        {
            case bool:
                {
                    break;
                }

            case int number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire31)));
                    break;
                }

            case long number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire63)));
                    break;
                }

            case byte[] bytes:
                {
                    Varint(stream, (ulong)bytes.Length);
                    stream.Write(bytes);
                    break;
                }

            case List<object> list:
                {
                    stream.WriteByte((byte)((Math.Min(list.Count, Wire15) << Wire4) | (list.Count == 0 ? Wire12 : Type(list[0]))));
                    if (list.Count >= Wire15)
                    {
                        Varint(stream, (ulong)list.Count);
                    }

                    foreach (var item in list)
                    {
                        Value(stream, item);
                    }

                    break;
                }

            case Dictionary<int, object> fields:
                {
                    Struct(stream, fields);
                    break;
                }
        }
    }

    /// <summary>Writes an unsigned variable length integer.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The integer.</param>
    private static void Varint(Stream stream, ulong value)
    {
        while (value >= Wire128)
        {
            stream.WriteByte((byte)((value & Wire127) | Wire128));
            value >>= Wire7;
        }

        stream.WriteByte((byte)value);
    }

    /// <summary>Counts rows while exercising asynchronous enumeration.</summary>
    /// <param name="stream">The input stream.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The number of rows.</returns>
    private static async Task<int> Count(Stream stream, CancellationToken token = default)
    {
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, token))
        {
            count += row.Count > 0 ? 1 : 0;
        }

        return count;
    }

    /// <summary>Produces typed values followed by a null row.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["b"] = true, ["i"] = 1, ["l"] = 1L, ["f"] = 1F, ["d"] = 1D, ["s"] = "hello", ["a"] = "bytes"u8.ToArray() };
        for (var row = 1; row < MultipleGroupRows; row++)
        {
            yield return new Dictionary<string, object?>();
        }
    }

    /// <summary>Produces an empty table.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }

    /// <summary>Creates a schema exceeding the supported leaf count.</summary>
    /// <param name="field">The repeated schema element.</param>
    /// <returns>The oversized schema.</returns>
    private static List<object> LargeSchema(object field)
    {
        var result = new List<object>();
        for (var index = 0; index < Wire65537; index++)
        {
            result.Add(field);
        }

        return result;
    }
}
