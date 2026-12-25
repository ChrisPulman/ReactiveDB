// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Encodes the ORC stripe directory, type graph and postscript.</summary>
internal static class OrcFooterWriter
{
    /// <summary>Second protobuf field.</summary>
    private const int Second = 2;

    /// <summary>Third protobuf field.</summary>
    private const int Third = 3;

    /// <summary>Fourth protobuf field.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth protobuf field.</summary>
    private const int Fifth = 5;

    /// <summary>Sixth protobuf field.</summary>
    private const int Sixth = 6;

    /// <summary>Footer field identifying the calendar used by date and timestamp values.</summary>
    private const int CalendarField = 11;

    /// <summary>ORC proleptic Gregorian calendar matching the .NET date representation.</summary>
    private const ulong ProlepticGregorian = 2;

    /// <summary>Root struct kind.</summary>
    private const ulong StructKind = 12;

    /// <summary>Length of the ORC file header.</summary>
    private const ulong HeaderLength = 3;

    /// <summary>ORC minor format version.</summary>
    private const ulong VersionMinor = 12;

    /// <summary>Postscript magic field number.</summary>
    private const int MagicField = 8000;

    /// <summary>Builds the file footer for already written stripes and primitive columns.</summary>
    /// <param name="columns">Snapshot of the declared columns.</param>
    /// <param name="stripes">Written stripe offsets and lengths.</param>
    /// <param name="contentLength">Bytes after the header and before the footer.</param>
    /// <param name="rows">Total written rows.</param>
    /// <returns>Uncompressed protobuf footer.</returns>
    internal static ReadOnlyMemory<byte> Footer(OrcWriterColumn[] columns, IReadOnlyList<OrcStripe> stripes, ulong contentLength, ulong rows)
    {
        var footer = new ArrayBufferWriter<byte>();
        OrcWire.Integer(footer, 1, HeaderLength);
        OrcWire.Integer(footer, Second, contentLength);
        foreach (var stripe in stripes)
        {
            WriteStripe(footer, stripe);
        }

        WriteRoot(footer, columns);
        foreach (var column in columns)
        {
            WriteColumn(footer, column);
        }

        OrcWire.Integer(footer, Sixth, rows);
        OrcWire.Integer(footer, CalendarField, ProlepticGregorian);
        return footer.WrittenMemory;
    }

    /// <summary>Builds an ORC 0.12 postscript and its trailing length byte.</summary>
    /// <param name="footerLength">Encoded footer byte length.</param>
    /// <param name="compression">Compression used for encoded streams.</param>
    /// <param name="blockSize">Maximum uncompressed block size.</param>
    /// <returns>Postscript followed by its one-byte length.</returns>
    internal static ReadOnlyMemory<byte> Postscript(int footerLength, OrcCompression compression, int blockSize)
    {
        var postscript = new ArrayBufferWriter<byte>();
        OrcWire.Integer(postscript, 1, (ulong)footerLength);
        OrcWire.Integer(postscript, Second, (ulong)compression);
        if (compression != OrcCompression.None)
        {
            OrcWire.Integer(postscript, Third, (ulong)blockSize);
        }

        OrcWire.Integer(postscript, Fourth, 0);
        OrcWire.Integer(postscript, Fourth, VersionMinor);
        OrcWire.Text(postscript, MagicField, "ORC");
        var length = checked((byte)postscript.WrittenCount);
        postscript.GetSpan(1)[0] = length;
        postscript.Advance(1);
        return postscript.WrittenMemory;
    }

    /// <summary>Appends one stripe directory entry.</summary>
    /// <param name="footer">File footer destination.</param>
    /// <param name="stripe">Written stripe metadata.</param>
    private static void WriteStripe(ArrayBufferWriter<byte> footer, OrcStripe stripe)
    {
        var entry = new ArrayBufferWriter<byte>();
        OrcWire.Integer(entry, 1, stripe.Offset);
        OrcWire.Integer(entry, Second, stripe.IndexLength);
        OrcWire.Integer(entry, Third, stripe.DataLength);
        OrcWire.Integer(entry, Fourth, stripe.FooterLength);
        OrcWire.Integer(entry, Fifth, stripe.RowCount);
        OrcWire.Blob(footer, Third, entry.WrittenSpan);
    }

    /// <summary>Appends the root struct with ordered child identifiers and field names.</summary>
    /// <param name="footer">File footer destination.</param>
    /// <param name="columns">Declared columns in order.</param>
    private static void WriteRoot(ArrayBufferWriter<byte> footer, OrcWriterColumn[] columns)
    {
        var root = new ArrayBufferWriter<byte>();
        OrcWire.Integer(root, 1, StructKind);
        for (var index = 0; index < columns.Length; index++)
        {
            OrcWire.Integer(root, Second, (ulong)columns[index].Id);
        }

        foreach (var column in columns)
        {
            OrcWire.Text(root, Third, column.Column.Name);
        }

        OrcWire.Blob(footer, Fourth, root.WrittenSpan);
    }

    /// <summary>Appends one type and its descendants, including decimal precision and scale.</summary>
    /// <param name="footer">File footer destination.</param>
    /// <param name="writer">Captured column tree.</param>
    private static void WriteColumn(ArrayBufferWriter<byte> footer, OrcWriterColumn writer)
    {
        var column = writer.Column;
        var type = new ArrayBufferWriter<byte>();
        OrcWire.Integer(type, 1, (ulong)column.Kind);
        foreach (var child in writer.Children)
        {
            OrcWire.Integer(type, Second, (ulong)child.Id);
            if (column.Kind == OrcColumnKind.Struct)
            {
                OrcWire.Text(type, Third, child.Column.Name);
            }
        }

        if (column.Kind == OrcColumnKind.Decimal)
        {
            OrcWire.Integer(type, Fifth, (ulong)column.Precision);
            OrcWire.Integer(type, Sixth, (ulong)column.Scale);
        }

        OrcWire.Blob(footer, Fourth, type.WrittenSpan);
        foreach (var child in writer.Children)
        {
            WriteColumn(footer, child);
        }
    }
}
