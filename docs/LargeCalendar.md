# Large calendar units

DATE_PART and EXTRACT accept decade, century and millennium and their aliases. Named DECADE, CENTURY and MILLENNIUM functions use the same rules. Decades use the year divided by ten. Century and millennium ordinals begin at one, so year 2000 belongs to century 20 and millennium 2.

DATE_TRUNC uses multiples of ten, one hundred or one thousand years. DATE inputs retain their date representation and timestamps retain their kind. A boundary requiring year zero raises a format error because the supported temporal range starts at year one.

Aliases include decades, dec, decs, centuries, cent, c, millenniums, millennia, millenium, mil and mils.
