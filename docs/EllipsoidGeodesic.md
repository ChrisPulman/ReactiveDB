# Internal ellipsoidal geodesic distance

`EllipsoidGeodesic.Distance(ellipsoid, longitude1, latitude1, longitude2, latitude2)` returns the shortest surface distance in metres. Coordinates are explicitly longitude then geodetic latitude in degrees. Finite longitudes normalize modulo 360; latitude must be in [-90, 90]. Null ellipsoids, non-finite coordinates and invalid models throw argument exceptions.

`GeodesicEllipsoid.Wgs84` and `.Grs80` declare their own reference ellipsoids. The constructor accepts an equatorial radius in metres and flattening `(a-b)/a`; radius must be finite and positive, flattening must be finite in [0, 0.02]. This range covers terrestrial oblate reference ellipsoids and spheres. Prolate and more extreme ellipsoids are explicitly rejected.

The implementation maps geodetic latitude to reduced latitude on the auxiliary sphere. It brackets the initial azimuth over [0, pi] after endpoint symmetry reduction, and numerically evaluates the exact distance and rationalized longitude-correction integrals with sixteen-point Gauss-Legendre quadrature. Fixed binary64 bisection avoids the convergence failure of fixed-point inverse iterations near antipodes. Coincident points, poles, equators, meridians and exact antipodes have explicit ellipsoidal solutions. Coordinate boundary classification uses an angular tolerance of 1e-14 degrees (below two nanometres for terrestrial models). There is no spherical approximation or fallback. All implementation is internal pure C#, with no geometry types, native libraries, reflection or SQL registration.

Tests use independent published reference distances, including twenty global reference vectors, Wellington–Salamanca and difficult near-antipodal/polar regressions. Full-precision vectors are checked within 0.00001 metre; references published only to millimetres use 0.00051 metre. Endpoints are reversed and longitudes rotated to verify invariance. Benchmarks return the computed distance for ordinary and near-antipodal routes.

References:

- [Karney, Algorithms for geodesics (2013)](https://doi.org/10.1007/s00190-012-0578-z): auxiliary-sphere equations and inverse-geodesic symmetry.
- [Independent inverse-geodesic reference vectors and regressions](https://github.com/geographiclib/geographiclib-python/blob/main/geographiclib/test/test_geodesic.py).
- [Wellington–Salamanca worked example](https://geographiclib.sourceforge.io/html/python/examples.html).
- [GRS 80 independent quadrant reference](https://www.mygeodesy.id.au/documents/MATLAB%20function%20refval.pdf).
