// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded cleanup of Windows directories with delete-pending spill children.</summary>
public sealed class SpillDirectoryCleanupTests
{
    /// <summary>HRESULT for an access denial.</summary>
    private const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>HRESULT for a sharing violation.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>HRESULT for a directory with children, including Windows delete-pending entries.</summary>
    private const int DirectoryNotEmpty = unchecked((int)0x80070091);

    /// <summary>HRESULT for an unrelated disk failure.</summary>
    private const int DiskFull = unchecked((int)0x80070070);

    /// <summary>Owned directory passed to the injected operation.</summary>
    private const string SpillDirectory = "query-spill";

    /// <summary>Attempts needed when the first retry succeeds.</summary>
    private const int FirstRetry = 2;

    /// <summary>Retries delayed deletion and retains the original error if the directory stays blocked.</summary>
    /// <param name="result">Transient Windows HRESULT.</param>
    /// <param name="permanent">Whether the obstruction persists.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AccessDenied, false)]
    [Arguments(SharingViolation, false)]
    [Arguments(DirectoryNotEmpty, false)]
    [Arguments(AccessDenied, true)]
    [Arguments(SharingViolation, true)]
    [Arguments(DirectoryNotEmpty, true)]
    public async Task WindowsCleanupRetriesOnlyUntilSuccessOrBudget(int result, bool permanent)
    {
        var first = new IOException("Deletion is delayed.", result);
        var attempts = 0;
        var receivedPath = string.Empty;
        Action cleanup = () => FileReplacement.DeleteEmptyDirectory(SpillDirectory, true, Delete);
        if (permanent)
        {
            var thrown = await Assert.That(cleanup).Throws<IOException>();
            await Assert.That(thrown).IsSameReferenceAs(first);
            await Assert.That(attempts).IsGreaterThan(FirstRetry);
        }
        else
        {
            cleanup();
            await Assert.That(attempts).IsEqualTo(FirstRetry);
        }

        await Assert.That(receivedPath).IsEqualTo(SpillDirectory);

        void Delete(string path)
        {
            receivedPath = path;
            attempts++;
            if (attempts == 1)
            {
                throw first;
            }

            if (permanent)
            {
                throw new IOException("Still blocked.", DirectoryNotEmpty);
            }
        }
    }

    /// <summary>Propagates unrelated failures immediately, including an unrelated failure during retry.</summary>
    /// <param name="windows">Whether Windows retries are enabled.</param>
    /// <param name="result">Final filesystem failure.</param>
    /// <param name="failOnRetry">Whether an initial sharing violation precedes the final failure.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, AccessDenied, false)]
    [Arguments(false, SharingViolation, false)]
    [Arguments(false, DirectoryNotEmpty, false)]
    [Arguments(true, DiskFull, false)]
    [Arguments(true, DiskFull, true)]
    public async Task OtherCleanupFailuresAreNotRetried(bool windows, int result, bool failOnRetry)
    {
        var failure = new IOException("Cannot delete the directory.", result);
        var attempts = 0;
        var thrown = await Assert.That(() => FileReplacement.DeleteEmptyDirectory(SpillDirectory, windows, Delete)).Throws<IOException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(attempts).IsEqualTo(failOnRetry ? FirstRetry : 1);

        void Delete(string path)
        {
            _ = path;
            attempts++;
            if (failOnRetry && attempts == 1)
            {
                throw new IOException("Temporarily shared.", SharingViolation);
            }

            throw failure;
        }
    }

    /// <summary>Does not extend the rename policy to a nonempty destination directory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenameDoesNotRetryNonemptyDirectory()
    {
        var failure = new IOException("The destination is nonempty.", DirectoryNotEmpty);
        var attempts = 0;
        var thrown = await Assert.That(() => FileReplacement.Move(SpillDirectory, "destination", false, true, Move, CancellationToken.None)).Throws<IOException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(attempts).IsEqualTo(1);

        void Move(string source, string destination, bool overwrite)
        {
            _ = source;
            _ = destination;
            _ = overwrite;
            attempts++;
            throw failure;
        }
    }
}
