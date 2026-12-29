# Encrypted database files

A `DatabaseFile` can encrypt everything it stores. Encryption is optional. The application supplies the key when it opens the database, and ReactiveDB never reads a key from SQL text, a connection string or an environment variable. Databases opened without a key provider keep their existing formats and bytes.

```csharp
using System.Security.Cryptography;
using ReactiveDB;

// Load the key from a key service or a secret store. Never store it beside the database.
var wrappingKey = RandomNumberGenerator.GetBytes(DatabaseKeyRing.KeySize);
using var keys = new DatabaseKeyRing("orders-2026-01", wrappingKey);
CryptographicOperations.ZeroMemory(wrappingKey);

var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.dbrx");
var options = new DatabaseFileOptions { KeyProvider = keys };
await using var database = await DatabaseFile.OpenAsync(path, new DatabaseSchema(), options, CancellationToken.None);
await database.ExecuteSqlAsync("CREATE TABLE orders (id INTEGER PRIMARY KEY, customer VARCHAR)", CancellationToken.None);
await database.ExecuteSqlAsync("INSERT INTO orders VALUES (1, 'Ada')", CancellationToken.None);
await DatabaseBackup.WriteAsync(database.Current, $"{path}.backup", new DatabaseSchema(), keys, CancellationToken.None);

// Use a new wrapping key. The stored pages keep their bytes.
keys.Rotate("orders-2026-02", RandomNumberGenerator.GetBytes(DatabaseKeyRing.KeySize));
await database.RotateWrappingKeyAsync(CancellationToken.None);

// Use a new data key. All stored content is encrypted again.
await database.RotateDataKeyAsync(CancellationToken.None);
Console.WriteLine(database.EncryptionStatus);
```

## Keys

| Key | Created by | Stored | Purpose |
| --- | --- | --- | --- |
| Wrapping key, 32 bytes | The application | Never. The file names its identifier. | Protects the data key. |
| Data key, 32 random bytes | ReactiveDB | In the envelope, encrypted with the wrapping key | Source of the file keys. |
| File key, 32 bytes | Derived for each file with HKDF-SHA-256 | Never | Encrypts the pages of exactly one file. |

`DatabaseKeyRing` keeps wrapping keys in memory. Implement `IDatabaseKeyProvider` to use a key service. `CopyKeyAsync` receives the identifier stored in the file and writes the key to a buffer that ReactiveDB clears after use. ReactiveDB calls the provider only when it opens, backs up or restores a protected file and when it rotates a key, so an open database continues to work while a key service is offline.

The identifier is visible in the file. Do not put secret information in it. It can have at most 256 UTF-8 bytes.

ReactiveDB clears its copies of data keys with `CryptographicOperations.ZeroMemory` when the database closes and when a rotation replaces them. The application owns the keys in a `DatabaseKeyRing` and clears them with `Dispose`.

### Errors

| Situation | Result |
| --- | --- |
| Encrypted file, no provider | `DatabaseKeyException` |
| Plaintext or foreign file, provider supplied | `DatabaseKeyException`. ReactiveDB never opens a plaintext file when a key was demanded. |
| Unknown identifier, provider failure or wrong key | `DatabaseKeyException`. The original provider exception is not included, because it could contain key details. |
| Modified, truncated, moved or copied page or segment | `InvalidDataException` |
| File too short to identify, or with a damaged signature | `DatabaseKeyException` |
| Older ReactiveDB release | `InvalidDataException`: unsupported `RDBRX003` format version |

All pages of a file must authenticate before any content reaches the caller. Error messages contain no stored values and no key bytes.

## Files

ReactiveDB creates the following files. "Protected" means that the content is encrypted before it reaches the file system.

