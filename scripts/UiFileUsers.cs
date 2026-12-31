// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ReactiveDB.Verification;

/// <summary>Finds the programs that Windows Installer would close, because they have a file open.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class UiFileUsers
{
    /// <summary>Asks the Restart Manager, which Windows Installer also asks. It closes nothing here.</summary>
    /// <param name="paths">The full paths of the files.</param>
    /// <returns>The process IDs and the names of the programs.</returns>
    /// <exception cref="Win32Exception">The Restart Manager reported an error.</exception>
    internal static (int Id, string Name)[] Read(string[] paths)
    {
        const int keyLength = 33;
        var key = stackalloc char[keyLength];
        Check(NativeMethods.StartSession(out var session, 0, key));
        try
        {
            Check(NativeMethods.RegisterResources(session, (uint)paths.Length, paths, 0, 0, 0, 0));
            return ReadPrograms(session);
        }
        finally
        {
            _ = NativeMethods.EndSession(session);
        }
    }

    /// <summary>Reads the programs of a session. Their number can grow between two calls.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The process IDs and the names of the programs.</returns>
    private static (int Id, string Name)[] ReadPrograms(uint session)
    {
        const int moreData = 234;

        // The structure RM_PROCESS_INFO has the process ID, its start time, the name with 256 characters, and more that is not needed.
        const int size = 668;
        const int nameStart = 12;
        const int nameEnd = nameStart + (256 * sizeof(char));
        var capacity = 1U;
        while (true)
        {
            var count = capacity;
            var buffer = new byte[checked((int)capacity * size)];
            int status;
            fixed (byte* programs = buffer)
            {
                status = NativeMethods.GetList(session, out capacity, ref count, programs, out _);
            }

            if (status == moreData)
            {
                continue;
            }

            Check(status);
            var found = new (int Id, string Name)[(int)count];
            for (var index = 0; index < found.Length; index++)
            {
                var program = buffer.AsSpan(index * size, size);
                var name = MemoryMarshal.Cast<byte, char>(program[nameStart..nameEnd]);
                found[index] = (MemoryMarshal.Read<int>(program), name[..name.IndexOf('\0')].ToString());
            }

            return found;
        }
    }

    /// <summary>Requires success.</summary>
    /// <param name="status">The result of a call.</param>
    /// <exception cref="Win32Exception">The call failed.</exception>
    private static void Check(int status)
    {
        if (status != 0)
        {
            throw new Win32Exception(status);
        }
    }

    /// <summary>The Restart Manager.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Starts a session.</summary>
        /// <param name="session">The session.</param>
        /// <param name="flags">Reserved.</param>
        /// <param name="key">The buffer for the key of the session.</param>
        /// <returns>Zero, or an error.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("rstrtmgr.dll", EntryPoint = "RmStartSession")]
        internal static partial int StartSession(out uint session, uint flags, char* key);

        /// <summary>Adds files to a session.</summary>
        /// <param name="session">The session.</param>
        /// <param name="fileCount">The number of files.</param>
        /// <param name="files">The full paths.</param>
        /// <param name="applicationCount">The number of applications.</param>
        /// <param name="applications">The applications.</param>
        /// <param name="serviceCount">The number of services.</param>
        /// <param name="services">The services.</param>
        /// <returns>Zero, or an error.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("rstrtmgr.dll", EntryPoint = "RmRegisterResources", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial int RegisterResources(uint session, uint fileCount, [In] string[] files, uint applicationCount, nint applications, uint serviceCount, nint services);

        /// <summary>Gets the programs that use the files of a session.</summary>
        /// <param name="session">The session.</param>
        /// <param name="needed">The number of programs.</param>
        /// <param name="count">The length of the buffer, then the number of programs in it.</param>
        /// <param name="programs">The buffer.</param>
        /// <param name="reasons">Why Windows would have to restart.</param>
        /// <returns>Zero, or an error.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("rstrtmgr.dll", EntryPoint = "RmGetList")]
        internal static partial int GetList(uint session, out uint needed, ref uint count, byte* programs, out uint reasons);

        /// <summary>Ends a session.</summary>
        /// <param name="session">The session.</param>
        /// <returns>Zero, or an error.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("rstrtmgr.dll", EntryPoint = "RmEndSession")]
        internal static partial int EndSession(uint session);
    }
}
