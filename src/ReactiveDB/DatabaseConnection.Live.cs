// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Connects explicit live database capabilities to SQL attachments.</summary>
public sealed partial class DatabaseConnection
{
    /// <summary>Host grants; access is serialized by the connection gate.</summary>
    private readonly Dictionary<string, SqlLiveDatabase> _liveDatabases = SqlSession.CreateRegistry<SqlLiveDatabase>();

    /// <summary>Registers a host capability for ATTACH 'live:name' AS alias (READ_ONLY).</summary>
    /// <param name="name">Connection-local capability name, never a connection string.</param>
    /// <param name="database">Borrowed read-only live readers.</param>
    /// <param name="cancellationToken">Registration cancellation.</param>
    /// <returns>The registration operation.</returns>
    public async ValueTask RegisterLiveDatabaseAsync(string name, SqlLiveDatabase database, CancellationToken cancellationToken)
    {
        SqlAttachmentCommand.ValidateAlias(name);
        ArgumentNullException.ThrowIfNull(database);
        await EnterAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _ = State;
            RequireIdle();
            _liveDatabases.Add(name, database);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Resolves a granted live capability before any file access.</summary>
    /// <param name="path">Attachment capability path.</param>
    /// <param name="readOnly">Explicit attachment mode.</param>
    /// <returns>A read-only handle, or null for an ordinary local path.</returns>
    /// <exception cref="NotSupportedException">The attachment requests remote writes.</exception>
    /// <exception cref="KeyNotFoundException">The host capability is not registered.</exception>
    private SqlAttachedDatabase? LiveAttachment(string path, bool readOnly)
    {
        if (!path.StartsWith("live:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!readOnly)
        {
            throw new NotSupportedException("Live database attachments require READ_ONLY; distributed transactions and remote writes are unsupported.");
        }

        const int prefixLength = 5;
        return _liveDatabases.TryGetValue(path[prefixLength..], out var database)
            ? new SqlAttachedDatabase(database)
            : throw new KeyNotFoundException("The live database capability is not registered.");
    }
}
