using System;
using UnityEngine;

public static partial class WorldBuilder
{
    static readonly Color FortStone = new Color(.90f, .83f, .70f);
    static readonly Color Marble = new Color(.97f, .97f, .95f);

    // ------------------------------------------------------------------ heritage fort plaza (inspired by Abu Dhabi's historic forts)
    static void Fort(G g, float W, float D)
    {
        var s = g.S;
        if (g.Lod == 0) { Count("Landmark: heritage fort"); designs.Add("fort"); }
        float y = g.Lod == 0 ? .08f : .25f;
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), new Color(.86f, .80f, .70f));
            foreach (int sx in new[] { -1, 1 }) LawnPatch(g, new Vector3(sx * W * .3f, 0, D * .32f), W * .3f, D * .22f, 0, .13f);
            for (int i = 0; i < 6; i++)
            {
                DatePalm(g, new Vector3(-W / 2 + 4 + i * (W - 8) / 5, .1f, D / 2 - 4), 7.5f + (i % 3) * .6f, 900 + i);
                DatePalm(g, new Vector3(-W / 2 + 4, .1f, -D / 2 + 4 + i * (D - 8) / 5), 7 + (i % 2) * .8f, 950 + i);
                DatePalm(g, new Vector3(W / 2 - 4, .1f, -D / 2 + 4 + i * (D - 8) / 5), 7 + (i % 2) * .8f, 970 + i);
            }
            FlagPole(g, new Vector3(0, .1f, D / 2 - 10), 16, true);
            WaterFeature(g, new Vector3(0, .1f, D / 2 - 16), 14, 3);
        }
        Vector3 c = new Vector3(0, 0, -6);
        float S = 40, h = 9, t = 2;
        // Blender kit model (coral-stone walls, round + square towers, gatehouse); the procedural fort is the fallback.
        if (KitPut(g, "Fort", c, 0, new KitPalette { Wall = FortStone, Trim = Color.Lerp(FortStone, Color.white, .25f), Accent = FortStone * .92f }))
        {
            foreach (int side in new[] { 0, 1, 2, 3 })
            {
                Vector3 dir = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
                g.Collider(c + dir * (S / 2 - t / 2) + Vector3.up * h / 2, side % 2 == 0 ? new Vector3(S, h, t) : new Vector3(t, h, S));
            }
            return;
        }
        foreach (int side in new[] { 0, 1, 2, 3 })
        {
            Vector3 dir = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
            Vector3 wc = c + dir * (S / 2 - t / 2) + Vector3.up * h / 2;
            Vector3 size = side % 2 == 0 ? new Vector3(S, h, t) : new Vector3(t, h, S);
            s.Box(wc, size, FortStone, 0, 31);
            g.Collider(wc, size);
            if (g.Lod == 0)
            {
                // Triangular-topped merlons along the wall walk.
                for (float u = -S / 2 + 1; u < S / 2 - .5f; u += 1.6f)
                {
                    Vector3 mp = c + dir * (S / 2 - .3f) + Quaternion.Euler(0, side * 90, 0) * new Vector3(u, 0, 0) + Vector3.up * h;
                    s.Box(mp + Vector3.up * .45f, side % 2 == 0 ? new Vector3(.8f, .9f, .6f) : new Vector3(.6f, .9f, .8f), FortStone, 0, 31);
                    s.Cyl(mp + Vector3.up * .9f, .55f, .4f, .02f, 4, FortStone, 0, false, false, Mathf.PI / 4);
                }
            }
        }
        // Gate.
        if (g.Lod < 2)
        {
            Vector3 gate = c + new Vector3(0, 0, S / 2 + .05f);
            s.Box(gate + new Vector3(0, 3.6f, .4f), new Vector3(6, 7.2f, .8f), FortStone * .96f, 0, 15 | 16);
            g.PushM(Matrix4x4.TRS(gate + new Vector3(0, 0, .82f), Quaternion.Euler(0, 180, 0), Vector3.one));
            s.Rect(-1.8f, 0, 1.8f, 4.6f, -.02f, DarkWood, .2f);
            if (g.Lod == 0) for (int i = 0; i < 5; i++) s.Rect(-1.8f, .5f + i * .9f, 1.8f, .58f + i * .9f, -.04f, new Color(.2f, .14f, .1f));
            g.Pop();
        }
        // Towers: large round, square keep tower, two smaller round towers.
        RoundTower(g, c + new Vector3(S / 2, 0, S / 2), 5.5f, 16);
        RoundTower(g, c + new Vector3(-S / 2, 0, S / 2), 3.8f, 12);
        RoundTower(g, c + new Vector3(S / 2, 0, -S / 2), 3.8f, 12);
        Vector3 sq = c + new Vector3(-S / 2, 0, -S / 2);
        s.Box(sq + Vector3.up * 9, new Vector3(10, 18, 10), FortStone, 0, 31);
        g.Collider(sq + Vector3.up * 9, new Vector3(10, 18, 10));
        if (g.Lod == 0)
            for (int side = 0; side < 4; side++)
            {
                PushFace(g, sq, new Vector3(10, 0, 10), side);
                for (int k = 0; k < 3; k++) s.Rect(-.35f, 6 + k * 4, .35f, 7.6f + k * 4, -.03f, new Color(.25f, .2f, .16f));
                g.Pop();
                for (float u = -4.4f; u <= 4.5f; u += 1.6f)
                {
                    Vector3 dir = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
                    Vector3 mp = sq + dir * 4.7f + Quaternion.Euler(0, side * 90, 0) * new Vector3(u, 0, 0) + Vector3.up * 18;
                    s.Box(mp + Vector3.up * .45f, new Vector3(.7f, .9f, .7f), FortStone, 0, 31);
                    s.Cyl(mp + Vector3.up * .9f, .55f, .38f, .02f, 4, FortStone, 0, false, false, Mathf.PI / 4);
                }
            }
        // Inner keep.
        s.Box(c + new Vector3(4, 7, -4), new Vector3(14, 14, 12), FortStone * .97f, 0, 31);
    }

    static void RoundTower(G g, Vector3 b, float r, float h)
    {
        var s = g.S;
        int sides = g.Lod == 0 ? 20 : g.Lod == 1 ? 12 : 8;
        s.Cyl(b, h, r * 1.08f, r * .92f, sides, FortStone, 0, true);
        g.Collider(b + Vector3.up * h / 2, new Vector3(r * 2, h, r * 2));
        if (g.Lod != 0) return;
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2 / sides;
            Vector3 p = b + new Vector3(Mathf.Cos(a) * r * .85f, h, Mathf.Sin(a) * r * .85f);
            s.Box(p + Vector3.up * .45f, new Vector3(.7f, .9f, .7f), FortStone, 0, 31);
            s.Cyl(p + Vector3.up * .9f, .55f, .38f, .02f, 4, FortStone, 0, false, false, Mathf.PI / 4);
        }
        for (int k = 0; k < 3; k++)
        {
            float a = k * 2.1f;
            Vector3 p = b + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r * 1.0f + .02f);
            g.PushM(Matrix4x4.TRS(p, Quaternion.LookRotation(-new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))), Vector3.one));
            s.Rect(-.3f, h * .45f, .3f, h * .45f + 1.5f, -.05f, new Color(.25f, .2f, .16f));
            g.Pop();
        }
    }

    // ------------------------------------------------------------------ round "coin" headquarters
    static void CoinTower(G g, float W, float D)
    {
        var s = g.S;
        if (g.Lod == 0) { Count("Landmark: round headquarters"); designs.Add("coin"); }
        float R = 50, T = 11;
        Color glass = new Color(.32f, .45f, .50f), frame = new Color(.86f, .87f, .88f);
        int sides = g.Lod == 0 ? 44 : g.Lod == 1 ? 24 : 14;
        Vector3 c = new Vector3(0, R + 1.5f, -4);
        foreach (float sgn in new[] { 1f, -1f })
        {
            g.PushM(Matrix4x4.TRS(c, Quaternion.Euler(90 * sgn, 0, 0), Vector3.one));
            s.Cyl(Vector3.zero, T, R, R, sides, glass, .85f, true);
            if (g.Lod < 2)
            {
                // Diagrid-style rings and radial ribs on the face.
                for (int k = 1; k <= (g.Lod == 0 ? 6 : 2); k++)
                {
                    float rr = R * k / 6.5f;
                    s.Cyl(Vector3.up * (T + .02f), .06f, rr + .5f, rr, sides, frame, .3f, false);
                }
                if (g.Lod == 0)
                    for (int i = 0; i < 24; i++)
                    {
                        float a = i * Mathf.PI * 2 / 24;
                        Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, dir) * .35f;
                        s.Quad(Vector3.up * (T + .08f) + side, Vector3.up * (T + .08f) - side, Vector3.up * (T + .08f) + dir * R - side, Vector3.up * (T + .08f) + dir * R + side, frame, .3f);
                    }
            }
            g.Pop();
        }
        float y = g.Lod == 0 ? .08f : .25f;
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), Paving);
            s.Box(new Vector3(0, 1, -4), new Vector3(30, 2, 26), frame, .2f, 31);
            WaterFeature(g, new Vector3(-18, .1f, D / 2 - 9), 14, 5);
            WaterFeature(g, new Vector3(18, .1f, D / 2 - 9), 14, 5);
            for (int i = 0; i < 8; i++) DatePalm(g, new Vector3(-W / 2 + 4 + i * (W - 8) / 7, .1f, D / 2 - 3), 7.5f, 1300 + i);
        }
        g.Collider(c, new Vector3(R * 1.6f, R * 2, T * 2));
    }

    // ------------------------------------------------------------------ leaning tower
    static void LeaningTower(G g, float W, float D)
    {
        var s = g.S;
        if (g.Lod == 0) { Count("Landmark: leaning tower"); designs.Add("leaning"); }
        int floors = 34; float fh = 4.4f, w = 24;
        if (KitPut(g, "LeaningTower", new Vector3(0, 0, -4), 0, new KitPalette { Wall = Color.white, Trim = Color.white, Accent = Color.white }))
        {
            if (g.Lod < 2) { float yy = g.Lod == 0 ? .08f : .25f; g.S.Quad(new Vector3(-W / 2, yy, -D / 2), new Vector3(-W / 2, yy, D / 2), new Vector3(W / 2, yy, D / 2), new Vector3(W / 2, yy, -D / 2), Paving); }
            g.Collider(new Vector3(4, floors * fh / 2, -2.5f), new Vector3(30, floors * fh, 24));
            return;
        }
        Color glass = new Color(.26f, .38f, .46f), frame = new Color(.80f, .82f, .84f);
        int step = g.Lod == 0 ? 1 : g.Lod == 1 ? 2 : 4;
        for (int k = 0; k < floors; k += step)
        {
            float off = k > 12 ? (k - 12) * .62f : 0;
            float h = fh * Mathf.Min(step, floors - k);
            s.Box(new Vector3(off, k * fh + h / 2, -4), new Vector3(w, h, w), glass, .85f, k + step >= floors ? 31 : 15);
            if (g.Lod < 2) s.Box(new Vector3(off, k * fh + .3f, -4), new Vector3(w + .4f, .6f, w + .4f), frame, .2f, 15 | 16);
        }
        float y = g.Lod == 0 ? .08f : .25f;
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), Paving);
            // Sweeping canopy at the base.
            s.Quad2(new Vector3(-W / 2 + 3, 9, -4 - 14), new Vector3(-W / 2 + 3, 1.5f, D / 2 - 4), new Vector3(W / 2 - 3, 1.5f, D / 2 - 4), new Vector3(W / 2 - 3, 9, -4 - 14), frame, .3f);
        }
        g.Collider(new Vector3(0, floors * fh / 2, -4), new Vector3(w, floors * fh, w));
    }

    // ------------------------------------------------------------------ grand mosque (white marble, many domes, four minarets)
    static void GrandMosque(G g, float W, float D)
    {
        var s = g.S;
        if (g.Lod == 0) { Count("Landmark: grand mosque"); designs.Add("grandmosque"); }
        float PW = 170, PD = 130;
        if (KitPut(g, "GrandMosque", Vector3.zero, 0, new KitPalette { Wall = Marble, Trim = Marble, Accent = Marble }))
        {
            if (g.Lod < 2)
            {
                foreach (float x in new[] { -48f, 48f })
                    g.S.Quad(new Vector3(x - 30, .15f, PD / 2 + 4), new Vector3(x - 30, .15f, PD / 2 + 12), new Vector3(x + 30, .15f, PD / 2 + 12), new Vector3(x + 30, .15f, PD / 2 + 4), new Color(.10f, .30f, .40f), .95f);
                for (int i = 0; i < 14; i++) DatePalm(g, new Vector3(-PW / 2 + 5 + i * (PW - 10) / 13, .1f, PD / 2 + 16), 8, 1500 + i);
            }
            g.Collider(new Vector3(0, .7f, 0), new Vector3(PW, 1.4f, PD));
            g.Collider(new Vector3(0, 10, -PD / 2 + 22), new Vector3(PW - 30, 20, 36));
            g.Collider(new Vector3(0, 6, PD / 2 - 3), new Vector3(PW, 10, 6));
            g.Collider(new Vector3(-PW / 2 + 3, 6, 0), new Vector3(6, 10, PD));
            g.Collider(new Vector3(PW / 2 - 3, 6, 0), new Vector3(6, 10, PD));
            return;
        }
        s.Box(new Vector3(0, .7f, 0), new Vector3(PW, 1.4f, PD), Marble, .25f, 31);
        float ah = 9, at = 6;
        // Arcade around the courtyard.
        for (int side = 0; side < 4; side++)
        {
            Vector3 dir = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
            float len = side % 2 == 0 ? PW : PD;
            Vector3 c = dir * ((side % 2 == 0 ? PD : PW) / 2 - at / 2) + Vector3.up * (1.4f + ah / 2);
            Vector3 size = side % 2 == 0 ? new Vector3(len, ah, at) : new Vector3(at, ah, len);
            s.Box(c, size, Marble, .2f, 31);
            g.Collider(c, size);
            if (g.Lod < 2)
            {
                PushFace(g, new Vector3(0, 1.4f, 0), new Vector3(PW - 0, 0, PD - 0), side);
                int n = Mathf.FloorToInt(len / 7);
                for (int i = 0; i < n; i++)
                {
                    float x = -len / 2 + (i + .5f) * len / n;
                    s.Rect(x - 1.6f, 0, x + 1.6f, 5.2f, -.05f, new Color(.62f, .62f, .64f), .2f);
                    if (g.Lod == 0)
                    {
                        Vector3 cc = new Vector3(x, 5.2f, -.05f);
                        for (int k = 0; k < 6; k++)
                        {
                            float a0 = Mathf.PI - k * Mathf.PI / 6, a1 = Mathf.PI - (k + 1) * Mathf.PI / 6;
                            s.Tri(cc, cc + new Vector3(Mathf.Cos(a0) * 1.6f, Mathf.Sin(a0) * 1.6f, 0), cc + new Vector3(Mathf.Cos(a1) * 1.6f, Mathf.Sin(a1) * 1.6f, 0), new Color(.62f, .62f, .64f), .2f);
                        }
                    }
                }
                g.Pop();
                // Small domes along the arcade roof.
                int domes = Mathf.FloorToInt(len / 8.5f);
                for (int i = 0; i < domes; i++)
                {
                    Vector3 along = Quaternion.Euler(0, side * 90, 0) * Vector3.right;
                    Vector3 dp = dir * ((side % 2 == 0 ? PD : PW) / 2 - at / 2) + along * (-len / 2 + (i + .5f) * len / domes) + Vector3.up * (1.4f + ah);
                    s.Dome(dp, 2.4f, 1.1f, g.Lod == 0 ? 10 : 6, g.Lod == 0 ? 3 : 2, Marble, .3f);
                }
            }
        }
        // Courtyard floor inlays.
        if (g.Lod == 0)
            for (int i = -3; i <= 3; i++)
                for (int k = -2; k <= 2; k++)
                    s.Quad(new Vector3(i * 18 - 3, 1.42f, k * 18 - 3), new Vector3(i * 18 - 3, 1.42f, k * 18 + 3), new Vector3(i * 18 + 3, 1.42f, k * 18 + 3), new Vector3(i * 18 + 3, 1.42f, k * 18 - 3), (i + k) % 2 == 0 ? new Color(.55f, .70f, .55f) : new Color(.86f, .72f, .45f), .3f);
        // Prayer hall at the back with the great domes.
        Vector3 hall = new Vector3(0, 1.4f, -PD / 2 + 20);
        s.Box(hall + Vector3.up * 9, new Vector3(PW - 30, 18, 36), Marble, .2f, 31);
        g.Collider(hall + Vector3.up * 9, new Vector3(PW - 30, 18, 36));
        int ds = g.Lod == 0 ? 28 : g.Lod == 1 ? 16 : 10, dr = g.Lod == 0 ? 8 : g.Lod == 1 ? 4 : 3;
        s.Cyl(hall + Vector3.up * 18, 6, 15, 15, ds, Marble, .2f, false);
        s.Dome(hall + Vector3.up * 24, 15, 1.3f, ds, dr, Marble, .35f);
        s.Cyl(hall + Vector3.up * (24 + 19.5f), 5, .5f, .1f, 6, Gold, .8f, false);
        foreach (float x in new[] { -38f, 38f })
        {
            s.Cyl(hall + new Vector3(x, 18, 0), 3, 9, 9, ds, Marble, .2f, false);
            s.Dome(hall + new Vector3(x, 21, 0), 9, 1.25f, ds, dr, Marble, .35f);
            s.Cyl(hall + new Vector3(x, 21 + 11.3f, 0), 3, .35f, .08f, 6, Gold, .8f, false);
        }
        if (g.Lod < 2)
            foreach (float x in new[] { -58f, -20f, 20f, 58f })
            {
                s.Cyl(hall + new Vector3(x, 18, 10), 1.5f, 5, 5, 12, Marble, .2f, false);
                s.Dome(hall + new Vector3(x, 19.5f, 10), 5, 1.2f, g.Lod == 0 ? 14 : 8, g.Lod == 0 ? 4 : 2, Marble, .35f);
            }
        // Four minarets at the corners.
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                Minaret(g, new Vector3(sx * (PW / 2 - 3), 1.4f, sz * (PD / 2 - 3)), 82, false, Marble, new Color(.86f, .78f, .58f), Gold, 2.1f);
        // Reflecting pools and palm avenue in front.
        if (g.Lod < 2)
        {
            foreach (float x in new[] { -48f, 48f })
                s.Quad(new Vector3(x - 30, .15f, PD / 2 + 4), new Vector3(x - 30, .15f, PD / 2 + 12), new Vector3(x + 30, .15f, PD / 2 + 12), new Vector3(x + 30, .15f, PD / 2 + 4), new Color(.10f, .30f, .40f), .95f);
            for (int i = 0; i < 14; i++) DatePalm(g, new Vector3(-PW / 2 + 5 + i * (PW - 10) / 13, .1f, PD / 2 + 16), 8, 1500 + i);
        }
    }

    // ------------------------------------------------------------------ parks
    static void Park(G g, float W, float D, int seed, bool big)
    {
        var r = new Rng(seed);
        if (g.Lod == 0) Count(big ? "Neighbourhood park" : "Pocket park");
        var s = g.S;
        if (g.Lod >= 2) return;
        float y = g.Lod == 0 ? .1f : .26f;
        s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), LawnCol * r.Range(.95f, 1.05f));
        if (g.Lod == 0)
        {
            // Paths in an X and a ring.
            s.Quad(new Vector3(-1.5f, .14f, -D / 2), new Vector3(-1.5f, .14f, D / 2), new Vector3(1.5f, .14f, D / 2), new Vector3(1.5f, .14f, -D / 2), PavingWarm);
            s.Quad(new Vector3(-W / 2, .145f, -1.5f), new Vector3(-W / 2, .145f, 1.5f), new Vector3(W / 2, .145f, 1.5f), new Vector3(W / 2, .145f, -1.5f), PavingWarm);
            if (big)
            {
                // Playground with shade sail.
                Vector3 pg = new Vector3(W * .25f, 0, -D * .25f);
                s.Quad(pg + new Vector3(-7, .15f, -7), pg + new Vector3(-7, .15f, 7), pg + new Vector3(7, .15f, 7), pg + new Vector3(7, .15f, -7), new Color(.65f, .30f, .22f));
                s.Box(pg + new Vector3(-2, 1.2f, 0), new Vector3(2, 2.4f, 2), new Color(.95f, .75f, .15f), .2f, 31);
                s.Box(pg + new Vector3(2, .6f, 2), new Vector3(3, .2f, .8f), new Color(.15f, .45f, .75f), .2f, 31);
                s.Quad2(pg + new Vector3(-6, 4.2f, -6), pg + new Vector3(-6, 3.6f, 6), pg + new Vector3(6, 4.2f, 6), pg + new Vector3(6, 3.6f, -6), new Color(.94f, .93f, .89f), .05f);
            }
        }
        WaterFeature(g, new Vector3(0, .1f, 0), big ? 7 : 4, big ? 7 : 4);
        int trees = big ? 18 : (W < 30 ? 3 : 5);
        for (int i = 0; i < trees; i++)
        {
            float a = i * Mathf.PI * 2 / trees + r.Range(-.1f, .1f);
            Vector3 p = new Vector3(Mathf.Cos(a) * (W / 2 - 3.5f), .1f, Mathf.Sin(a) * (D / 2 - 3.5f));
            int sp = r.Int(0, 3);
            if (sp == 0) GhafTree(g, p, r.Range(.9f, 1.3f), r.Int(0, 1 << 30));
            else if (sp == 1) NeemTree(g, p, r.Range(.9f, 1.2f), r.Int(0, 1 << 30));
            else DatePalm(g, p, r.Range(6, 9), r.Int(0, 1 << 30));
        }
        for (int i = 0; i < (big ? 4 : 2); i++)
        {
            float a = i * Mathf.PI / 2 + .6f;
            FlowerBed(g, new Vector3(Mathf.Cos(a) * W * .22f, .1f, Mathf.Sin(a) * D * .22f), 5, 1.6f, a * Mathf.Rad2Deg, r.Int(0, 1 << 30));
            Bench(g, new Vector3(Mathf.Cos(a) * 5.5f, .1f, Mathf.Sin(a) * 5.5f), -a * Mathf.Rad2Deg + 90);
        }
        if (big) { ShadePavilion(g, new Vector3(-W * .25f, .1f, D * .25f), 15, new Color(.18f, .32f, .25f)); }
        if (g.Lod == 0)
        {
            foreach (int sz in new[] { -1, 1 })
            {
                Hedge(g, new Vector3(-W / 4 - 1, .1f, sz * (D / 2 - .5f)), W / 2 - 4, .7f, .8f, new Color(.22f, .36f, .17f), 0);
                Hedge(g, new Vector3(W / 4 + 1, .1f, sz * (D / 2 - .5f)), W / 2 - 4, .7f, .8f, new Color(.22f, .36f, .17f), 0);
            }
        }
    }

    // ------------------------------------------------------------------ Corniche promenade along the Gulf (west edge)
    static void CornichePiece(G g, float len, int seed)
    {
        var r = new Rng(seed);
        var s = g.S;
        // Local x: -17 (sea wall at -497) .. +18 (-462); z along shore.
        float y = g.Lod == 0 ? .15f : .3f;
        Color prom = new Color(.88f, .83f, .74f), cycle = new Color(.58f, .30f, .24f);
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-17, y, -len / 2), new Vector3(-17, y, len / 2), new Vector3(-3, y, len / 2), new Vector3(-3, y, -len / 2), prom);
            s.Quad(new Vector3(-3, y, -len / 2), new Vector3(-3, y, len / 2), new Vector3(0, y, len / 2), new Vector3(0, y, -len / 2), cycle);
            s.Quad(new Vector3(0, y - .02f, -len / 2), new Vector3(0, y - .02f, len / 2), new Vector3(18, y - .02f, len / 2), new Vector3(18, y - .02f, -len / 2), LawnCol);
            if (g.Lod == 0)
            {
                for (int i = 0; i < 2; i++) s.Quad(new Vector3(-12 + i * 5, .16f, -len / 2), new Vector3(-12 + i * 5, .16f, len / 2), new Vector3(-11.6f + i * 5, .16f, len / 2), new Vector3(-11.6f + i * 5, .16f, -len / 2), new Color(.70f, .62f, .52f));
                s.Quad(new Vector3(-1.55f, .155f, -len / 2), new Vector3(-1.55f, .155f, len / 2), new Vector3(-1.45f, .155f, len / 2), new Vector3(-1.45f, .155f, -len / 2), Color.white);
            }
        }
        // Sea wall face and railing.
        s.Quad(new Vector3(-17, y, len / 2), new Vector3(-17, y, -len / 2), new Vector3(-17, -1.6f, -len / 2), new Vector3(-17, -1.6f, len / 2), new Color(.72f, .66f, .56f));
        if (g.Lod == 0)
        {
            s.Box(new Vector3(-16.8f, 1.05f, 0), new Vector3(.08f, .08f, len), new Color(.85f, .86f, .86f), .5f, 15 | 16);
            s.Box(new Vector3(-16.8f, .6f, 0), new Vector3(.05f, .05f, len), new Color(.85f, .86f, .86f), .5f, 15 | 16);
            for (float z = -len / 2; z < len / 2; z += 2.5f) s.Box(new Vector3(-16.8f, .6f, z), new Vector3(.08f, 1.0f, .08f), new Color(.85f, .86f, .86f), .5f, 15);
        }
        if (g.Lod < 2)
        {
            for (float z = -len / 2 + 5; z < len / 2; z += 10)
            {
                DatePalm(g, new Vector3(3, .12f, z), r.Range(7, 9.5f), r.Int(0, 1 << 30));
                DatePalm(g, new Vector3(12, .12f, z + 5), r.Range(6.5f, 9), r.Int(0, 1 << 30));
            }
            if (seed % 3 == 0) PromenadeLamp(g, new Vector3(-9, y, 0));
            Bench(g, new Vector3(-15.5f, y, r.Range(-5, 5)), 90);
            if (seed % 6 == 0) ShadePavilion(g, new Vector3(8, .12f, 0), 45, new Color(.94f, .92f, .86f));
            if (seed % 4 == 1) FlowerBed(g, new Vector3(7.5f, .12f, 0), 8, 2, 0, seed);
        }
    }

    static void BuildCorniche()
    {
        int i = 0;
        for (float z = -880; z <= 880; z += 20, i++)
        {
            int seed = i;
            Emit(new Vector3(-480, 0, z), 0, g => CornichePiece(g, 20, seed));
        }
        Count("Corniche promenade metres", 1780);
    }

    // ------------------------------------------------------------------ island skyline across the water
    static void BuildIsland()
    {
        var ground = SkyCell("Island across the water");
        var s = ground.S[0];
        s.M = Matrix4x4.identity;
        s.Box(new Vector3(-1270, -.2f, 0), new Vector3(300, 1.2f, 1900), new Color(.80f, .74f, .62f), 0, 31);
        s.Box(new Vector3(-1124, .45f, 0), new Vector3(8, .1f, 1880), new Color(.36f, .48f, .24f), 0, 16);
        var r = new Rng(424242);
        int towers = 0;
        for (float z = -900; z <= 900; z += 26)
            for (float x = -1390; x <= -1150; x += 34)
            {
                float centre = 1 - Mathf.Abs(z) / 1000f;
                float n = Mathf.PerlinNoise(x * .006f + 3, z * .006f + 7);
                if (n < .32f - centre * .12f) continue;
                Vector3 p = new Vector3(x + r.Range(-8, 8), .4f, z + r.Range(-8, 8));
                float h = Mathf.Lerp(30, 230, Mathf.Pow(n * centre, 1.6f)) * r.Range(.7f, 1.2f);
                var cell = SkyCell("Island skyline " + Mathf.FloorToInt((z + 1000) / 400));
                cell.S[0].M = Matrix4x4.identity;
                FarTower(cell.S[0], p, r.Range(16, 28), r.Range(16, 26), h, r);
                towers++;
            }
        // Signature silhouettes: twin curved towers and a slender spire.
        var sig = SkyCell("Island landmarks");
        sig.S[0].M = Matrix4x4.identity;
        sig.S[0].Cyl(new Vector3(-1170, .4f, 120), 260, 17, 12, 16, new Color(.42f, .52f, .60f), .7f, true);
        sig.S[0].Cyl(new Vector3(-1205, .4f, 165), 235, 16, 11, 16, new Color(.42f, .52f, .60f), .7f, true);
        sig.S[0].Cyl(new Vector3(-1180, .4f, -260), 300, 14, 4, 12, new Color(.55f, .60f, .63f), .5f, true);
        Count("Island skyline towers", towers + 3);
    }
}
