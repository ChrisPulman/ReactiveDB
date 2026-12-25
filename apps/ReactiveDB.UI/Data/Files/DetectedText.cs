// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>What the first lines of a text file tell about it.</summary>
/// <param name="Options">Options that suit the file.</param>
/// <param name="IsTable">Whether several fields were found, so that the file is more than plain text.</param>
internal sealed record DetectedText(TextOptions Options, bool IsTable);
