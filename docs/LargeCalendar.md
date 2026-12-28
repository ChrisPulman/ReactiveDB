# Large calendar units

DATE_PART and EXTRACT accept decade, century and millennium and their aliases. Named DECADE, CENTURY and MILLENNIUM functions use the same rules. Decades use the year divided by ten. Century and millennium ordinals begin at one, so year 2000 belongs to century 20 and millennium 2.

ERA is 1 from year 1 and 0 for the years before it, also with `era(value)`. Times and intervals have no era, and DATE_TRUNC does not accept it.

```sql
SELECT era(DATE '2024-01-01') AS present, era(make_date(0, 12, 31)) AS before_year_one;
-- 1, 0
```

DATE_TRUNC uses multiples of ten, one hundred or one thousand years. DATE inputs retain their date representation and timestamps retain their kind. A boundary requiring year zero raises a format error because the supported temporal range starts at year one.

Aliases include decades, dec, decs, centuries, cent, c, millenniums, millennia, millenium, mil and mils.
