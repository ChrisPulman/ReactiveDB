// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Reads the parts of one version of a file, tries again after short interruptions, and recognizes a file that was changed meanwhile.</summary>
/// <param name="source">Version that is read.</param>
/// <param name="open">Asks for the version that the server has now. Its failure tells what is wrong.</param>
internal sealed class WebReader(HttpObject source, Func<CancellationToken, Task<HttpObject>> open)
{
    /// <summary>Largest part, which also is the size of the buffer.</summary>
    internal const int LargestPart = 4 * 1024 * 1024;

    /// <summary>First part.</summary>
    private const int FirstPart = 1024 * 1024;

    /// <summary>Smallest part, which also arrives over a very slow connection in time.</summary>
    private const int SmallestPart = 64 * 1024;

    /// <summary>Change of the size after a fast or slow part.</summary>
    private const int Factor = 2;

    /// <summary>Attempts to read a part.</summary>
    private const int Attempts = 6;

    /// <summary>A part that arrives in less time is followed by a larger one.</summary>
    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(1);

    /// <summary>A part that needs more time is followed by a smaller one, because each one must arrive within 30 seconds.</summary>
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(8);

    /// <summary>Wait between attempts.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(500);

    /// <summary>Size of the next part.</summary>
    private int _size = FirstPart;

    /// <summary>Gets the size of the file.</summary>
    internal long Length => source.Length;

    /// <summary>Reads the next part.</summary>
    /// <param name="position">First byte.</param>
    /// <param name="buffer">Receives the part.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Number of bytes, or zero at the end.</returns>
    /// <exception cref="InputException">The file was changed, or the connection was lost.</exception>
    internal async Task<int> ReadAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        using var pause = new PeriodicTimer(Pause);
        var attempt = 0;
        while (true)
        {
            attempt++;
            try
            {
                var started = TimeProvider.System.GetTimestamp();
                var count = await source.ReadAsync(position, buffer[..Math.Min(_size, buffer.Length)], cancellationToken).ConfigureAwait(false);
                Adapt(TimeProvider.System.GetElapsedTime(started));
                return count;
            }
            catch (InvalidDataException)
            {
                _size = Math.Max(SmallestPart, _size / Factor);
            }

            var problem = attempt == 1 ? string.Empty : await ExamineAsync(position, cancellationToken).ConfigureAwait(false);
            if (attempt == Attempts)
            {
                throw new InputException($"The download stopped at {StatusText.Size(position)} of {StatusText.Size(Length)}. {problem}");
            }

            _ = await pause.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Tries to read one byte.</summary>
    /// <param name="version">Version.</param>
    /// <param name="position">Position.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Whether the server sent it.</returns>
    private static async Task<bool> CanReadAsync(HttpObject version, long position, CancellationToken cancellationToken)
    {
        try
        {
            return await version.ReadAsync(position, new byte[1], cancellationToken).ConfigureAwait(false) == 1;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Selects the size of the next part.</summary>
    /// <param name="elapsed">Time that the latest part needed.</param>
    private void Adapt(TimeSpan elapsed)
    {
        if (elapsed < Fast)
        {
            _size = Math.Min(LargestPart, _size * Factor);
        }
        else if (elapsed > Slow)
        {
            _size = Math.Max(SmallestPart, _size / Factor);
        }
    }

    /// <summary>Finds out whether the version is gone or only the connection.</summary>
    /// <param name="position">Position that could not be read.</param>
    /// <param name="cancellationToken">Stops asking.</param>
    /// <returns>What is wrong with the connection or the server.</returns>
    /// <exception cref="InputException">The file was changed.</exception>
    private async Task<string> ExamineAsync(long position, CancellationToken cancellationToken)
    {
        HttpObject latest;
        try
        {
            latest = await open(cancellationToken).ConfigureAwait(false);
        }
        catch (InputException problem)
        {
            return problem.Message;
        }

        // The server answers again. When it only refuses the version that was started, that version does not exist any more.
        var isChanged = latest.Length != Length
            || (await CanReadAsync(latest, position, cancellationToken).ConfigureAwait(false) && !await CanReadAsync(source, position, cancellationToken).ConfigureAwait(false));
        return isChanged
            ? throw new InputException("The file on the server was changed while it was downloaded. Nothing was stored. Start again to get the new version.")
            : "The connection was interrupted several times. Try again later.";
    }
}
