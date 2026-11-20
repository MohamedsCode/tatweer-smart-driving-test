using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static partial class WorldBuilder
{
    enum District { Downtown, Business, Waterfront, VillasSW, VillasSE, Neighbourhood, OuterNorth, OuterSouth, OuterEast, OuterWest }

    static readonly List<Vector3> mosques = new List<Vector3>();
    static readonly List<Vector3> petrolStations = new List<Vector3>();

    static District DistrictAt(Vector3 p)
    {
        float ang = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
        if (ang < 0) ang += 360;
        if (InnerEllipse(p) < 1) return District.Downtown;
        if (Ellipse(p) < 1.0f)
        {
            if (ang >= 50 && ang < 130) return District.Business;
            if (ang >= 130 && ang < 215) return District.Waterfront;
            if (ang >= 215 && ang < 280) return District.VillasSW;
            if (ang >= 280 && ang < 335) return District.VillasSE;
            return District.Neighbourhood;
        }
        if (ang >= 45 && ang < 135) return District.OuterNorth;
        if (ang >= 135 && ang < 225) return District.OuterWest;
        if (ang >= 225 && ang < 320) return District.OuterSouth;
        return District.OuterEast;
    }

    struct LotPlan { public string Kind; public float W, D; public int MinF, MaxF; }

    static LotPlan Plan(string kind, Rng r, int minF = 0, int maxF = 0)
    {
        switch (kind)
        {
            case "villa": return new LotPlan { Kind = kind, W = r.Range(26, 34), D = r.Range(32, 40) };
            case "apt": case "aptshops": return new LotPlan { Kind = kind, W = r.Range(26, 40), D = r.Range(34, 42), MinF = minF, MaxF = maxF };
            case "office": return new LotPlan { Kind = kind, W = r.Range(42, 56), D = r.Range(50, 62), MinF = minF, MaxF = maxF };
            case "parade": return new LotPlan { Kind = kind, W = r.Range(40, 60), D = r.Range(34, 40) };
            case "mosque": return new LotPlan { Kind = kind, W = 40, D = 46 };
            case "petrol": return new LotPlan { Kind = kind, W = 46, D = 40 };
            default: return new LotPlan { Kind = "park", W = r.Range(34, 52), D = r.Range(34, 48) };
        }
    }

    static LotPlan ChooseLot(Vector3 p, Rng r, bool frontage, float hw)
    {
        var d = DistrictAt(p);
        float v = r.V;
        bool mosqueOk = !mosques.Any(m => Vector3.Distance(m, p) < 260);
        bool petrolOk = frontage && hw >= 10 && !petrolStations.Any(m => Vector3.Distance(m, p) < 500);
        if (mosqueOk && v < .05f && d != District.Business && d != District.OuterNorth) return Plan("mosque", r);
        if (petrolOk && v > .965f && (d == District.Neighbourhood || d == District.OuterEast || d == District.OuterSouth || d == District.VillasSE)) return Plan("petrol", r);
        if (!frontage && v > .94f) return Plan("park", r);
        float u = r.V;
        switch (d)
        {
            case District.Downtown:
                if (u < .62f) return Plan("aptshops", r, 6, 12);
                if (u < .82f) return Plan("office", r, 10, 20);
                return Plan("parade", r);
            case District.Business:
                if (u < .45f) return Plan("office", r, 14, 34);
                if (u < .9f) return Plan("aptshops", r, 8, 16);
                return Plan("parade", r);
            case District.Waterfront:
                if (u < .5f) return Plan("apt", r, 10, 22);
                if (u < .85f) return Plan("office", r, 12, 28);
                return Plan("aptshops", r, 6, 10);
            case District.VillasSW:
            case District.VillasSE:
            case District.OuterSouth:
                if (frontage && hw >= 10 && u > .9f) return Plan("parade", r);
                return Plan("villa", r);
            case District.Neighbourhood:
            case District.OuterEast:
                if (u < .42f) return Plan("aptshops", r, 4, 7);
                if (u < .7f) return Plan("villa", r);
                if (u < .85f) return Plan("parade", r);
                return Plan("apt", r, 3, 6);
            case District.OuterNorth:
                if (u < .4f) return Plan("office", r, 10, 24);
                return Plan("aptshops", r, 8, 14);
            default:
                if (u < .6f) return Plan("apt", r, 8, 18);
                return Plan("villa", r);
        }
    }

    static bool InFullDetailZone(Vector3 c, float w, float d) => Ellipse(c) < 1.45f && c.x - Mathf.Max(w, d) / 2 > -462;

    static bool TryPlace(LotPlan lp, Vector3 c, float yaw, int seed)
    {
        if (!InFullDetailZone(c, lp.W, lp.D) || !RectFree(c, lp.W, lp.D, yaw)) return false;
        if (lp.Kind == "mosque") mosques.Add(c);
        if (lp.Kind == "petrol") petrolStations.Add(c);
        float W = lp.W, D = lp.D; int mn = lp.MinF, mx = lp.MaxF;
        Action<G> gen;
        switch (lp.Kind)
        {
            // Blender architecture kit first (Abu Dhabi archetypes); the procedural builders remain the fallback
            // (towers above 12 storeys, or no kit imported).
            case "villa": gen = g => { if (!KitVilla(g, W, D, seed)) Villa(g, W, D, seed); }; break;
            case "apt": gen = g => { if (!KitApartment(g, W, D, mn, mx, false, seed)) Apartment(g, W, D, mn, mx, false, seed); }; break;
            case "aptshops": gen = g => { if (!KitApartment(g, W, D, mn, mx, true, seed)) Apartment(g, W, D, mn, mx, true, seed); }; break;
            case "office": gen = g => { if (!KitOffice(g, W, D, mn, mx, seed)) Office(g, W, D, mn, mx, seed); }; break;
            case "parade": gen = g => { if (!KitParade(g, W, D, seed)) ShopParade(g, W, D, seed); }; break;
            case "mosque": gen = g => { if (!KitMosque(g, W, D, seed)) Mosque(g, W, D, seed); }; break;
            case "petrol": gen = g => { if (!KitPetrol(g, W, D, seed)) PetrolStation(g, W, D, seed); }; break;
            default: gen = g => Park(g, W, D, seed, false); break;
        }
        Emit(c, yaw, gen);
        MarkRect(c, W + 2, D + 2, yaw, 3);
        return true;
    }

    // ------------------------------------------------------------------ landmarks
    static bool TryLandmark(string name, Vector3 desired, float w, float d, Action<G> gen, float d0 = 260, float d1 = 1400, float d2 = 3000)
    {
        for (float rad = 0; rad <= 70; rad += 10)
            for (int k = 0; k < (rad == 0 ? 1 : 12); k++)
            {
                float a = k * Mathf.PI * 2 / 12;
                Vector3 c = desired + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rad;
                NearestRoad(c, out var q, out _, out _);
                Vector3 to = q - c; to.y = 0;
                float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                if (!RectFree(c, w, d, yaw)) continue;
                Emit(c, yaw, gen, SpecialCell(name, Mathf.Max(w, d), d0, d1, d2));
                MarkRect(c, w + 4, d + 4, yaw, 3);
                return true;
            }
        Count("Landmark placement failed: " + name);
        return false;
    }

    static void PlaceLandmarks()
    {
        TryLandmark("Landmark heritage fort", new Vector3(-95, 0, -95), 76, 76, g => Fort(g, 76, 76));
        TryLandmark("Landmark round headquarters", new Vector3(100, 0, 290), 72, 52, g => { if (!KitRoundHQ(g, 72, 52)) CoinTower(g, 72, 52); }, 300, 2000, 3500);
        TryLandmark("Landmark leaning tower", new Vector3(-75, 0, 290), 52, 52, g => LeaningTower(g, 52, 52), 300, 2000, 3500);
        TryLandmark("Landmark grand mosque", new Vector3(560, 0, -470), 176, 166, g => GrandMosque(g, 176, 166), 400, 2400, 4000);
        TryLandmark("Park neighbourhood", new Vector3(100, 0, -262), 80, 66, g => Park(g, 80, 66, 77, true), 220, 700, 1200);
        TryLandmark("Park downtown", new Vector3(95, 0, -95), 66, 66, g => Park(g, 66, 66, 78, true), 220, 700, 1200);
    }

    // ------------------------------------------------------------------ frontage along every road (both sides)
    static void PlaceFrontage()
    {
        int ri = 0;
        foreach (var road in roads)
        {
            ri++;
            foreach (int side in new[] { -1, 1 })
            {
                float t = 6;
                while (t < road.Len - 6)
                {
                    road.PointAt(t, out var p0, out var tan0);
                    Vector3 n0 = Vector3.Cross(Vector3.up, tan0) * side;
                    var r = new Rng(Hash(p0.x, p0.z, ri * 7 + side));
                    var lp = ChooseLot(p0 + n0 * (road.HW + 25), r, true, road.HW);
                    float tc = t + lp.W / 2;
                    if (tc > road.Len) break;
                    road.PointAt(tc, out var p, out var tan);
                    Vector3 n = Vector3.Cross(Vector3.up, tan) * side;
                    bool placed = false;
                    for (float extra = 0; extra <= 6 && !placed; extra += 3)
                    {
                        Vector3 c = p + n * (road.HW + 9.8f + extra + lp.D / 2);
                        float yaw = Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg;
                        placed = TryPlace(lp, c, yaw, r.Int(0, 1 << 30));
                    }
                    if (!placed && lp.Kind != "villa" && lp.Kind != "park")
                    {
                        // Fall back to a smaller plot so frontages stay continuous.
                        var small = Plan(DistrictAt(p).ToString().Contains("Villa") || DistrictAt(p) == District.OuterSouth ? "villa" : "apt", r, 3, 6);
                        Vector3 c = p + n * (road.HW + 9.8f + small.D / 2);
                        placed = TryPlace(small, c, Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg, r.Int(0, 1 << 30));
                        if (placed) lp = small;
                    }
                    t += placed ? lp.W + r.Range(1.5f, 4f) : 4;
                }
            }
        }
    }

    // ------------------------------------------------------------------ back rows: fill remaining plots, nearest-to-road first
    static void PlaceInterior()
    {
        var cands = new List<KeyValuePair<float, Vector3>>();
        for (float x = -700; x <= 700; x += 6)
            for (float z = -620; z <= 620; z += 6)
            {
                var p = new Vector3(x, 0, z);
                if (Ellipse(p) > 1.45f || x < -455 || GetG(p) != 0) continue;
                cands.Add(new KeyValuePair<float, Vector3>(RoadClearance(p), p));
            }
        var leftovers = new List<Vector3>();
        foreach (var kv in cands.OrderBy(k => k.Key))
        {
            var p = kv.Value;
            if (GetG(p) != 0) continue;
            NearestRoad(p, out var q, out _, out var hw);
            Vector3 to = q - p; to.y = 0; to.Normalize();
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            var r = new Rng(Hash(p.x, p.z, 99));
            var lp = ChooseLot(p, r, false, hw);
            bool done = false;
            for (int attempt = 0; attempt < 3 && !done; attempt++)
            {
                Vector3 c = p - to * (lp.D / 2 - 1);
                done = TryPlace(lp, c, yaw, r.Int(0, 1 << 30));
                lp.W *= .85f; lp.D *= .9f;
                if (lp.W < 22 || lp.D < 30) break;
            }
            if (!done) leftovers.Add(p);
        }
        // Second pass: smaller plots where nothing larger fitted, so blocks stay full instead of bare sand.
        foreach (var p in leftovers)
        {
            if (GetG(p) != 0) continue;
            NearestRoad(p, out var q, out _, out _);
            Vector3 to = q - p; to.y = 0; to.Normalize();
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            var r = new Rng(Hash(p.x, p.z, 101));
            var d = DistrictAt(p);
            bool villaArea = d == District.VillasSW || d == District.VillasSE || d == District.OuterSouth || d == District.Neighbourhood;
            var fallbacks = new[] {
                villaArea ? new LotPlan { Kind = "villa", W = 24, D = 30 } : new LotPlan { Kind = "apt", W = 24, D = 31, MinF = 3, MaxF = 8 },
                new LotPlan { Kind = "park", W = 22, D = 22 } };
            bool done = false;
            foreach (var fb in fallbacks)
                foreach (float rot in new[] { 0f, 90f })
                    if (!done) done = TryPlace(fb, p - to * (fb.D / 2 - 1), yaw + rot, r.Int(0, 1 << 30));
        }
    }

    // ------------------------------------------------------------------ roadside verges: trees, lawns, hedges, bus shelters
    static void PlantRoadsides()
    {
        int ri = 0;
        foreach (var road in roads)
        {
            ri++;
            bool boulevard = road.HW >= 10;
            float spacing = boulevard ? 11 : 13;
            foreach (int side in new[] { -1, 1 })
            {
                for (float t = 8; t < road.Len - 8; t += spacing)
                {
                    road.PointAt(t, out var c, out var tan);
                    Vector3 n = Vector3.Cross(Vector3.up, tan) * side;
                    Vector3 p = c + n * (road.HW + 6.6f);
                    float along = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg;
                    if (GetG(p) != 1) continue;
                    if (NodeDistance(p) < 22 || NearCrossing(p, 7)) continue;
                    int seed = Hash(p.x, p.z, ri);
                    var r = new Rng(seed);
                    var d = DistrictAt(p);
                    bool villas = d == District.VillasSW || d == District.VillasSE || d == District.OuterSouth;
                    // Groundcover lawn strip.
                    Emit(p, along, g => LawnPatch(g, Vector3.zero, 4.2f, spacing + .2f, 0, .16f));
                    if (lamps.Any(l => (l - p).sqrMagnitude < 16)) continue;
                    // Bus shelters are placed by PlaceBusStops() beside mid-block crossings.
                    int k = Mathf.RoundToInt(t / spacing);
                    Emit(p, 0, g =>
                    {
                        var rr = new Rng(seed);
                        if (boulevard)
                        {
                            if (k % 4 == 3) GhafTree(g, Vector3.zero, rr.Range(.9f, 1.1f), seed, true);
                            else DatePalm(g, Vector3.zero, rr.Range(6.5f, 9f), seed, true);
                        }
                        else if (villas)
                        {
                            if (k % 3 == 0) DatePalm(g, Vector3.zero, rr.Range(6, 8), seed, true);
                            else if (k % 3 == 1) NeemTree(g, Vector3.zero, rr.Range(.9f, 1.15f), seed, true);
                            else GhafTree(g, Vector3.zero, rr.Range(.85f, 1.1f), seed, true);
                        }
                        else
                        {
                            if (k % 2 == 0) DatePalm(g, Vector3.zero, rr.Range(6, 8.5f), seed, true);
                            else NeemTree(g, Vector3.zero, rr.Range(.9f, 1.15f), seed, true);
                        }
                    });
                    // Hedges (conocarpus) and flower beds in front of plots.
                    if (NodeDistance(p) > 45)
                    {
                        Vector3 hp = p + n * 1.9f;
                        if (GetG(hp) <= 1)
                        {
                            if (villas || r.Chance(.4f)) Emit(hp, along, g => Hedge(g, Vector3.zero, spacing - 3.5f, .9f, 1.1f, new Color(.21f, .35f, .16f), 0));
                            else if (r.Chance(.5f)) Emit(hp + tan * spacing * .5f, along, g => FlowerBed(g, Vector3.zero, spacing - 5, 1.2f, 0, seed));
                        }
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ road-rules integration (crossings from RoadNetwork.asset)
    static Tatweer.RoadRules.RoadNetworkData crossingData;
    static bool NearCrossing(Vector3 p, float r)
    {
        if (crossingData == null || crossingData.crossings == null) return false;
        foreach (var c in crossingData.crossings) { Vector3 d = p - c.center; d.y = 0; if (Mathf.Abs(Vector3.Dot(d, c.roadDir)) < r && Mathf.Abs(Vector3.Dot(d, c.acrossDir)) < c.halfLength + 9) return true; }
        return false;
    }

    // Bus stops placed where pedestrians actually cross: next to each signal-controlled mid-block crossing,
    // on the far side of the crossing for each direction of travel, set back in the verge facing the road.
    static void PlaceBusStops()
    {
        if (crossingData == null) return;
        foreach (var c in crossingData.crossings)
        {
            if (c.type != Tatweer.RoadRules.CrossingType.MidblockSignal) continue;
            foreach (float sg in new[] { 1f, -1f })
            {
                Vector3 travel = c.roadDir * sg, right = Vector3.Cross(Vector3.up, travel);
                Vector3 p = c.center + travel * 15 + right * (c.halfLength + 6.4f);
                float yaw = Mathf.Atan2(-right.x, -right.z) * Mathf.Rad2Deg;
                Emit(p, yaw, g => { if (!KitPut(g, "BusShelter", Vector3.zero, 0, ShelterPalette)) BusShelter(g, Vector3.zero, 0); });
                MarkRect(p, 8, 4, yaw, 2);
            }
        }
    }

    // ------------------------------------------------------------------ medians: palms in a row with flower beds between
    static void PlantMedians()
    {
        foreach (var road in roads)
        {
            if (!road.Median) continue;
            float t0 = road.Acc[7] + 4, t1 = road.Acc[road.P.Count - 8] - 4;
            int i = 0;
            for (float t = t0; t < t1; t += 12, i++)
            {
                road.PointAt(t, out var p, out var tan);
                if (NodeDistance(p) < 32 || NearCrossing(p, 9)) continue;
                float along = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg;
                int seed = Hash(p.x, p.z, 55);
                Emit(p + Vector3.up * .2f, 0, g => DatePalm(g, Vector3.zero, new Rng(seed).Range(6.5f, 8.5f), seed, true));
                road.PointAt(t + 6, out var q, out _);
                if (t + 6 < t1 && NodeDistance(q) > 32 && !NearCrossing(q, 9))
                {
                    int s2 = seed + 1;
                    if (i % 3 == 2) Emit(q + Vector3.up * .2f, along, g => Bougainvillea(g, new Vector3(0, .35f, 0), 2.5f, BougainvilleaColors[s2 % BougainvilleaColors.Length], s2));
                    else Emit(q + Vector3.up * .1f, along, g => FlowerBed(g, Vector3.zero, 7, 1.0f, 0, s2));
                }
            }
        }
    }

    // ------------------------------------------------------------------ junction corners: lawns, flowers and palm clusters
    static void PlantJunctions()
    {
        int ni = 0;
        foreach (var node in nodes)
        {
            ni++;
            for (int k = 0; k < 36; k++)
            {
                float a = k * 10 * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                foreach (float rad in new[] { 26f, 33f })
                {
                    Vector3 p = node + dir * rad;
                    if (GetG(p) != 1 || RoadClearance(p) < 5.2f) continue;
                    int seed = Hash(p.x, p.z, ni);
                    if ((k + (int)rad) % 3 == 0) Emit(p, 0, g => DatePalm(g, Vector3.zero, new Rng(seed).Range(6, 9), seed, true));
                    else if (k % 2 == 0) Emit(p, k * 10, g => FlowerBed(g, Vector3.zero, 3.5f, 1.6f, 0, seed));
                    else Emit(p, k * 10, g => LawnPatch(g, Vector3.zero, 5, 5, 0, .15f));
                }
            }
        }
    }

    // ------------------------------------------------------------------ mid-distance belt (beyond the full-detail plots)
    static void BuildMidBelt()
    {
        int blocks = 0, bldgs = 0;
        for (float e = 1.5f; e < 2.1f; e += .11f)
        {
            float circ = 2 * Mathf.PI * 410 * e;
            int n = Mathf.FloorToInt(circ / 52);
            for (int i = 0; i < n; i++)
            {
                float a = (i + (Mathf.RoundToInt(e * 100) % 2) * .5f) * Mathf.PI * 2 / n;
                var jr = new Rng(Hash(e * 100, i, 17));
                float ej = e + jr.Range(-.035f, .035f);
                Vector3 c = new Vector3(Mathf.Cos(a) * 430 * ej, 0, Mathf.Sin(a) * 390 * ej) + new Vector3(jr.Range(-6, 6), 0, jr.Range(-6, 6));
                if (c.x < -470 || Mathf.Abs(c.x) > 1150 || Mathf.Abs(c.z) > 1150) continue;
                float yaw = -a * Mathf.Rad2Deg + 90 + jr.Range(-12, 12);
                if (!RectFree(c, 46, 46, yaw)) continue;
                var r = new Rng(Hash(c.x, c.z, 321));
                float noise = Mathf.PerlinNoise(a * 2.2f + 11, e * 3.1f);
                float sinA = Mathf.Sin(a), cosA = Mathf.Cos(a);
                float baseH = sinA > .45f ? 34 : sinA < -.45f ? 12 : cosA < 0 ? 26 : 20;
                float h0 = baseH * (.55f + noise * 1.1f);
                if (r.Chance(.06f)) h0 = r.Range(80, 150);
                if (noise < .28f && r.Chance(.5f))
                {
                    // Occasional green pocket in the outer districts.
                    int parkSeed = r.Int(0, 1 << 30);
                    Emit(c, yaw, g => Park(g, 40, 40, parkSeed, false));
                    MarkRect(c, 46, 46, yaw, 3);
                    continue;
                }
                int layout = r.Int(1, 5);
                Emit(c, yaw, g =>
                {
                    if (g.Lod < 2)
                    {
                        float y = g.Lod == 0 ? .3f : .5f;
                        g.S.Quad(new Vector3(-21, y, -21), new Vector3(-21, y, 21), new Vector3(21, y, 21), new Vector3(21, y, -21), new Color(.70f, .66f, .58f));
                    }
                });
                var sub = new List<Vector4>();
                if (layout == 1) sub.Add(new Vector4(0, 0, 32, 30));
                else if (layout == 2) { sub.Add(new Vector4(0, -9, 34, 15)); sub.Add(new Vector4(0, 10, 34, 14)); }
                else
                {
                    sub.Add(new Vector4(-9.5f, -9.5f, 16, 16)); sub.Add(new Vector4(9.5f, -9.5f, 16, 16));
                    sub.Add(new Vector4(-9.5f, 9.5f, 16, 16)); if (layout == 4) sub.Add(new Vector4(9.5f, 9.5f, 16, 16));
                }
                Quaternion rot = Quaternion.Euler(0, yaw, 0);
                foreach (var sb in sub)
                {
                    Vector3 bp = c + rot * new Vector3(sb.x, 0, sb.y);
                    float h = h0 * r.Range(.6f, 1.25f);
                    int kind = h > 45 ? (r.Chance(.6f) ? 2 : 0) : (r.Chance(.5f) ? 1 : 0);
                    Color wall = r.Chance(.7f) ? r.Pick(WallSand) : r.Pick(WallModern);
                    Color glass = r.Pick(Glasses);
                    int seed = r.Int(0, 1 << 30);
                    float w = sb.z, d = sb.w;
                    Emit(bp, yaw, g => { if (!KitMid(g, w, d, h, kind, seed)) MidBuilding(g, w, d, h, wall, glass, kind, seed); });
                    if (h < 60) Count("Mid-distance buildings"); else Count("Mid-distance towers");
                    bldgs++;
                }
                MarkRect(c, 46, 46, yaw, 3);
                blocks++;
            }
        }
        Count("Mid-distance blocks", blocks);
    }

    // ------------------------------------------------------------------ far skyline ring (very cheap, no LOD, no shadows)
    static void BuildSkyline()
    {
        var r = new Rng(97531);
        int towers = 0;
        for (float e = 2.2f; e < 3.15f; e += .16f)
        {
            float circ = 2 * Mathf.PI * 410 * e;
            int n = Mathf.FloorToInt(circ / 30);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n + r.Range(-.004f, .004f);
                Vector3 p = new Vector3(Mathf.Cos(a) * 430 * e, 0, Mathf.Sin(a) * 390 * e) + new Vector3(r.Range(-10, 10), 0, r.Range(-10, 10));
                if (p.x < -480 || Mathf.Abs(p.x) > 1440 || Mathf.Abs(p.z) > 1440) continue;
                float cluster = Mathf.PerlinNoise(a * 3.3f + 5, e * .9f);
                if (cluster < .38f) continue; // gaps between districts keep the skyline from reading as a wall
                float h = Mathf.Lerp(18, 210, Mathf.Pow(Mathf.InverseLerp(.38f, .85f, cluster), 1.7f)) * r.Range(.6f, 1.3f);
                if (Mathf.Sin(a) > .4f) h *= 1.25f;
                int sector = Mathf.FloorToInt(((a * Mathf.Rad2Deg) % 360 + 360) % 360 / 30);
                var cell = SkyCell("Skyline sector " + sector);
                cell.S[0].M = Matrix4x4.identity;
                FarTower(cell.S[0], p, r.Range(14, 30), r.Range(14, 28), h, r);
                towers++;
            }
        }
        Count("Far skyline towers", towers);
    }
}
