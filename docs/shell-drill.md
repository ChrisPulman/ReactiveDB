# Command-line shell drill

This drill checks the published shell as an operator uses it: create a database, import, export, back up, restore,
interrupt an operation and open the result again. It was run on 29 December 2026 on Windows 11 x64 with SDK 11.0.101.
The [file transfer](#file-transfer) part was repeated on 30 December 2026 with a new publish. The drill was not run on
.NET 10, Linux or macOS. `ShellApplicationTests`, `ShellCommandTests`, `ShellImportTests` and `ShellTransferTests` test
the same commands inside the test process on every platform job.

```text
dotnet publish apps/ReactiveDB.Shell -c Release -f net11.0 --use-current-runtime -warnaserror -o <output>
```

The publish gave a Native AOT executable without warnings. All files were in a directory named `it's here`, so every
path had a space and an apostrophe. Each command used `-no-init`.

## Data

| Step | Command | Result |
| --- | --- | --- |
| Create | `shop.dbrx "CREATE TABLE notes (…); INSERT INTO notes VALUES (1, 'first'), (2, 'second')"` | Exit 0 |
| Import CSV | `.import --csv --header --create --schema '…' items.csv items` | 1,000 rows, with quotes, commas and `é` in the text |
| Import JSON Lines | `.import --jsonlines --append more.jsonl items` | 2 rows, one with nulls |
| Import a bad file | `.import --csv --header --append bad.csv items` | `Invalid value for column 'id'.`, 0 rows, exit 1. The valid row before the error was rolled back. |
| Reopen | `SELECT count(*), sum(price) FROM items` | 1,002 rows and 500757.50, as calculated from the files |
| Export CSV | `.mode csv`, `.headers on`, `.once items-out.csv` and a `SELECT` | 1,002 rows |
| Transfer without the option | `COPY` in both directions, `EXPORT DATABASE`, `IMPORT DATABASE` | Refused, exit 1, `InterchangeUnsupported: …` |
| Back up | `.backup shop-backup.dbrx`, then one more insert | File written. A second backup to the same name was refused. |
| Restore | `:memory:` session: `.restore shop-backup.dbrx`, `.backup restored.dbrx` | 1,002 items and 2 notes. The original still had 3 notes. |
| Damaged backup | One changed bit, then `.restore` and a direct open | Both: `Incomplete or corrupt ReactiveDB checkpoint or journal segment.`, exit 1 |
| Read-only | `-readonly shop.dbrx "INSERT …"` | Refused, exit 1 |

## File transfer

`shop.dbrx` had 1,002 items, 2 notes and a table `wide` with 1,024 texts of 70,000 characters. Each command except the
first refusals above used `-allow-files transfer`.

| Step | Command | Result |
| --- | --- | --- |
| Export a table | `COPY items TO 'items.parquet'` | Exit 0. A second run was refused because the file existed. |
| Export wide values | `COPY wide TO 'wide.parquet' (COMPRESSION zstd)` | Exit 0 |
| Export the database | `EXPORT DATABASE 'exported' (FORMAT parquet)` | Exit 0 |
| Import the database | `copy.dbrx "IMPORT DATABASE 'exported'"` | Exit 0. CSV output of all three tables was identical to the original. |
| Import single files | `COPY items FROM 'items.parquet'`, `COPY wide FROM 'wide.parquet'` | 1,002 rows and 71,680,000 characters |
| Other sessions | `COPY notes TO …` after `.open` and after `.restore` | Exit 0 |
| Read-only session | `-readonly`, one export and one import | Refused, exit 1 |
| Leave the folder | `../out`, `sub/../../out`, absolute paths outside, `../TRANSFER/out` and the folder in other letter case | Refused, exit 1, for all four statements |
| Links | A symbolic link and a junction in the folder, a linked file, and a folder that is a junction | Refused, exit 1. Nothing was read or written in the target. |
| Network path | `\\localhost\c$\out` | Refused, exit 1 |
| Invalid folder | No value, a missing folder, `C:\`, the option twice | Exit 2 |
| Value above the page limit | `COPY (SELECT repeat('x', 67108865) AS body) TO 'large.parquet'` | Exit 1. The message had the column and the limit. No file. |
| Forced end during `COPY TO` | Large gzip export to `killed.parquet` | No file with that name. One hidden `.tmp` file stayed in the folder and can be deleted. |

## Interruptions

The imported file had 399,990 rows. Each interrupted operation was still running when it was stopped.

| Interruption | Result after opening the file again |
| --- | --- |
| Forced end of the process during the import | The 2 rows from before the import. No temporary files. |
| Ctrl+C during the import | Exit 130 after 0.02 seconds, `import rolled back`, and the same 2 rows |
| Forced end during single inserts, each followed by `.print` | The last printed insert was 396. All 297 inserts from 100 to 396 were present, and no other. |
| Forced end during a backup of 1,500,000 rows | No file with the backup name, one `.backup.tmp` file. The original had all rows. A second `.backup` succeeded, and opening it removed the temporary file. |

## Findings

- **Corrected:** a rolled-back import did not say where it stopped. The message now has the number of records read.
- **Corrected:** the shell could not export or import Parquet files or a complete database. The option `-allow-files` now allows one folder.
- **Corrected:** an export of wide values gave a Parquet file that could not be imported. The writer now divides pages by size.
