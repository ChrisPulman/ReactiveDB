// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Collects texts that a server sends beside its results. Providers can raise them on any thread.</summary>
internal sealed class ProviderMessages
{
    /// <summary>Texts kept until they are taken, so that a loop with notices cannot exhaust memory.</summary>
    private const int Maximum = 200;

    /// <summary>Protects the texts.</summary>
    private readonly Lock _gate = new();

    /// <summary>Texts not taken yet.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>Number of texts received since the last take.</summary>
    private int _count;

    /// <summary>Adds one text.</summary>
    /// <param name="text">Server text.</param>
    internal void Add(string text)
    {
        lock (_gate)
        {
            _count++;
            if (_count > Maximum)
            {
                return;
            }

            if (_text.Length != 0)
            {
                _ = _text.Append('\n');
            }

            _ = _text.Append(text);
        }
    }

    /// <summary>Removes the collected texts.</summary>
    /// <returns>One text for each line, or null when there is none.</returns>
    internal string? Take()
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                return null;
            }

            if (_count > Maximum)
            {
                _ = _text.Append($"\n{_count - Maximum:N0} more messages are not shown.");
            }

            var text = _text.ToString();
            _ = _text.Clear();
            _count = 0;
            return text;
        }
    }
}
