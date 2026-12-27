# Parquet encryption

ReactiveDB reads and writes Apache Parquet modular encryption using the .NET cryptography provider. An encrypted file can use an encrypted footer (`PARE`) or a signed plaintext footer (`PAR1`). The writer encrypts every physical column and can select a separate key for each leaf. The plaintext footer exposes the schema and ordinary footer metadata. It omits plaintext statistics for encrypted columns.

## Host keys and file identity

Supply a `ParquetKeyResolver` in `ParquetEncryptionReadOptions` and `ParquetEncryptionWriteOptions`. It receives opaque key retrieval metadata and returns a stable, host-owned 16-, 24-, or 32-byte AES key. Return null if the key is unavailable. A resolver can use an application keyring or key management service. Store opaque identifiers in `FooterKeyMetadata` and return identifiers from `ColumnKeyMetadata`, which receives the physical schema path. A null column selection uses the footer key. Keep the key bytes in the host and manage their lifetime there. ReactiveDB disposes its cipher instances and clears temporary copies of key material.

Set `AadPrefix` to an application-assigned file identity. Supply the expected identity when reading to bind the file to a particular version or partition. Set `StoreAadPrefix` to false when the identity must be supplied out of band. The file also carries a random identifier, and each authenticated module binds its kind and applicable row group, column, and data page ordinal. The format stores each ordinal in 16 bits, so an encrypted file holds at most 32,768 row groups and 32,768 physical columns. The writer raises `NotSupportedException` beyond either limit. Increase `ParquetWriteOptions.RowGroupSize` for a larger file. SQL `COPY` writes 1,024 rows in each group, so one encrypted `COPY` file holds at most 33,554,432 rows.

## Direct IO

Set `ParquetWriteOptions.Encryption` to write an encrypted file. `EncryptFooter` defaults to true and `Algorithm` defaults to `AesGcmV1`. Pass `ParquetEncryptionReadOptions` to `Parquet.ReadEncryptedAsync`. The overload that also accepts `ParquetReadLimits` applies the existing limits. The caller owns the seekable input and must keep its contents stable for the operation. `ReadSchemaAsync` with encryption options authenticates the footer before returning schema rows.

`AES_GCM_V1` authenticates encrypted page headers and bodies, column metadata, page indexes, and Bloom filters. A read scans those modules before it returns a row. Reader support includes files with explicitly plaintext columns. To verify the entire contents of a file with plaintext columns, supply an externally trusted `ExpectedFileSha256`.

`AES_GCM_CTR_V1` uses GCM for metadata and page headers and CTR for data and dictionary page bodies. Set `ExpectedFileSha256` to the 32-byte digest from a trusted manifest or other authenticated source before reading. Obtain the expected hash independently of the file being verified. ReactiveDB compares the digest of the entire file before decoding rows. The format details are in the [Apache Parquet encryption specification](https://parquet.apache.org/docs/file-format/data-pages/encryption/).

An unavailable key raises `ParquetKeyRequired`. A failed authentication raises `ParquetAuthenticationFailed`. A CTR read without a trusted digest raises `ParquetIntegrityRequired`. Errors omit resolver exception details, key bytes, and key metadata. The host is responsible for rotating keys across files and processes before reaching the GCM invocation limit.

## SQL

Register a profile on the database handle with `RegisterParquetEncryption(name, read, write)`. Each direction can be configured independently. SQL selects a profile using its registered name.

```sql
SELECT * FROM read_parquet('orders.parquet', encryption_config := 'orders');
COPY orders FROM 'orders.parquet' (FORMAT PARQUET, ENCRYPTION_CONFIG 'orders');
COPY orders TO 'orders.parquet' (FORMAT PARQUET, ENCRYPTION_CONFIG 'orders');
```

Encrypted SQL scans validate all encrypted modules before filtering rows. File access still uses the configured SQL file root and access policy.

## Arrow interoperability

Arrow IPC supports nested dictionary encoding through `ArrowNestedType.Dictionary`. Arrow IPC streams support replacement dictionaries and deltas where allowed by the format. Arrow IPC files support deltas. The optional Arrow C Stream interface is outside the provided feature set.
