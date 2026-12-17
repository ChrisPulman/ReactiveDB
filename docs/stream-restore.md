# Stream restoration

DatabaseRestore.RestoreAsync accepts a readable caller-owned standalone checkpoint stream and publishes a new database after checksum, schema and SQL restoration validation. Streams need not support seeking. Transfers use a bounded buffer and a same-directory staging file. Existing destinations and journal sidecars are rejected under an exclusive database lease. Cancellation and failures remove the temporary checkpoint. Extensionless destinations receive .dbrx. The caller retains ownership of the input stream.
