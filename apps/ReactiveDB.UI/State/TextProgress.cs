// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Shows progress described in words.</summary>
/// <param name="progress">Receives each description.</param>
internal sealed class TextProgress(IProgress<WorkProgress> progress) : IProgress<string>
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(string value) => progress.Report(new(value));
}
