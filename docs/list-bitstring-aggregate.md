# List bit position aggregation

LIST_AGGREGATE and its aliases accept 'bitstring_agg' with optional inclusive minimum and maximum bounds. LIST_BITSTRING_AGG accepts the same bounds directly. Duplicate positions set one bit, null observations are ignored, and empty or null lists return null. Invalid bounds and out of range positions raise errors.
