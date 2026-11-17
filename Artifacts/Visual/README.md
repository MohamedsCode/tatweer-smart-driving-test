# Visual refinement — before/after

Identical camera positions: `before/` vs `after/` (01–16 = city views, driver height 1.95 m; cockpit-1-ahead = driver's eye).

## Ten most primitive asset types (audit) and what changed
| # | Asset | Before | After |
|---|---|---|---|
| 1 | Lane paint | 12 cm raised boxes casting shadows | Flush markings (same positions) |
| 2 | Building masses | Sharp cubes, flat "sticker" windows | Chamfered corners, stone plinth, projecting cornice; window surrounds (head/sill/jambs) with recessed glass + transoms; pilasters and stone-clad ground storey on apartments; balcony posts and bottom rails |
| 3 | Palms | Sawtooth fronds, banded trunk | Slender swept leaflets in a V, alternating shades, flared trunk base, subtle leaf-scar rings |
| 4 | Shade trees | Faceted blob clusters | Inner canopy + 60–68 alpha-tested leaf cards (LOD0 only) for leafy, ragged silhouettes |
| 5 | Streetlights | Square mast, box arm, box lamp | Concrete base, tapered pole, curved outreach arm, slim LED luminaire (same 286 positions) |
| 6 | Curbs / sidewalks / junctions | No curb faces, paper-thin footway edges, sharp corners | Black/white curb faces with rounded nose, median curbs + end noses, footway edge faces, 44 rounded curb returns at junction corners (2 m at crossings, 7 m elsewhere) |
| 7 | Hedges | Plain boxes | Chamfered clipped profile with shaded sides |
| 8 | Parked cars | Extruded boxes | Rounded profiles, wheel arches, two-tone wheels, pillars, mirrors, grille, SUV roof rails |
| 9 | Median flowers / bougainvillea | Glossy blobs | Low groundcover + flower-tinted cards; bougainvillea with leafy core and bract cards |
| 10 | Surfaces | Flat colour | Plaster/stone relief via packed normals in the existing detail map (no extra texture sample), ground-contact shade on vertical surfaces |

Also: legacy direction signs given a green panel, border and posts. Road layout, lane geometry, stop lines, crossings, checkpoints, colliders: unchanged.

## Performance (analytic estimate along the real route; no headset available)
See `perf-estimate.md`. Avg ~360k / max ~446k visible triangles; max 534 renderers (before SRP-batcher savings).
Mesh GPU memory ~205 MB; CPU-readable copies cut from ~267 MB to ~14 MB (packed vertex format + non-readable meshes).
**Not measured on Quest 2.**
