// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Copied text of a program that takes its time to hand it over.</summary>
/// <param name="text">Text.</param>
internal sealed class LateText(Task<string> text) : IAsyncDataTransfer, IAsyncDataTransferItem
{
    /// <inheritdoc cref="IAsyncDataTransfer.Formats"/>
    public IReadOnlyList<DataFormat> Formats { get; } = [DataFormat.Text];

    /// <inheritdoc/>
    public IReadOnlyList<IAsyncDataTransferItem> Items => [this];

    /// <inheritdoc/>
    public void Dispose()
    {
        // The test owns the text.
    }

    /// <inheritdoc/>
    public async Task<object?> TryGetRawAsync(DataFormat format) => await text;
}
