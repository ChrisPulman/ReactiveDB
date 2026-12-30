// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices.JavaScript;

if (!OperatingSystem.IsBrowser())
{
    throw new PlatformNotSupportedException("Run this sample in browser WebAssembly.");
}

// The page calls the exported methods of StorageSample and LinkSample after this import.
_ = await JSHost.ImportAsync("reactivedb-storage", "/reactivedb-storage.js", default);