| File | Protection |
| --- | --- |
| Checkpoint `<database>`, in the JSON, `RDBPAGE1` and `RDBRX003` formats | Protected. This includes tables, indexes, sequences, views, names, statistics and all other catalog metadata. |
| Journal segments `<database>.wal/<version>.wal` | Protected. A plaintext segment is rejected. |
| Staged files `<file>.<random>.tmp` and `<file>.<random>.backup.tmp` beside a checkpoint, segment or backup | Protected from the first byte. |
| Backups and restored files | Protected. A backup without a provider is refused for a snapshot of an encrypted database. A restore copies the encrypted bytes. |
| Query temporary files `reactivedb-query-<random>/` for sorts, joins, groups and windows | Protected with a random key that exists only in memory. This applies to every catalog of a connection when one of them is encrypted. |
| Staging for `COPY ... TO` a remote location | Kept in memory. No local file is created. |
| `<database>.lock` | Empty. |
| Diagnostic log `reactive.log` | Not encrypted. It contains fixed event names, times, identifiers and counters, but no SQL text, values or keys. |
| `COPY ... TO` a local path, `EXPORT DATABASE`, `TableStorage` and Parquet, Arrow, CSV, JSON or spreadsheet writers | Not encrypted by this feature. These are exports that the application requests. Parquet has its own encryption option. |
| `ReactiveDB.Paged`, `ReactiveDB.Browser` and `ReactiveDB.Sync` storage | Not covered by this feature. |

SQL `ATTACH` has no way to supply a key and therefore cannot open an encrypted file. Open it with `DatabaseFile.OpenAsync` and pass the open database to `DatabaseConnection.AttachAsync`.

## Move an existing database

Encryption cannot be added to a file in place. Write an encrypted backup of the plaintext database to a new path, check it, change the application to the new path, and then remove the old file and its `.wal` directory. This example reads the key as Base64 text from standard input:

```csharp
using ReactiveDB;

var plainPath = args[0];
var encryptedPath = args[1];
var schema = new DatabaseSchema();
using var keys = new DatabaseKeyRing("orders-2026-01", Convert.FromBase64String(Console.ReadLine()!));

await using (var plain = await DatabaseFile.OpenAsync(plainPath, schema, CancellationToken.None))
{
    await DatabaseBackup.WriteAsync(plain.Current, encryptedPath, schema, keys, CancellationToken.None);
}

await DatabaseIntegrity.CheckAsync(encryptedPath, schema, keys, CancellationToken.None);
```

Deleting a file does not always remove its data from the storage device. Use storage that was encrypted from the start when this matters.

## Rotate keys

`RotateWrappingKeyAsync` encrypts the existing data key with the provider's current key. It copies the checkpoint behind the new envelope to a staged file and replaces the checkpoint with one rename. The pages and the journal do not change.

`RotateDataKeyAsync` creates a new data key and has two steps:

1. It publishes an envelope that contains the new and the previous data key. New commits use the new key from this moment.
2. It writes the current content to a new checkpoint generation under the new key. The new envelope contains only the new key. It then removes the covered journal segments and clears the previous key.

Readers, writers and pinned snapshots continue during both operations. A commit that was staged with a replaced key is encrypted again before it is published. Checkpoints and rotations wait for each other.

