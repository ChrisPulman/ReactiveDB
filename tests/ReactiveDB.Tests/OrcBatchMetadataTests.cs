// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous ORC metadata reads against the synchronous parser.</summary>
public sealed class OrcBatchMetadataTests
{
    /// <summary>ORC integer column kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Length of the synthetic stripe payload.</summary>
    private const int PayloadLength = 2048;

    /// <summary>Initial stream position inside the stripe.</summary>
    private const int InitialPosition = 5;

    /// <summary>Compares all metadata and proves that neither stripe data nor stripe footer is read.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task MetadataMatchesWithoutReadingStripes(int codec)
    {
        await using var fixture = OrcFixture.Single(IntegerKind, 1, new byte[PayloadLength], codec: codec);
        var bytes = fixture.ToArray();
        var expected = OrcFile.ReadMetadata(bytes);
        var stripe = expected.Stripes[0];
        var start = checked((long)stripe.Offset);
        var end = checked((long)(stripe.Offset + stripe.IndexLength + stripe.DataLength + stripe.FooterLength));
        await using var stream = new RecordingStream(bytes, start, end) { Position = InitialPosition };
        var actual = await OrcFile.ReadMetadataAsync(stream, CancellationToken.None);
        await Assert.That(actual.RowCount).IsEqualTo(expected.RowCount);
        await Assert.That(actual.Stripes.Count).IsEqualTo(expected.Stripes.Count);
        await Assert.That(actual.Types.Count).IsEqualTo(expected.Types.Count);
        for (var i = 0; i < expected.Stripes.Count; i++)
        {
            await Assert.That(actual.Stripes[i]).IsEqualTo(expected.Stripes[i]);
        }

        for (var i = 0; i < expected.Types.Count; i++)
        {
            await Assert.That(actual.Types[i].Kind).IsEqualTo(expected.Types[i].Kind);
            await Assert.That(actual.Types[i].Children.Count).IsEqualTo(expected.Types[i].Children.Count);
            for (var j = 0; j < expected.Types[i].Children.Count; j++)
            {
                await Assert.That(actual.Types[i].Children[j]).IsEqualTo(expected.Types[i].Children[j]);
            }

            await Assert.That(actual.Types[i].FieldNames.Count).IsEqualTo(expected.Types[i].FieldNames.Count);
            for (var j = 0; j < expected.Types[i].FieldNames.Count; j++)
            {
                await Assert.That(actual.Types[i].FieldNames[j]).IsEqualTo(expected.Types[i].FieldNames[j]);
            }
        }

        await Assert.That(stream.AsyncReads).IsGreaterThan(0);
        await Assert.That(stream.StripeReads).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Records reads whose requested range intersects the stripe.</summary>
    /// <param name="bytes">ORC container bytes.</param>
    /// <param name="start">First stripe byte.</param>
    /// <param name="end">Exclusive end of the stripe footer.</param>
    private sealed class RecordingStream(byte[] bytes, long start, long end) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Gets the number of asynchronous reads.</summary>
        internal int AsyncReads { get; private set; }

        /// <summary>Gets the number of reads intersecting the stripe.</summary>
        internal int StripeReads { get; private set; }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            AsyncReads++;
            Record(buffer.Length);
            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
        {
            Record(buffer.Length);
            return base.Read(buffer);
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            Record(count);
            return base.Read(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            Record(1);
            return base.ReadByte();
        }

        /// <summary>Records an attempted read of a stripe byte.</summary>
        /// <param name="length">Requested byte count.</param>
        private void Record(int length)
        {
            if (Position < end && Position + length > start)
            {
                StripeReads++;
            }
        }
    }
}
