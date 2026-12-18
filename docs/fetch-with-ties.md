# FETCH pagination

Use ORDER BY followed by FETCH FIRST or NEXT n ROWS WITH TIES to include all peers of the final selected row. OFFSET n ROWS is applied first. Ties compare every ordering key, with its null placement, and do not include internal source positions. FETCH FIRST n ROWS ONLY returns exactly the requested maximum. A zero count returns no rows. WITH TIES requires ordering; LIMIT cannot accompany FETCH.
