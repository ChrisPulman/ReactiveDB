// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks standard write conflict exception constructors.</summary>
public sealed class WriteRetryExceptionTests
{
    /// <summary>Standard constructors retain messages and causes with default attempt metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StandardConstructorsPreserveExceptionDetails()
    {
        var empty = new DatabaseWriteConflictException();
        var message = new DatabaseWriteConflictException("conflict");
        var cause = new InvalidOperationException("cause");
        var nested = new DatabaseWriteConflictException("nested conflict", cause);
        await Assert.That(empty.Message).IsEqualTo("The database changed before the write attempt could be committed.");
        await Assert.That(message.Message).IsEqualTo("conflict");
        await Assert.That(nested.Message).IsEqualTo("nested conflict");
        await Assert.That(ReferenceEquals(nested.InnerException, cause)).IsTrue();
        foreach (var exception in new[] { empty, message, nested })
        {
            await Assert.That(exception.Attempt).IsEqualTo(default(DatabaseWriteAttempt));
            await Assert.That(exception.LatestVersion).IsEqualTo(0L);
        }
    }
}
