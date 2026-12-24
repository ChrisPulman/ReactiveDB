// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Arrow IPC buffer compression.</summary>
public static partial class ArrowIpc
{
    /// <summary>Repacks body buffers as independently compressed, eight-byte aligned frames.</summary>
    /// <param name="body">Original message body.</param>
    /// <param name="buffers">Buffer offset and length pairs, updated to describe the compressed body.</param>
    /// <param name="output">Reusable storage for the compressed message body.</param>
    /// <param name="encoder">Reusable compressor owned by the current export.</param>
    private static void CompressBuffers(MemoryStream body, List<long> buffers, MemoryStream output, ZstdSharp.Compressor? encoder)
    {
        output.SetLength(0);
        output.Position = 0;
        for (var index = 0; index < buffers.Count; index += PairWords)
        {
            var sourceOffset = checked((int)buffers[index]);
            var sourceLength = checked((int)buffers[index + 1]);
            var offset = checked((int)output.Length);
            buffers[index] = offset;
            if (sourceLength == 0)
            {
                continue;
            }

            var source = body.GetBuffer().AsSpan(sourceOffset, sourceLength);
            var bound = encoder is null ? sourceLength : ZstdSharp.Compressor.GetCompressBound(sourceLength);
            output.SetLength(checked((long)offset + sizeof(long) + bound));
            var target = output.GetBuffer().AsSpan(offset);
            var destination = target.Slice(sizeof(long), bound);
            var written = encoder is null ? ArrowLz4Frame.Encode(source, destination) : encoder.Wrap(source, destination);
            if (written >= sourceLength)
            {
                BinaryPrimitives.WriteInt64LittleEndian(target, -1);
                source.CopyTo(target[sizeof(long)..]);
                written = sourceLength;
            }
            else
            {
                BinaryPrimitives.WriteInt64LittleEndian(target, sourceLength);
            }

            var length = checked(sizeof(long) + written);
            buffers[index + 1] = length;
            var alignedLength = (checked((long)offset + length + Alignment - 1)) & -Alignment;
            output.SetLength(alignedLength);
            output.GetBuffer().AsSpan(checked(offset + length), checked((int)(alignedLength - offset - length))).Clear();
        }

        output.Position = output.Length;
    }
}
