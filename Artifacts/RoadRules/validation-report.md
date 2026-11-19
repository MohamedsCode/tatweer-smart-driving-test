Generated 2026-11-19 16:02. 0 failing check(s).

# Road-rules validation report

| Result | Check | Details |
|---|---|---|
| PASS | Lane geometry connected (segments meet nodes, all nodes reachable, lane boundaries ordered) | - |
| PASS | Pedestrian crossings connect footways, avoid the 60 km/h perimeter and junction interiors, no duplicates | - |
| PASS | Traffic lights have controlled approaches, heads per approach, heads face approaching traffic | - |
| PASS | Stop signs/lines: valid stop line on own (right-hand) carriageway, one controller per stop approach, no duplicates | - |
| PASS | Speed-limit signs match metadata, face traffic, cover every segment/direction, no conflicts or overlaps | - |
| PASS | Turn arrows/movements consistent with junction exits; solid approach lines valid | - |
| PASS | Junction control matches junction type (4-way signals, T minor-arm stop, no controls at plain bends) | - |
| PASS | Signal poles do not stand on carriageways (overhead heads and median refuges excepted) | - |

Counts: segments 32, nodes 21, approaches 48, crossings 48, speed signs 64, stop controllers 12, signal coordinators 13.

## Assumptions
VERIFIED (reported by Abu Dhabi Police / federal law coverage): posted speed limit is the enforced limit in Abu Dhabi (20 km/h buffer removed Aug 2018);
drivers must give way to pedestrians at designated crossings (Dh500, 6 black points); residential limits 20-40 km/h, school zones 30 km/h.
GUIDANCE (driver-training material, not statute): amber = stop if it is safe to do so; STOP sign = complete stop at the line, then proceed when clear.
DESIGN ASSUMPTIONS (training scenario, not claimed as actual Abu Dhabi values): simplified simulator speed zones per road class, minimum 60 km/h
(perimeter 80, inner ring 70, downtown boulevards 60, local distributors 60); split-phase signals (one approach at a time) with vehicle actuation and an exclusive pedestrian
phase; amber 3.0/3.5/4.0 s for 40/50/60 km/h; all-red 2 s; no turn on red (unverified for the UAE, so every signalled movement waits for green);
stop signs on minor arms of T junctions; mid-block crossings signalised on boulevards/inner ring and zebra only on local roads;
no at-grade crossings on the perimeter; player-aware signals (gameplay): a waiting player is served within 5 s unless pedestrians are crossing; penalty points are educational values, not official UAE test weights.
