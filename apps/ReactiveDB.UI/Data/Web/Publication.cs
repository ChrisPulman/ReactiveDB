// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Uploads a file and then a manifest that tells readers that it is complete.</summary>
/// <param name="Path">Local file.</param>
/// <param name="Data">New address of the file.</param>
/// <param name="Manifest">New address of the manifest.</param>
internal sealed record Publication(string Path, Uri Data, Uri Manifest)
{
    /// <summary>Advice for the next attempt, because the server never replaces a file.</summary>
    private const string UseNew = "Use new addresses for the next attempt.";

    /// <summary>Time that the library gives an upload.</summary>
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(30);

    /// <summary>Uploads the file, and finds out what happened when the answer of the server was lost.</summary>
    /// <param name="progress">Receives the bytes.</param>
    /// <param name="cancellationToken">Stops the upload.</param>
    /// <returns>The size of the published file.</returns>
    /// <exception cref="InputException">The file was not published, or nobody can tell. The message explains it.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    internal async Task<long> RunAsync(IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        // Other programs cannot change the file while it is sent.
        await using var file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.Asynchronous);
        var length = file.Length;
        progress.Report(new("Checking the addresses"));
        var isFree = await IsFreeAsync(cancellationToken).ConfigureAwait(false);
        var started = TimeProvider.System.GetTimestamp();
        try
        {
            await using var content = new SentStream(file, new ByteProgress(progress, length));
            await HttpObject.PublishAsync(Data, Manifest, content, length, cancellationToken).ConfigureAwait(false);
            return length;
        }
        catch (InvalidDataException)
        {
            progress.Report(new("Finding out what the server has stored"));
            var isLate = TimeProvider.System.GetElapsedTime(started) >= TimeLimit;
            return isFree && await IsCompleteAsync(length, cancellationToken).ConfigureAwait(false)
                ? length
                : throw new InputException(await ExplainAsync(isFree, isLate, cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (file.Position != 0)
        {
            throw new InputException($"Canceled. The server may have stored the file already. Readers who use the manifest see it only when the manifest was stored too. {UseNew}");
        }
    }

    /// <summary>Makes sure that nothing is at the addresses, as far as the server tells it.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether both are certainly free. A server that only accepts uploads does not tell it.</returns>
    /// <exception cref="InputException">There is a file already, or the server cannot be reached.</exception>
    private async Task<bool> IsFreeAsync(CancellationToken cancellationToken)
    {
        var isFree = true;
        foreach (var address in (Uri[])[Data, Manifest])
        {
            var answer = await WebProbe.AskAsync(address, cancellationToken).ConfigureAwait(false);
            if (answer.IsFound)
            {
                throw new InputException($"There is already a file at {WebAddress.Show(address)}. Published files are never replaced. Choose a new name.");
            }

            if (WebTrouble.OfConnection(answer, address) is { } problem)
            {
                throw new InputException($"{problem} Nothing was uploaded.");
            }

            isFree &= answer.IsMissing;
        }

        return isFree;
    }

    /// <summary>Reports whether the publication is complete although its confirmation was lost.</summary>
    /// <param name="length">Size of the file.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether readers can open the file with the manifest.</returns>
    private async Task<bool> IsCompleteAsync(long length, CancellationToken cancellationToken)
    {
        try
        {
            var published = await HttpObject.OpenPublishedAsync(Data, Manifest, Math.Max(1, length), cancellationToken).ConfigureAwait(false);
            return published.Length == length;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Explains what the server has after a failure.</summary>
    /// <param name="wasFree">Whether nothing was at the addresses before.</param>
    /// <param name="isLate">Whether the time for the upload was over.</param>
    /// <param name="cancellationToken">Stops asking.</param>
    /// <returns>Sentences for the user.</returns>
    private async Task<string> ExplainAsync(bool wasFree, bool isLate, CancellationToken cancellationToken)
    {
        var data = await WebProbe.AskAsync(Data, cancellationToken).ConfigureAwait(false);
        var manifest = await WebProbe.AskAsync(Manifest, cancellationToken).ConfigureAwait(false);
        var reason = isLate ? $"The upload needed more than {TimeLimit.TotalSeconds:N0} seconds, which is the limit. Use a smaller or compressed file, or a faster connection. " : string.Empty;
        return (data, manifest) switch
        {
            ({ IsMissing: true }, _) when isLate => $"{reason}Nothing was published.",
            ({ IsMissing: true }, _) => "The server did not accept the file, and nothing was published. Check that you may write there, and that a presigned address is still valid.",
            ({ IsFound: true, HasVersion: false }, { IsMissing: true }) when wasFree =>
                $"The file was stored, but this server does not tell its version. No manifest can be written without it, so readers do not see the file. You can remove {WebAddress.Show(Data)}.",
            ({ IsFound: true }, { IsMissing: true }) when wasFree =>
                $"{reason}The file was stored, but its manifest was not, so readers who use the manifest do not see it. {UseNew} You can remove {WebAddress.Show(Data)}.",
            _ => $"{reason}The server did not confirm the upload, and nobody can tell from here whether the file is there. Ask the owner of the storage before you repeat it. {UseNew}",
        };
    }
}
