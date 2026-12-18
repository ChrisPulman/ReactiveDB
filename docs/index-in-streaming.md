# Indexed IN scans

Nonunique single-column IN probes convert and deduplicate typed keys, then stream immutable owner groups from the captured table version. Every indexed row belongs to one group; updates replace membership together with the table version. No combined owner set is allocated. A single typed probe retains the direct group path. Missing and NULL probes yield no rows. Cancellation is checked before each probe and owner. LIMIT can stop enumeration before later groups are visited.

Without ORDER BY, row order is unspecified. Use an explicit ORDER BY for stable results, including with LIMIT.
