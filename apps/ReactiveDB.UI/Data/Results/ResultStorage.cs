// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Holds the encoded pages of every result of one run: first in memory, then in one private temporary file.</summary>
/// <param name="directory">Directory of the temporary file.</param>
/// <param name="memoryLimit">Encoded bytes kept in memory before the file is created.</param>
/// <param name="diskLimit">Largest file.</param>
internal sealed class ResultStorage(string directory, long memoryLimit, long diskLimit) : IDisposable
{
    /// <summary>Encoded bytes that one run keeps in memory.</summary>
    internal const long DefaultMemory = 16L << 20;

    /// <summary>Extension of temporary files.</summary>
    internal const string Extension = ".rows";

    /// <summary>Windows error code of a full disk, also used when the limit is reached.</summary>
    private const int DiskFull = unchecked((int)0x80070070);

    /// <summary>Unix error number of a full disk.</summary>
    private const int NoSpace = 28;

    /// <summary>Largest temporary file of one run.</summary>
    private const long DefaultDisk = 8L << 30;

    /// <summary>Free space that results never use.</summary>
    private const long ReservedSpace = 1L << 30;

    /// <summary>Bytes written between two checks of the free space.</summary>
    private const long CheckInterval = 64L << 20;

    /// <summary>Encoded size of the decoded pages.</summary>
    private const long CacheLimit = 4L << 20;

    /// <summary>Protects the pages in memory and the disposed state. Never held during file access.</summary>
    private readonly Lock _gate = new();

    /// <summary>Pages in memory.</summary>
    private readonly List<byte[]> _pages = [];

    /// <summary>Temporary file, or null while everything fits in memory.</summary>
    private FileStream? _file;

    /// <summary>Bytes in memory.</summary>
    private long _memory;

    /// <summary>Bytes in the file.</summary>
    private long _length;

    /// <summary>File size at which the free space is checked again.</summary>
    private long _checkAt;

    /// <summary>Largest file allowed by the latest check.</summary>
    private long _allowed;

    /// <summary>Whether the pages were released.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ResultStorage"/> class with the ordinary limits.</summary>
    internal ResultStorage()
        : this(DefaultDirectory, DefaultMemory, DefaultDisk)
    {
    }

    /// <summary>Gets the directory of temporary files. System temporary directories are often kept in memory, so they are only the last choice.</summary>
    internal static string DefaultDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            return Path.Combine(root.Length == 0 ? Path.GetTempPath() : root, "ReactiveDB", "results");
        }
    }

    /// <summary>Gets the decoded pages.</summary>
    internal PageCache Cache { get; } = new(CacheLimit);

    /// <summary>Gets the encoded bytes in memory.</summary>
    internal long MemoryBytes => Interlocked.Read(ref _memory);

    /// <summary>Gets the encoded bytes in the temporary file.</summary>
    internal long FileBytes => Interlocked.Read(ref _length);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _pages.Clear();
            _memory = 0;
        }

        // An unfinished read keeps the handle alive and then fails, so no reader can see another file.
        _file?.Dispose();
        Cache.Clear();
    }

    /// <summary>Deletes files left behind when the application or the computer stopped unexpectedly.</summary>
    /// <param name="directory">Directory of temporary files.</param>
    internal static void RemoveLeftovers(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(directory, $"*{Extension}", new EnumerationOptions { IgnoreInaccessible = true }))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Another running copy of the application owns the file.
                System.Diagnostics.Trace.TraceInformation($"Temporary file kept: {error.Message}");
            }
        }
    }

    /// <summary>Reports whether reading a page needs no file access.</summary>
    /// <param name="address">Page address.</param>
    /// <returns>Whether the page is in memory.</returns>
    internal static bool IsInMemory(long address) => address < 0;

    /// <summary>Explains a failed write.</summary>
    /// <param name="error">Failure of <see cref="Store"/>.</param>
    /// <returns>A phrase that can follow a number of rows.</returns>
    internal static string Explain(Exception error) =>
        error.HResult is DiskFull or NoSpace ? "temporary storage is full" : $"temporary storage failed ({error.Message.TrimEnd('.')})";

    /// <summary>Stores a page. Only one thread can call this method.</summary>
    /// <param name="page">Encoded rows.</param>
    /// <returns>The address of the page.</returns>
    /// <exception cref="IOException">The limit was reached or the disk is full. Earlier pages stay readable.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory cannot be written.</exception>
    internal long Store(ReadOnlySpan<byte> page)
    {
        if (_file is null && Volatile.Read(ref _memory) + page.Length <= memoryLimit)
        {
            var copy = page.ToArray();
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _pages.Add(copy);
                _ = Interlocked.Add(ref _memory, copy.Length);
                return ~(long)(_pages.Count - 1);
            }
        }

        var file = _file ?? Create();
        var address = Volatile.Read(ref _length);
        if (address + page.Length > Allowance(address))
        {
            throw new IOException("The temporary storage limit was reached.", DiskFull);
        }

        RandomAccess.Write(file.SafeFileHandle, page, address);
        _ = Interlocked.Add(ref _length, page.Length);
        return address;
    }

    /// <summary>Reads a page.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Its encoded bytes.</returns>
    /// <exception cref="ObjectDisposedException">The result was closed.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="EndOfStreamException">The file was shortened.</exception>
    internal byte[] Read(in ResultPage page)
    {
        SafeFileHandle handle;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsInMemory(page.Address))
            {
                return _pages[(int)~page.Address];
            }

            handle = _file!.SafeFileHandle;
        }

        var bytes = GC.AllocateUninitializedArray<byte>(page.Length);
        var received = 0;
        while (received < bytes.Length)
        {
            var count = RandomAccess.Read(handle, bytes.AsSpan(received), page.Address + received);
            if (count == 0)
            {
                throw new EndOfStreamException("The temporary file of this result was shortened.");
            }

            received += count;
        }

        return bytes;
    }

    /// <summary>Gets the largest file allowed now, checking the free space from time to time.</summary>
    /// <param name="length">Current file size.</param>
    /// <returns>Bytes.</returns>
    private long Allowance(long length)
    {
        if (length < _checkAt)
        {
            return _allowed;
        }

        _checkAt = length + CheckInterval;
        _allowed = Math.Min(diskLimit, length + FreeSpace());
        return _allowed;
    }

    /// <summary>Measures the space that results can still use.</summary>
    /// <returns>Bytes, or a very large number when the volume does not report its space.</returns>
    private long FreeSpace()
    {
        try
        {
            return Math.Max(0, new DriveInfo(directory).AvailableFreeSpace - ReservedSpace);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // Network paths have no drive. A full volume then stops the next write instead.
            return diskLimit;
        }
    }

    /// <summary>Creates a file that only this user can read and that disappears with its handle.</summary>
    /// <returns>The open file.</returns>
    /// <exception cref="ObjectDisposedException">The result was closed.</exception>
    private FileStream Create()
    {
        var path = Path.Combine(directory, $"{Environment.ProcessId}-{Guid.NewGuid():N}{Extension}");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = 0 };
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(directory);
            options.Options = FileOptions.DeleteOnClose | FileOptions.RandomAccess;
        }
        else
        {
            _ = Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var file = new FileStream(path, options);
        if (!OperatingSystem.IsWindows())
        {
            // The open handle keeps the data, so even a crash leaves nothing behind.
            File.Delete(path);
        }

        lock (_gate)
        {
            if (!_disposed)
            {
                _file = file;
                return file;
            }
        }

        file.Dispose();
        throw new ObjectDisposedException(nameof(ResultStorage));
    }
}
