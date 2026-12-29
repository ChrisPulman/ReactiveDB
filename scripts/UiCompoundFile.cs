// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Reads the compound file format of Windows installers (MS-CFB) on every system.</summary>
internal sealed class UiCompoundFile
{
    /// <summary>The first sector number that has a special meaning.</summary>
    private const uint FirstSpecial = 0xFFFFFFFA;

    /// <summary>The number that stands for no entry.</summary>
    private const uint None = 0xFFFFFFFF;

    /// <summary>The length of the header without the sector list.</summary>
    private const int HeaderLength = 512;

    /// <summary>The length of a directory entry.</summary>
    private const int EntryLength = 128;

    /// <summary>The entry type of a storage.</summary>
    private const byte Storage = 1;

    /// <summary>The entry type of a stream.</summary>
    private const byte Stream = 2;

    /// <summary>The entry type of the root.</summary>
    private const byte Root = 5;

    /// <summary>The whole file.</summary>
    private readonly byte[] _file;

    /// <summary>The length of a sector.</summary>
    private readonly int _sector;

    /// <summary>The length of a sector for short streams.</summary>
    private readonly int _miniSector;

    /// <summary>The length from which streams use normal sectors.</summary>
    private readonly uint _cutoff;

    /// <summary>The next sector of each sector.</summary>
    private readonly uint[] _next;

    /// <summary>The next short sector of each short sector.</summary>
    private readonly uint[] _nextMini;

    /// <summary>All directory entries.</summary>
    private readonly byte[] _directory;

    /// <summary>The short sectors.</summary>
    private readonly byte[] _miniStream;

    /// <summary>The entries that were read, to find cycles.</summary>
    private readonly HashSet<uint> _visited = [];

