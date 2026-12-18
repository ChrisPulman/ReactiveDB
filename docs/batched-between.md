# Batched inclusive filtering

Use batches.WhereBetween(minimum, maximum, cancellationToken) on integer memory batches. Both bounds are inclusive; reversed bounds throw immediately. Source order and batch boundaries are preserved, including empty batches. Vector comparisons evaluate full lanes and scalar comparisons evaluate the tail.

Each output batch has fresh storage and remains valid when the source reuses its buffer after advancing. The source must keep each input valid until the consumer advances. Cancellation is checked before enumeration, between batches, and during filtering.
