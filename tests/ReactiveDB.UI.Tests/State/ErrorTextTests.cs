// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks messages for failures whose original text does not help the user.</summary>
public sealed class ErrorTextTests
{
    /// <summary>SQL Server CLR columns explain how to convert them, and other missing files keep their message.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsClrColumns()
    {
        await Assert.That(ErrorText.For(new FileNotFoundException("Cannot load assembly 'Microsoft.SqlServer.Types, Version=10.0.0.0'."))).Contains("ToString()");
        await Assert.That(ErrorText.For(new FileNotFoundException("missing.csv"))).IsEqualTo("missing.csv");
    }
}
