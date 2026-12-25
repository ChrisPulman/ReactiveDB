// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests;

/// <summary>A unique directory removed after a test.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    /// <summary>Gets the directory path.</summary>
    internal string Path { get; } = Directory.CreateTempSubdirectory("reactivedb-ui-").FullName;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Directory.Delete(Path, true);

    /// <summary>Creates a path inside the directory.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string File(string name) => System.IO.Path.Combine(Path, name);
}