An interruption leaves the file before or after one of the renames, and each of these states opens normally. If a data key rotation stopped between the two steps, `EncryptionStatus.RotationPending` is true and the previous data key is still in use for older content. Call `RotateDataKeyAsync` again. It finishes the first rotation and then rotates again. As with [other writes](durability.md#indeterminate-outcomes), a failed directory flush after a rename makes the open handle refuse writes until the database is opened again.

Choose the operation by its purpose:

- Use `RotateWrappingKeyAsync` for scheduled changes of the wrapping key. Someone who has the old wrapping key and an old copy of the file can still get the data key and read that copy, and could read later files that use the same data key.
- Use `RotateDataKeyAsync` when a wrapping key or data key may be known to someone else.

Backups keep their own data key and envelope. Keep an old wrapping key until no backup needs it. Then remove it with `DatabaseKeyRing.Remove`.

## Format

An encrypted checkpoint starts with one 16 KiB header page. It uses the `RDBRX003` signature with major version 4, so releases that do not support encryption report an unknown version. The header contains:

| Field | Bound to every page |
| --- | --- |
| Signature, version, page size, content revision | Yes |
| Database identity, file role, generation, content length, content format | Yes |
| Data key identity and 32-byte random salt | Yes |
| SHA-256 checksum, which detects accidental damage before a key is requested | No |
| Envelope: version, wrapping key identifier, revision, salt, nonce, tag, one or two data key identities and wrapped data keys | Authenticated by its own tag, together with the database identity |

The content follows in pages of at most 16 KiB. Each page contains a 12-byte nonce, the ciphertext and a 16-byte tag. `System.Security.Cryptography.AesGcm` encrypts it with a 256-bit key. The associated data is the bound header fields, the page number and the page length. A page therefore authenticates only at its own position, in its own file, database and generation. A journal segment has the same structure with a 160-byte header, no envelope, and the commit version as its generation.

Encrypted files are always written completely. `CheckpointFormat3Async` does not update an encrypted file in place, so it does not reuse unchanged pages and needs space for a second copy, as the other checkpoint formats do.

## Nonces

AES-GCM is safe only if no nonce is used twice with one key. ReactiveDB ensures this as follows:

1. Every file has its own key. HKDF derives it from the data key, a new 32-byte random salt and all bound header fields.
2. The nonce is the page number. One cipher object numbers the pages of one file and is discarded with it. An application cannot supply a nonce.
3. A file is written once, from the first page to the last. It is never appended to, updated or resumed.
4. A failed or repeated write starts a new file with a new salt. So does a write after a crash. No counter has to survive a crash.
5. Copies, restored backups and `RotateWrappingKeyAsync` keep the encrypted bytes. They do not encrypt anything. A database that continues from a copy uses new salts for its own files.
6. If the operating system cannot supply random bytes, the write fails before anything is encrypted.

The envelope uses a new random salt and nonce for each seal. A query temporary file has its own random key, and its nonce is the file position of the block, which only grows.

This argument depends on the random number generator of the operating system. A virtual machine that is resumed twice from one memory image can repeat random values if its operating system does not reseed. Do not resume the same memory image of a running writer more than once.

## Limits

- **Old versions.** Someone who can replace files can restore an older, complete and valid version of the database. They can also remove the newest journal segments. ReactiveDB cannot detect this without trusted state outside the files. Keep the last `Current.Version` in a trusted place and compare it after opening if this matters.
- **Copies.** A raw file copy or restored backup has the same database identity and data key as its source. A journal segment from one copy is accepted by another copy if it has the next version and follows the same commit. Call `RotateDataKeyAsync` after the copy separates from its source.
- **Visible information.** File names, sizes, times, the number of commits, the database identity, the generation, the content format and the key identifiers are visible.
- **Memory.** Tables, keys and buffers are plaintext in the memory of the process while the database is open. Crash dumps and swap files can contain them. The runtime can move or copy managed buffers other than the keys, so ReactiveDB cannot clear all plaintext.
- **Scope.** Encryption protects stored files. It does not control what SQL can read in an open database, and it does not replace access control for the files.
- **Loss.** ReactiveDB cannot recover a database whose wrapping key is lost.

## Cost

Medians on one Windows x64 computer with .NET 11, for a database with 20,000 rows (about 1 MB). Your results depend on the storage device and content.

| Operation | Not encrypted | Encrypted |
| --- | --- | --- |
| Commit one row | 13.4 ms | 13.7 ms |
| JSON checkpoint | 58 ms | 67 ms |
| `RDBPAGE1` checkpoint | 110 ms | 50 ms |
| `RDBRX003` checkpoint after a one-row update | 85 ms | 68 ms |
| Open | 57 ms | 51 ms |
| Sort 2,500 rows with temporary files | 445 ms | 469 ms |
| `RotateWrappingKeyAsync` | | 28 ms |
| `RotateDataKeyAsync` | | 64 ms |

Paged checkpoints are faster when encrypted because ReactiveDB writes encrypted files in blocks of up to 256 KiB instead of one page at a time. For a large database with few changes, an unencrypted `RDBRX003` checkpoint writes less, because it reuses unchanged pages in place. An encrypted checkpoint always writes the complete content.

An encrypted file is about 3% larger in this example. The smallest encrypted checkpoint is 48 KiB, and each journal segment grows by at least 188 bytes.

## Tests

`EncryptedStorageTests`, `EncryptedTamperingTests`, `EncryptedRotationTests`, `EncryptedTemporaryFileTests` and `DatabaseKeyRingTests` cover SEC-06. `ProcessRecoveryTests.RecoverAfterExitDuringKeyRotation` terminates a process during rotations. The packaged consumer runs `EncryptedStorageChecks` with Native AOT.
