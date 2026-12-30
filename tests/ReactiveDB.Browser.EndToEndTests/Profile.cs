// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Owns the profile directory of one browser.</summary>
internal sealed class Profile : IDisposable
{
    /// <summary>Owned directory.</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("reactivedb-profile-");

    /// <summary>Gets the absolute path.</summary>
    internal string Path => _directory.FullName;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _directory.Delete(true);
}
