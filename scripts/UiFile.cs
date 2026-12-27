// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>One file of an application archive.</summary>
/// <param name="Name">The name in the archive, with forward slashes.</param>
/// <param name="Mode">The Unix permissions. ZIP archives do not carry them.</param>
/// <param name="Modified">The time of the last change.</param>
/// <param name="Content">The content.</param>
internal sealed record UiFile(string Name, UnixFileMode Mode, DateTimeOffset Modified, byte[] Content);
