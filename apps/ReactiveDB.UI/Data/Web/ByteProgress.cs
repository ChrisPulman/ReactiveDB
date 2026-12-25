// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Adds the bytes of all parts, which can come from several threads, and shows the sum.</summary>
/// <param name="progress">Receives the text and fraction.</param>
/// <param name="total">Expected bytes.</param>
internal sealed class ByteProgress(IProgress<WorkProgress> progress, long total) : IProgress<long>
{
    /// <summary>Bytes so far.</summary>
    private long _sum;

    /// <inheritdoc/>
    public void Report(long value)
    {
        var sum = Interlocked.Add(ref _sum, value);
        progress.Report(new($"{StatusText.Size(sum)} of {StatusText.Size(total)}", total == 0 ? null : Math.Clamp((double)sum / total, 0, 1)));
    }
}
