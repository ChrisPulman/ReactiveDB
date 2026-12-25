// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>One version of a file on the test server.</summary>
/// <param name="Content">Bytes.</param>
/// <param name="Version">Text that names the version, with quotes.</param>
internal sealed record WebFile(byte[] Content, string Version);
