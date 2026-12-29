// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.Verification;

/// <summary>Reads the tables of a Windows installer without installing it.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class UiInstallerDatabase : IDisposable
{
    /// <summary>The result of a successful call.</summary>
    private const uint Success = 0;

    /// <summary>The result after the last row.</summary>
    private const uint NoMoreItems = 259;

    /// <summary>The database.</summary>
    private readonly InstallerHandle _database;

    /// <summary>Initializes a new instance of the <see cref="UiInstallerDatabase"/> class.</summary>
    /// <param name="path">The installer.</param>
    internal UiInstallerDatabase(string path) => Check(NativeMethods.OpenDatabase(Path.GetFullPath(path), 0, out _database));

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _database.Dispose();

    /// <summary>Reads text columns.</summary>
    /// <param name="query">The query in the SQL of Windows Installer.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The rows.</returns>
    internal List<string[]> Read(string query, int columns)
    {
        var rows = new List<string[]>();
        Visit(query, record =>
        {
            var row = new string[columns];
            for (var column = 0; column < columns; column++)
            {
                row[column] = ReadText(record, (uint)column + 1);
            }

            rows.Add(row);
        });
        return rows;
    }

    /// <summary>Reads the first column of the only row as a stream.</summary>
    /// <param name="query">The query in the SQL of Windows Installer.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidDataException">There is no such row.</exception>
    internal byte[] ReadStream(string query)
    {
        byte[]? content = null;
        Visit(query, record =>
        {
            const int length = 65_536;
            using var output = new MemoryStream();
            var buffer = new byte[length];
            var read = (uint)length;
            while (read != 0)
            {
                read = length;
                Check(NativeMethods.RecordReadStream(record, 1, buffer, ref read));
                output.Write(buffer, 0, (int)read);
            }

            content = output.ToArray();
        });
        return content ?? throw new InvalidDataException($"The installer has no result for '{query}'.");
    }

    /// <summary>Reads the processor and the languages of the package.</summary>
    /// <returns>The template, such as <c>x64;0</c>.</returns>
    internal string ReadTemplate()
    {
        const uint template = 7;
        const int capacity = 256;
        Check(NativeMethods.GetSummaryInformation(_database, null, 0, out var summary));
        using (summary)
        {
            var text = new char[capacity];
            var length = (uint)capacity;
            Check(NativeMethods.GetSummaryProperty(summary, template, out _, out _, 0, text, ref length));
            return new(text, 0, (int)length);
        }
    }

    /// <summary>Reads a text column.</summary>
    /// <param name="record">The row.</param>
    /// <param name="column">The column, starting with one.</param>
    /// <returns>The text.</returns>
    private static string ReadText(InstallerHandle record, uint column)
    {
        const uint moreData = 234;
        var length = 0U;
        var probe = new char[1];
        var status = NativeMethods.RecordGetString(record, column, probe, ref length);
        if (status != moreData)
        {
            Check(status);
            return string.Empty;
        }

        length++;
        var text = new char[length];
        Check(NativeMethods.RecordGetString(record, column, text, ref length));
        return new(text, 0, (int)length);
    }

    /// <summary>Requires a successful call.</summary>
    /// <param name="status">The result.</param>
    /// <exception cref="InvalidDataException">The call failed.</exception>
    private static void Check(uint status)
    {
        if (status != Success)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Windows Installer cannot read the package (error {status})."));
        }
    }

    /// <summary>Runs a query and reads each row.</summary>
    /// <param name="query">The query.</param>
    /// <param name="visit">Receives each row.</param>
    private void Visit(string query, Action<InstallerHandle> visit)
    {
        Check(NativeMethods.OpenView(_database, query, out var view));
        using (view)
        {
            Check(NativeMethods.Execute(view, 0));
            while (true)
            {
                var status = NativeMethods.Fetch(view, out var record);
                using (record)
                {
                    if (status == NoMoreItems)
                    {
                        return;
                    }

                    Check(status);
                    visit(record);
                }
            }
        }
    }

    /// <summary>The functions of Windows Installer.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Opens a package.</summary>
        /// <param name="path">The package.</param>
        /// <param name="mode">Zero for reading.</param>
        /// <param name="database">Receives the database.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiOpenDatabaseW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial uint OpenDatabase(string path, nint mode, out InstallerHandle database);

        /// <summary>Prepares a query.</summary>
        /// <param name="database">The database.</param>
        /// <param name="query">The query.</param>
        /// <param name="view">Receives the view.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiDatabaseOpenViewW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial uint OpenView(InstallerHandle database, string query, out InstallerHandle view);

        /// <summary>Runs a query.</summary>
        /// <param name="view">The view.</param>
        /// <param name="parameters">Zero, because the queries have no parameters.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiViewExecute")]
        internal static partial uint Execute(InstallerHandle view, uint parameters);

        /// <summary>Reads the next row.</summary>
        /// <param name="view">The view.</param>
        /// <param name="record">Receives the row.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiViewFetch")]
        internal static partial uint Fetch(InstallerHandle view, out InstallerHandle record);

        /// <summary>Reads a text column.</summary>
        /// <param name="record">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="text">Receives the text.</param>
        /// <param name="length">The size of the buffer, and then the length of the text.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiRecordGetStringW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial uint RecordGetString(InstallerHandle record, uint column, [Out] char[] text, ref uint length);

        /// <summary>Reads the next part of a stream.</summary>
        /// <param name="record">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="data">Receives the content.</param>
        /// <param name="length">The size of the buffer, and then the length of the content.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiRecordReadStream")]
        internal static partial uint RecordReadStream(InstallerHandle record, uint column, [Out] byte[] data, ref uint length);

        /// <summary>Opens the description of a package.</summary>
        /// <param name="database">The database.</param>
        /// <param name="path">Nothing, because the database is open.</param>
        /// <param name="updates">Zero for reading.</param>
        /// <param name="summary">Receives the description.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiGetSummaryInformationW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial uint GetSummaryInformation(InstallerHandle database, string? path, uint updates, out InstallerHandle summary);

        /// <summary>Reads a property of the description.</summary>
        /// <param name="summary">The description.</param>
        /// <param name="property">The property.</param>
        /// <param name="type">Receives the type.</param>
        /// <param name="number">Receives a number.</param>
        /// <param name="time">Zero, because no time is needed.</param>
        /// <param name="text">Receives a text.</param>
        /// <param name="length">The size of the buffer, and then the length of the text.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiSummaryInfoGetPropertyW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial uint GetSummaryProperty(InstallerHandle summary, uint property, out uint type, out int number, nint time, [Out] char[] text, ref uint length);

        /// <summary>Closes a handle.</summary>
        /// <param name="handle">The handle.</param>
        /// <returns>The error code.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("msi.dll", EntryPoint = "MsiCloseHandle")]
        internal static partial uint CloseHandle(uint handle);
    }

    /// <summary>A handle of Windows Installer, which has 32 bits on every processor.</summary>
    private sealed class InstallerHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        /// <summary>Initializes a new instance of the <see cref="InstallerHandle"/> class.</summary>
        public InstallerHandle()
            : base(ownsHandle: true)
        {
        }

        /// <inheritdoc/>
        protected override bool ReleaseHandle() => NativeMethods.CloseHandle((uint)handle) == Success;
    }
}