    /// <summary>Initializes a new instance of the <see cref="UiCompoundFile"/> class.</summary>
    /// <param name="file">The whole file.</param>
    /// <exception cref="InvalidDataException">The file has another format.</exception>
    private UiCompoundFile(byte[] file)
    {
        const int sectorShift = 30;
        const int miniSectorShift = 32;
        const int directory = 48;
        const int cutoff = 56;
        const int miniTable = 60;
        const int start = 116;
        const int size = 120;
        const byte shortSectors = 9;
        const byte longSectors = 12;
        const byte miniSectors = 6;
        if (file.Length < HeaderLength || !file.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])
            || file[sectorShift] is not (shortSectors or longSectors) || file[miniSectorShift] != miniSectors)
        {
            throw new InvalidDataException("This is not a compound file.");
        }

        _file = file;
        _sector = 1 << file[sectorShift];
        _miniSector = 1 << file[miniSectorShift];
        _cutoff = Number(file, cutoff);
        _next = ReadTable();
        _directory = ReadChain(Number(file, directory));
        _nextMini = Numbers(ReadChain(Number(file, miniTable)));
        _miniStream = _directory.Length < EntryLength
            ? throw new InvalidDataException("The compound file has no root.")
            : Cut(ReadChain(Number(_directory, start)), Number(_directory, size));
    }

    /// <summary>Reads a compound file.</summary>
    /// <param name="file">The whole file.</param>
    /// <returns>The root storage with everything in it.</returns>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    internal static UiCompoundEntry Read(byte[] file)
    {
        try
        {
            var compound = new UiCompoundFile(file);
            var entries = new List<UiCompoundEntry>();
            compound.AddEntry(0, entries);
            return entries is [var root] ? root : throw new InvalidDataException("The compound file has no single root.");
        }
        catch (ArgumentOutOfRangeException error)
        {
            throw new InvalidDataException("The compound file ends too early.", error);
        }
    }

    /// <summary>Reads a little-endian number.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Number(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

    /// <summary>Reads little-endian numbers.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The numbers.</returns>
    private static uint[] Numbers(ReadOnlySpan<byte> data)
    {
        var numbers = MemoryMarshal.Cast<byte, uint>(data).ToArray();
        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(numbers, numbers);
        }

        return numbers;
    }

    /// <summary>Removes the unused end of the last sector.</summary>
    /// <param name="data">The sectors.</param>
    /// <param name="length">The length of the stream.</param>
    /// <returns>The stream.</returns>
    /// <exception cref="InvalidDataException">There are not enough sectors.</exception>
    private static byte[] Cut(byte[] data, uint length) =>
        length <= data.Length ? data.AsSpan(0, (int)length).ToArray() : throw new InvalidDataException("A stream of the compound file is too short.");

    /// <summary>Gets a sector.</summary>
    /// <param name="number">The sector number.</param>
    /// <returns>The content.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ReadOnlySpan<byte> GetSector(uint number) => _file.AsSpan(checked((int)((number + 1L) * _sector)), _sector);

    /// <summary>Reads the table of all sectors. Its first sectors are in the header, and the others in a chain of their own.</summary>
    /// <returns>The next sector of each sector.</returns>
    /// <exception cref="InvalidDataException">The chain does not end.</exception>
    private uint[] ReadTable()
    {
        const int firstList = 68;
        const int headerList = 76;
        var sectors = new List<uint>(Numbers(_file.AsSpan(headerList, HeaderLength - headerList)));
        var lists = 0;
        for (var list = Number(_file, firstList); list < FirstSpecial; lists++)
        {
            if (lists > _file.Length / _sector)
            {
                throw new InvalidDataException("The sector list of the compound file has a cycle.");
            }

            var numbers = Numbers(GetSector(list));
            sectors.AddRange(numbers.AsSpan(0, numbers.Length - 1));
            list = numbers[^1];
        }

        var table = new List<uint>();
        foreach (var sector in sectors)
        {
            if (sector < FirstSpecial)
            {
                table.AddRange(Numbers(GetSector(sector)));
            }
        }

        return [.. table];
    }

    /// <summary>Joins the sectors of a stream.</summary>
    /// <param name="first">The first sector.</param>
    /// <returns>The sectors.</returns>
    /// <exception cref="InvalidDataException">The chain does not end.</exception>
    private byte[] ReadChain(uint first)
    {
        using var content = new MemoryStream();
        for (var sector = first; sector < FirstSpecial; sector = _next.AsSpan((int)sector, 1)[0])
        {
            if (content.Length > _file.Length)
            {
                throw new InvalidDataException("A stream of the compound file has a cycle.");
            }

            content.Write(GetSector(sector));
        }

        return content.ToArray();
    }

    /// <summary>Joins the short sectors of a stream.</summary>
    /// <param name="first">The first short sector.</param>
    /// <returns>The sectors.</returns>
    /// <exception cref="InvalidDataException">The chain does not end.</exception>
    private byte[] ReadMiniChain(uint first)
    {
        using var content = new MemoryStream();
        for (var sector = first; sector < FirstSpecial; sector = _nextMini.AsSpan((int)sector, 1)[0])
        {
            if (content.Length > _miniStream.Length)
            {
                throw new InvalidDataException("A short stream of the compound file has a cycle.");
            }

            content.Write(_miniStream.AsSpan(checked((int)sector * _miniSector), _miniSector));
        }

        return content.ToArray();
    }

    /// <summary>Reads an entry, those beside it and everything in them.</summary>
    /// <param name="number">The number of the entry.</param>
    /// <param name="siblings">Receives the entries.</param>
    /// <exception cref="InvalidDataException">An entry is damaged.</exception>
    private void AddEntry(uint number, List<UiCompoundEntry> siblings)
    {
        const int nameLength = 64;
        const int type = 66;
        const int left = 68;
        const int right = 72;
        const int child = 76;
        const int classId = 80;
        const int classLength = 16;
        const int start = 116;
        const int size = 120;
        if (number == None)
        {
            return;
        }

        if (!_visited.Add(number))
        {
            throw new InvalidDataException("The directory of the compound file has a cycle.");
        }

        var entry = _directory.AsSpan(checked((int)number * EntryLength), EntryLength).ToArray();
        var length = BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(nameLength));
        if (length is < sizeof(char) or > nameLength || entry[type] is not (Storage or Stream or Root))
        {
            throw new InvalidDataException("An entry of the compound file is damaged.");
        }

        AddEntry(Number(entry, left), siblings);
        var name = Encoding.Unicode.GetString(entry, 0, length - sizeof(char));
        var children = new List<UiCompoundEntry>();
        byte[] content = [];
        if (entry[type] == Stream)
        {
            var bytes = Number(entry, size);
            content = Cut(bytes < _cutoff ? ReadMiniChain(Number(entry, start)) : ReadChain(Number(entry, start)), bytes);
        }
        else
        {
            AddEntry(Number(entry, child), children);

            // The signature orders names by their bytes. The file has another order.
            children.Sort(static (one, other) => Encoding.Unicode.GetBytes(one.Name).AsSpan().SequenceCompareTo(Encoding.Unicode.GetBytes(other.Name)));
        }

        siblings.Add(new(name, entry[type] != Stream, entry.AsSpan(classId, classLength).ToArray(), content, children));
        AddEntry(Number(entry, right), siblings);
    }
}
