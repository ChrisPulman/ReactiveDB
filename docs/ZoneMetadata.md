# Time-zone version metadata

ReactiveDB uses an embedded IANA time-zone database. The current build embeds
release `2025b`, independent of the host's time-zone data. Query the runtime
release with this VARCHAR function.

```sql
SELECT timezone_version();
-- '2025b'
```

Ordinary checkpoints use `ReactiveDB/Checkpoint4` and journal records use
`ReactiveDB/WAL3`. [Generated columns](GeneratedColumns.md) select
`ReactiveDB/Checkpoint5` and `ReactiveDB/WAL4`. Each records the embedded
release as a string after its commit identity GUID fields and before its
entries. This includes backups created by serializing a snapshot. A byte-copy backup
retains the original payload and its version.

Recovery requires a valid release field in these formats. A missing, malformed
or mismatched release raises `InvalidDataException`. Matching is
exact, including case. This prevents the current runtime from silently
replaying these payloads with different embedded zone rules. Before the first write, upgrade all readers and keep a copy of the checkpoint
and its complete journal together. Older releases reject the new formats.

Earlier supported checkpoint and journal formats remain readable. They have
no recorded time-zone release, so their provenance is unknown. Reopening one
does not establish which zone data produced prior values. A later new-format
serialization records the current runtime release. Earlier computations retain unknown provenance.

`timezone_version()` reports the running library's embedded release. See [time zone
conversions](timezone.md) for named-zone behavior and data regeneration.
