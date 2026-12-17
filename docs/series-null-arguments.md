# Null series arguments

The range and generate_series table functions return zero rows when any bound or step is NULL. Output columns retain BIGINT metadata. Non-null signed integer bounds retain their existing inclusive or exclusive endpoint behavior.

Temporal arguments remain unsupported by the integral source binder.
