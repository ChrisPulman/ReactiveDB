// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the same function families as the packaged consumer.</summary>
public sealed class StringAliasAcceptanceTests
{
    /// <summary>Checks SQL types, CLR values and errors under each culture.</summary>
    /// <param name="culture">Culture name.</param>
    /// <returns>Matrix completion.</returns>
    [Test]
    [Arguments("en-US")]
    [Arguments("tr-TR")]
    public async Task CompareAliases(string culture)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        await Smoke.StringAliasMatrix.VerifyAsync(culture);
        await Assert.That(System.Globalization.CultureInfo.CurrentCulture).IsSameReferenceAs(previous);
    }
}
