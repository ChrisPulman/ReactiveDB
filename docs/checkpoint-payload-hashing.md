# Checkpoint payload hashing

Paged checkpoints hash whole images in bounded, cancellable batches during writing and verification. Small individual page checksums retain their direct SHA-256 path. The image digest, page framing, and persisted bytes remain compatible with existing files.
