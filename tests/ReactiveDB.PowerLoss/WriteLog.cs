// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.PowerLoss;

/// <summary>Records every block request and guest acknowledgement on one ordered host timeline.</summary>
internal sealed class WriteLog : IDisposable
{
    /// <summary>Serializes appends with guest event positions.</summary>
    private readonly Lock _gate = new();

    /// <summary>Recorded requests.</summary>
    private readonly List<LogEntry> _entries = [];

    /// <summary>Recorded guest lines.</summary>
    private readonly List<GuestEvent> _events = [];

    /// <summary>Append-only written data.</summary>
    private readonly SafeFileHandle _data;

    /// <summary>One-shot cut between logging a write and replying to the guest.</summary>
    private Action? _cut;

    /// <summary>Next data offset.</summary>
    private long _length;

    /// <summary>Initializes a new instance of the <see cref="WriteLog"/> class.</summary>
    /// <param name="dataPath">New data file.</param>
    internal WriteLog(string dataPath) => _data = File.OpenHandle(dataPath, FileMode.CreateNew, FileAccess.ReadWrite);

    /// <summary>Gets a copy of the recorded entries.</summary>
    internal IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }
    }

    /// <summary>Gets a copy of the recorded guest events.</summary>
    internal IReadOnlyList<GuestEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return [.. _events];
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _data.Dispose();

    /// <summary>Appends a write.</summary>
    /// <param name="offset">Disk offset.</param>
    /// <param name="data">Written bytes.</param>
    /// <param name="fua">Force unit access flag.</param>
    /// <returns>Data file offset of the bytes.</returns>
    internal long Write(long offset, ReadOnlySpan<byte> data, bool fua)
    {
        lock (_gate)
        {
            var at = _length;
            RandomAccess.Write(_data, data, at);
            _length += data.Length;
            _entries.Add(new(LogKind.Write, offset, data.Length, at, fua));
            if (_cut is { } cut)
            {
                _cut = null;
                _events.Add(new(_entries.Count, "WRITE-CUT"));
                cut();
            }

            return at;
        }
    }

    /// <summary>Appends a non-data request.</summary>
    /// <param name="kind">Flush or trim.</param>
    /// <param name="offset">Disk offset.</param>
    /// <param name="length">Byte length.</param>
    internal void Mark(LogKind kind, long offset, int length)
    {
        lock (_gate)
        {
            _entries.Add(new(kind, offset, length, -1, false));
        }
    }

    /// <summary>Records a guest line at the current log position.</summary>
    /// <param name="line">Guest line.</param>
    /// <param name="cut">Optional power cut on the next write, armed atomically with this event.</param>
    internal void Record(string line, Action? cut = null)
    {
        lock (_gate)
        {
            _events.Add(new(_entries.Count, line));
            _cut ??= cut;
        }
    }

    /// <summary>Reads previously written bytes.</summary>
    /// <param name="dataOffset">Data file offset.</param>
    /// <param name="destination">Destination buffer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Read(long dataOffset, Span<byte> destination) => RandomAccess.Read(_data, destination, dataOffset);

    /// <summary>Writes the entries and events as tab-separated text for reproduction.</summary>
    /// <param name="directory">Output directory.</param>
    internal void Save(string directory)
    {
        var entries = new StringBuilder();
        foreach (var (index, entry) in Entries.Index())
        {
            _ = entries.Append(CultureInfo.InvariantCulture, $"{index}\t{entry.Kind}\t{entry.Offset}\t{entry.Length}\t{entry.DataOffset}\t{entry.Fua}\n");
        }

        File.WriteAllText(Path.Combine(directory, "requests.tsv"), entries.ToString());
        var events = new StringBuilder();
        foreach (var guest in Events)
        {
            _ = events.Append(CultureInfo.InvariantCulture, $"{guest.Position}\t{guest.Line}\n");
        }

        File.WriteAllText(Path.Combine(directory, "acknowledgements.tsv"), events.ToString());
    }
}
