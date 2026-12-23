// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams consecutive provider results under a single session operation.</summary>
public sealed partial class RelationalSession
{
    /// <summary>Runs one command and retains the reader until completion or disposal.</summary>
    /// <typeparam name="T">Row payload.</typeparam>
    /// <param name="configure">Trusted command configuration.</param>
    /// <param name="parameters">Bound values.</param>
    /// <param name="project">Typed projection or null for detached dictionaries.</param>
    /// <param name="cancellationToken">Combined enumeration and operation cancellation.</param>
    /// <returns>Indexed rows in provider order.</returns>
    private async IAsyncEnumerable<RelationalResult<T>> StreamResultsAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<int, IDataRecord, T>? project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Enter();
        try
        {
            var command = _connection.CreateCommand();
            _pendingCommand = command;
            Bind(command, configure, parameters);
            CheckReading(cancellationToken);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            _pendingReader = reader;
            CheckReading(cancellationToken);
            var resultIndex = 0;
            while (true)
            {
                var names = project is null ? ResultNames(reader) : null;
                long rowIndex = 0;
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    CheckReading(cancellationToken);
                    var value = project is null
                        ? (T)await ReadValuesAsync(reader, names!, cancellationToken).ConfigureAwait(false)
                        : project(resultIndex, reader);
                    cancellationToken.ThrowIfCancellationRequested();
                    EnsureValid(true);
                    yield return new(resultIndex, rowIndex, value);
                    CheckReading(cancellationToken);
                    rowIndex = checked(rowIndex + 1);
                }

                CheckReading(cancellationToken);
                var more = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
                CheckReading(cancellationToken);
                if (!more)
                {
                    yield break;
                }

                resultIndex = checked(resultIndex + 1);
            }
        }
        finally
        {
            await ReleasePendingAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Stops a suspended or in-flight scan before accessing the provider again.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    private void CheckReading(CancellationToken token)
    {
        EnsureValid(false);
        token.ThrowIfCancellationRequested();
    }
}
