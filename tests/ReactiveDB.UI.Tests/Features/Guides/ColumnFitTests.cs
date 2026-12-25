// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Features.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Verifies which columns are suggested for totals.</summary>
public sealed class ColumnFitTests
{
    /// <summary>Keys, positions and years are numbers that nobody adds up.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="expected">Whether the column can hold an amount.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("price", true)]
    [Arguments("plate", true)]
    [Arguments("flat", true)]
    [Arguments("id", false)]
    [Arguments("store_id", false)]
    [Arguments("CustomerId", false)]
    [Arguments("lat", false)]
    [Arguments("Longitude", false)]
    [Arguments("home_lng", false)]
    [Arguments("birth year", false)]
    public async Task AmountsAreTold(string name, bool expected) => await Assert.That(ColumnFit.IsAmount(name)).IsEqualTo(expected);
}
