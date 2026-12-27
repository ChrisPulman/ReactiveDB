// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace ReactiveDB.Browser;

/// <summary>Browser-only JavaScript imports.</summary>
[SupportedOSPlatform("browser")]
internal static partial class IndexedDbJavaScript
{
    /// <summary>Reads a base64 encoded checkpoint.</summary>
    /// <param name="name">Storage key.</param>
    /// <returns>The encoded image.</returns>
    [JSImport("readImage", "reactivedb-storage")]
    internal static partial Task<string> ReadImageAsync(string name);

    /// <summary>Publishes a base64 encoded checkpoint.</summary>
    /// <param name="name">Storage key.</param>
    /// <param name="checkpoint">Encoded image.</param>
    /// <returns>Publication completion.</returns>
    [JSImport("writeImage", "reactivedb-storage")]
    internal static partial Task WriteImageAsync(string name, string checkpoint);
}
