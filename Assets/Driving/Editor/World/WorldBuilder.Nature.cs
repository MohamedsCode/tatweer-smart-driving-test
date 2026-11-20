using UnityEngine;

public static partial class WorldBuilder
{
    static readonly Color[] BougainvilleaColors = {
        new Color(.86f, .16f, .52f), new Color(.92f, .40f, .62f), new Color(.95f, .52f, .22f), new Color(.75f, .10f, .38f), new Color(.96f, .94f, .92f) };
    static readonly Color[] FlowerColors = {
        new Color(.88f, .12f, .16f), new Color(.98f, .80f, .14f), new Color(.60f, .26f, .74f), new Color(.97f, .96f, .94f), new Color(.95f, .45f, .65f), new Color(.98f, .55f, .12f) };
    static readonly Color[] CarColors = {
        new Color(.95f, .95f, .94f), new Color(.95f, .95f, .94f), new Color(.93f, .93f, .92f), new Color(.95f, .95f, .94f), new Color(.70f, .71f, .72f),
        new Color(.62f, .63f, .64f), new Color(.07f, .07f, .08f), new Color(.08f, .08f, .09f), new Color(.34f, .35f, .36f), new Color(.10f, .15f, .28f),
        new Color(.55f, .07f, .07f), new Color(.72f, .64f, .50f), new Color(.12f, .22f, .17f), new Color(.82f, .80f, .74f) };

    // ------------------------------------------------------------------ date palm (Phoenix dactylifera)
    static void DatePalm(G g, Vector3 p, float h, int seed, bool collider = false)
    {
        if (g.Lod >= 2) return;
        if (HasAtlas) { TexturedDatePalm(g, p, h, seed, collider); return; }
        var r = new Rng(seed);
        if (g.Lod == 0) Count("Date palm");
        var s = g.S; var f = g.F;
        Vector3 lean = new Vector3(r.Range(-.35f, .35f), 0, r.Range(-.35f, .35f));
        Color bark = new Color(.50f, .41f, .30f) * r.Range(.9f, 1.08f), barkDark = bark * .86f;
        int segs = g.Lod == 0 ? Mathf.CeilToInt(h / .85f) : 2;
        float rad = r.Range(.24f, .3f);
        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
            Vector3 a = p + Vector3.up * h * t0 + lean * t0 * t0, b = p + Vector3.up * h * t1 + lean * t1 * t1;
            // Leaf-base "diamond" texture: alternate bands with a slight flare at each node.
            float flare0 = i == 0 ? 1.45f : 1f, flare1 = i == 0 ? 1.12f : 1f;
            Color tone = Color.Lerp(bark, barkDark, (i % 2 == 0 ? .15f : .45f) + r.Range(-.1f, .1f));
            s.Cyl(a, (b - a).magnitude, rad * 1.02f * (1.08f - t0 * .15f) * flare0, rad * (1.0f - t1 * .15f) * flare1, g.Lod == 0 ? 9 : 5, tone, 0, false, true, i * .4f);
        }
        Vector3 top = p + Vector3.up * h + lean;
        if (g.Lod == 0) s.Cyl(top - Vector3.up * .7f, 1.0f, rad * 1.25f, rad * 1.6f, 7, barkDark, 0, true);
        int fronds = g.Lod == 0 ? 20 : 9;
        int n = g.Lod == 0 ? 12 : 4;
        Color green = Color.Lerp(new Color(.30f, .41f, .22f), new Color(.42f, .49f, .30f), r.V);
        Color tip = Color.Lerp(green, new Color(.55f, .58f, .38f), .5f);
        for (int k = 0; k < fronds; k++)
        {
            float az = k * 137.5f * Mathf.Deg2Rad + r.Range(-.15f, .15f);
            float layer = k / (float)fronds; // early fronds = upper crown
            float elev = Mathf.Lerp(55, -28, layer) + r.Range(-8, 8);
            float len = r.Range(3.0f, 3.8f) * (layer < .2f ? .8f : 1);
            bool dead = g.Lod == 0 && layer > .88f;
            FrondStrip(f, top, az, elev, len, n, dead ? new Color(.52f, .42f, .26f) : green, dead ? new Color(.62f, .52f, .34f) : tip);
        }
        if (g.Lod == 0 && r.Chance(.35f))
            for (int i = 0; i < 3; i++)
            {
                float a = r.Range(0, Mathf.PI * 2);
                f.Blob(top + new Vector3(Mathf.Cos(a) * .55f, -.9f, Mathf.Sin(a) * .55f), new Vector3(.32f, .45f, .32f), 5, 3, new Color(.80f, .45f, .12f), new Color(.92f, .62f, .2f), r, .2f);
            }
        if (collider) g.TreeCollider(p, .35f);
    }

    // A frond: a curved rib with leaflets on both sides (sawtooth V-fold), shared vertices for memory.
    static void FrondStrip(MB f, Vector3 top, float az, float elevDeg, float len, int n, Color baseCol, Color tipCol)
    {
        Vector3 dir = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        float e = elevDeg * Mathf.Deg2Rad;
        Vector3[] rib = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            float x = len * t * Mathf.Cos(e);
            float y = len * t * Mathf.Sin(e) - len * .38f * t * t;
            rib[i] = top + dir * x + Vector3.up * y;
        }
        int first = f.V.Count;
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            Vector3 ribDir = (rib[Mathf.Min(i + 1, n)] - rib[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 up = Vector3.Cross(ribDir, side).normalized;
            if (up.y < 0) up = -up;
            Color c = Color.Lerp(baseCol, tipCol, t);
            var k = MB.Col(c, 0);
            f.Vert(rib[i], up, k);
        }
        for (int i = 0; i < n; i++)
        {
            // One slender leaflet per side per rib segment, swept toward the tip and folded up into a V:
            // reads as a feathered pinnate frond instead of a sawtooth ribbon.
            float t = (i + .5f) / n;
            float leafLen = Mathf.Sin((t * .85f + .12f) * Mathf.PI) * (n > 6 ? .72f : .62f);
            Vector3 ribDir = (rib[i + 1] - rib[i]).normalized;
            Vector3 up = Vector3.Cross(ribDir, side).normalized; if (up.y < 0) up = -up;
            Color shade = Color.Lerp(baseCol, tipCol, t) * (i % 2 == 0 ? 1f : .86f);
            var k = MB.Col(shade, .05f);
            Vector3 root = Vector3.Lerp(rib[i], rib[i + 1], .5f);
            int l = f.Vert(root + side * leafLen + up * leafLen * .42f + ribDir * leafLen * .55f, up, k);
            int rr = f.Vert(root - side * leafLen + up * leafLen * .42f + ribDir * leafLen * .55f, up, k);
            int a = first + i, b = first + i + 1;
            f.T.Add(a); f.T.Add(l); f.T.Add(b);
            f.T.Add(a); f.T.Add(b); f.T.Add(rr);
        }
    }

    // ------------------------------------------------------------------ ghaf tree (Prosopis cineraria): UAE national tree, wide drooping canopy
    static void GhafTree(G g, Vector3 p, float scale, int seed, bool collider = false)
    {
        if (g.Lod >= 2) return;
        var r = new Rng(seed);
        if (g.Lod == 0) Count("Ghaf tree");
        var s = g.S; var f = g.F;
        Color bark = new Color(.33f, .27f, .21f);
        float h = 3.4f * scale;
        int trunks = g.Lod == 0 ? r.Int(2, 4) : 1;
        for (int i = 0; i < trunks; i++)
        {
            float a = i * 2.1f + r.Range(0, 1);
            Vector3 tip = p + new Vector3(Mathf.Cos(a) * 1.0f * scale, h, Mathf.Sin(a) * 1.0f * scale);
            g.PushM(Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, (tip - p).normalized), Vector3.one));
            s.Cyl(Vector3.zero, (tip - p).magnitude, .22f * scale, .12f * scale, g.Lod == 0 ? 6 : 4, bark, 0, false);
            g.Pop();
        }
        Color leaf = Color.Lerp(new Color(.40f, .48f, .30f), new Color(.34f, .44f, .26f), r.V), leafTip = leaf * 1.18f;
        int clumps = g.Lod == 0 ? 11 : 3;
        for (int i = 0; i < clumps; i++)
        {
            float a = i * 2.4f + r.Range(-.3f, .3f), d = (i == 0 ? 0 : r.Range(1.0f, 2.6f)) * scale;
            Vector3 c = p + new Vector3(Mathf.Cos(a) * d, h + r.Range(.4f, 1.3f) * scale - d * .25f, Mathf.Sin(a) * d);
            Vector3 size = new Vector3(r.Range(1.2f, 1.9f), r.Range(.6f, 1.0f), r.Range(1.2f, 1.9f)) * scale * (g.Lod == 0 ? 1 : 1.5f);
            Color tint = leaf * r.Range(.9f, 1.08f);
            if (HasAtlas && i > 4) continue;                                   // real branch cards carry the canopy; blobs are only the dark core
            f.Blob(c, size * (g.Lod == 0 ? (HasAtlas ? .5f : .78f) : (HasAtlas ? .75f : 1f)), g.Lod == 0 ? 9 : 6, g.Lod == 0 ? 6 : 3, tint * (HasAtlas ? .42f : .62f), leafTip * (HasAtlas ? .7f : r.Range(.9f, 1f)), r, .2f);
        }
        Vector3 crown = p + Vector3.up * (h + .7f * scale);
        if (HasAtlas) BranchCards(g, crown, new Vector3(2.9f, 1.15f, 2.9f) * scale, g.Lod == 0 ? 64 : 16, new Color(.95f, 1f, .9f), (g.Lod == 0 ? 1.7f : 2.6f) * scale, r.Int(0, 1 << 30), .4f, AtlasGhaf);
        else if (g.Lod == 0) LeafCards(g, crown, new Vector3(2.9f, 1.1f, 2.9f) * scale, 34, leaf, leafTip, 1.15f * scale, r.Int(0, 1 << 30), .35f);
        if (collider) g.TreeCollider(p, .3f * scale);
    }

    // ------------------------------------------------------------------ neem / shade tree (dense, darker crown)
    static void NeemTree(G g, Vector3 p, float scale, int seed, bool collider = false)
    {
        if (g.Lod >= 2) return;
        var r = new Rng(seed);
        if (g.Lod == 0) Count("Shade tree (neem)");
        var s = g.S; var f = g.F;
        float h = 2.8f * scale;
        s.Cyl(p, h + 1, .2f * scale, .14f * scale, g.Lod == 0 ? 6 : 4, new Color(.38f, .31f, .24f), 0, false);
        Color leaf = Color.Lerp(new Color(.20f, .36f, .14f), new Color(.27f, .43f, .18f), r.V);
        int clumps = g.Lod == 0 ? 8 : 2;
        for (int i = 0; i < clumps; i++)
        {
            float a = i * 2.4f + r.V, d = i == 0 ? 0 : r.Range(1.0f, 1.6f) * scale;
            Vector3 c = p + new Vector3(Mathf.Cos(a) * d, h + 1.5f * scale + r.Range(-.5f, .8f) * scale, Mathf.Sin(a) * d);
            float sz = (i == 0 ? 1.6f : r.Range(1.0f, 1.3f)) * scale * (g.Lod == 0 ? 1 : 1.5f);
            if (HasAtlas && i > 3) continue;
            f.Blob(c, new Vector3(sz, sz * r.Range(.75f, .95f), sz * r.Range(.85f, 1.1f)) * (g.Lod == 0 ? (HasAtlas ? .55f : .82f) : (HasAtlas ? .8f : 1f)), g.Lod == 0 ? 10 : 6, g.Lod == 0 ? 6 : 3, leaf * (HasAtlas ? .4f : .6f), leaf * (HasAtlas ? .75f : r.Range(1.05f, 1.2f)), r, .18f);
        }
        Vector3 crownN = p + Vector3.up * (h + 1.5f * scale);
        if (HasAtlas) BranchCards(g, crownN, new Vector3(2.3f, 1.9f, 2.3f) * scale, g.Lod == 0 ? 58 : 14, new Color(.92f, .98f, .9f), (g.Lod == 0 ? 1.5f : 2.4f) * scale, r.Int(0, 1 << 30), .15f, AtlasNeem);
        else if (g.Lod == 0) LeafCards(g, crownN, new Vector3(2.3f, 1.9f, 2.3f) * scale, 30, leaf, leaf * 1.25f, 1.0f * scale, r.Int(0, 1 << 30), .1f);
        if (collider) g.TreeCollider(p, .25f * scale);
    }

    // Crossed leaf cards on the canopy shell: breaks up the silhouette with leaves and sky gaps.
    static void LeafCards(G g, Vector3 center, Vector3 radii, int count, Color baseCol, Color tipCol, float cardSize, int seed, float droop)
    {
        var r = new Rng(seed);
        for (int i = 0; i < count; i++)
        {
            // Points biased to the upper and outer shell.
            float az = r.Range(0, Mathf.PI * 2), el = Mathf.Asin(r.Range(-.55f, 1f));
            Vector3 dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
            Vector3 pos = center + Vector3.Scale(dir, radii) * r.Range(.8f, 1.08f) - Vector3.up * droop * (1 - dir.y);
            Vector3 n = Vector3.Scale(dir, new Vector3(1 / radii.x, 1 / radii.y, 1 / radii.z)).normalized;
            float s = cardSize * r.Range(.75f, 1.25f);
            Color col = Color.Lerp(baseCol * .85f, tipCol, Mathf.Clamp01(dir.y * .5f + .5f)) * r.Range(.9f, 1.08f);
            float yaw = r.Range(0, 180);
            Vector3 right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            Vector3 up = Quaternion.AngleAxis(r.Range(-35, 35), right) * Vector3.up;
            g.K.Card(pos, right * s * .5f, up * s * .5f, n, col);
            Vector3 right2 = Vector3.Cross(up, right).normalized;
            g.K.Card(pos, right2 * s * .5f, up * s * .5f, n, col * .95f);
        }
    }

    // ------------------------------------------------------------------ hedges, bougainvillea, flower beds
    static void Hedge(G g, Vector3 c, float len, float depth, float h, Color col, float yaw)
    {
        if (g.Lod >= 2) return;
        g.PushM(Matrix4x4.TRS(c, Quaternion.Euler(0, yaw, 0), Vector3.one));
        float ch = Mathf.Min(.22f, depth * .3f), d2 = depth / 2;
        var prof = new[] { new Vector2(-d2, 0), new Vector2(d2, 0), new Vector2(d2, h - ch), new Vector2(d2 - ch, h), new Vector2(-d2 + ch, h), new Vector2(-d2, h - ch) };
        var edgeCols = new[] { col * .6f, col * .92f, col * 1.08f, col * 1.18f, col * 1.08f, col * .92f };
        g.F.Extrude(prof, -len / 2, len / 2, col, col * .9f, 0, edgeCols);
        if (HasAtlas && g.Lod == 0) HedgeFaces(g, len, depth, h, new Color(.9f, .96f, .88f));
        g.Pop();
        if (g.Lod == 0) Count("Hedge metres", Mathf.RoundToInt(len));
    }

    static void Bougainvillea(G g, Vector3 p, float width, Color col, int seed)
    {
        if (g.Lod >= 2) return;
        var r = new Rng(seed);
        if (g.Lod == 0)
        {
            // Leafy green core plus clusters of bract-coloured cards: reads as a flowering shrub, not a blob.
            int cores = Mathf.Max(1, Mathf.CeilToInt(width * .8f));
            for (int i = 0; i < cores; i++)
                g.F.Blob(p + new Vector3(r.Range(-width / 2, width / 2) * .8f, r.Range(-.2f, .2f), r.Range(-.15f, .15f)), new Vector3(.45f, .38f, .35f), 8, 4, new Color(.18f, .32f, .14f), new Color(.26f, .42f, .18f), r, .15f);
            int cards = Mathf.CeilToInt(width * 9);
            for (int i = 0; i < cards; i++)
            {
                Vector3 c = p + new Vector3(r.Range(-width / 2, width / 2), r.Range(-.35f, .45f), r.Range(-.35f, .35f));
                bool leafy = r.Chance(.22f);
                Color tint = leafy ? (HasAtlas ? new Color(.95f, 1f, .92f) : new Color(.30f, .48f, .2f)) : col * r.Range(.85f, 1.1f);
                Rect reg = leafy ? AtlasBougainvilleaLeaf : AtlasFlower;
                float sz = r.Range(.35f, .6f);
                Vector3 right = Quaternion.Euler(0, r.Range(0, 180), 0) * Vector3.right;
                Vector3 up = Quaternion.AngleAxis(r.Range(-40, 40), right) * Vector3.up;
                Vector3 nrm = (c - p + Vector3.up * .3f).normalized;
                if (HasAtlas)
                {
                    g.K.CardUV(c, right * sz * .5f, up * sz * .5f, nrm, tint, Inset(reg));
                    g.K.CardUV(c, Vector3.Cross(up, right).normalized * sz * .5f, up * sz * .5f, nrm, tint * .95f, Inset(reg));
                }
                else
                {
                    g.K.Card(c, right * sz * .5f, up * sz * .5f, nrm, tint);
                    g.K.Card(c, Vector3.Cross(up, right).normalized * sz * .5f, up * sz * .5f, nrm, tint * .95f);
                }
            }
            Count("Bougainvillea");
            return;
        }
        int n = 2;
        for (int i = 0; i < n; i++)
        {
            Vector3 c = p + new Vector3(r.Range(-width / 2, width / 2), r.Range(-.4f, .5f), r.Range(-.3f, .3f));
            bool green = r.Chance(.25f);
            Color b = green ? new Color(.25f, .40f, .18f) : col;
            g.F.Blob(c, new Vector3(r.Range(.35f, .6f), r.Range(.3f, .5f), r.Range(.3f, .5f)) * (g.Lod == 0 ? 1 : 1.6f), g.Lod == 0 ? 8 : 5, g.Lod == 0 ? 4 : 3, b * .82f, b * 1.12f, r, .12f);
        }
        if (g.Lod == 0) Count("Bougainvillea");
    }

    // Municipal flower bed: soil border with rows of bright flowers (petunias / periwinkle style).
    static void FlowerBed(G g, Vector3 c, float len, float w, float yaw, int seed)
    {
        if (g.Lod >= 2) return;
        var r = new Rng(seed);
        g.PushM(Matrix4x4.TRS(c, Quaternion.Euler(0, yaw, 0), Vector3.one));
        Color a = r.Pick(FlowerColors), b = r.Pick(FlowerColors);
        if (g.Lod == 1)
        {
            g.F.Box(new Vector3(0, .12f, 0), new Vector3(w, .24f, len), Color.Lerp(a, b, .5f), 0, 31);
            g.Pop();
            return;
        }
        g.S.Box(new Vector3(0, .09f, 0), new Vector3(w + .3f, .18f, len + .3f), new Color(.84f, .80f, .72f), 0, 31);
        // Low green groundcover with dense small flower cards in bands of colour (municipal bedding style).
        g.F.Box(new Vector3(0, .24f, 0), new Vector3(w * .96f, .12f, len * .98f), new Color(.2f, .36f, .15f), 0, 31);
        int bands = Mathf.Max(1, Mathf.RoundToInt(w / .5f));
        for (int i = 0; i < bands; i++)
        {
            float x = -w / 2 + (i + .5f) * w / bands;
            Color col = i % 2 == 0 ? a : b;
            int count = Mathf.CeilToInt(len / .32f);
            for (int k = 0; k < count; k++)
            {
                Vector3 fc = new Vector3(x + r.Range(-.12f, .12f), .36f + r.Range(-.04f, .06f), -len / 2 + (k + .5f) * len / count + r.Range(-.1f, .1f));
                float sz = r.Range(.28f, .4f);
                Vector3 right = Quaternion.Euler(0, r.Range(0, 180), 0) * Vector3.right;
                Vector3 up = Quaternion.AngleAxis(r.Range(-50, 50), right) * Vector3.up;
                if (HasAtlas) g.K.CardUV(fc, right * sz * .5f, up * sz * .5f, Vector3.up, col * r.Range(.88f, 1.08f), Inset(AtlasFlower));
                else g.K.Card(fc, right * sz * .5f, up * sz * .5f, Vector3.up, col * r.Range(.88f, 1.08f));
            }
        }
        g.Pop();
        Count("Flower beds");
    }

    static void LawnPatch(G g, Vector3 c, float w, float d, float yaw, float y = .12f)
    {
        if (g.Lod >= 2) return;
        g.PushM(Matrix4x4.TRS(c, Quaternion.Euler(0, yaw, 0), Vector3.one));
        float yy = g.Lod == 0 ? y : y + .17f;
        if (HasAtlas && g.Lod == 0) { LawnTiles(g, w, d, yy); g.Pop(); return; }
        g.S.Quad(new Vector3(-w / 2, yy, -d / 2), new Vector3(-w / 2, yy, d / 2), new Vector3(w / 2, yy, d / 2), new Vector3(w / 2, yy, -d / 2), LawnCol);
        g.Pop();
    }

    // ------------------------------------------------------------------ parked cars (generic, unbranded silhouettes)
    static void Car(G g, Vector3 p, float yaw, Rng r)
    {
        if (g.Lod >= 2) return;
        int type = r.Pick(new[] { 0, 1, 1, 1, 2, 0 }); // UAE streets: mostly SUVs
        Color body = r.Pick(CarColors);
        Color glass = new Color(.08f, .10f, .12f);
        if (g.Lod == 0) Count("Parked car");
        g.PushM(Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one));
        var s = g.S;
        float hwid = type == 1 ? .98f : .9f;
        Vector2[] lower, cabin;
        // Rounded convex profiles (z = length, y = height), counter-clockwise. Index 3 = front face, 5 = bonnet/deck line.
        if (type == 0)
        {
            lower = new[] { new Vector2(-2.2f, .3f), new Vector2(2.15f, .3f), new Vector2(2.33f, .42f), new Vector2(2.4f, .66f), new Vector2(2.28f, .84f), new Vector2(2.0f, .93f), new Vector2(-2.1f, .96f), new Vector2(-2.32f, .88f), new Vector2(-2.38f, .6f), new Vector2(-2.32f, .4f) };
            cabin = new[] { new Vector2(-1.75f, .93f), new Vector2(1.0f, .92f), new Vector2(.42f, 1.36f), new Vector2(.2f, 1.43f), new Vector2(-1.15f, 1.43f), new Vector2(-1.4f, 1.36f) };
        }
        else if (type == 1)
        {
            lower = new[] { new Vector2(-2.35f, .4f), new Vector2(2.32f, .4f), new Vector2(2.47f, .55f), new Vector2(2.52f, .86f), new Vector2(2.42f, 1.08f), new Vector2(2.2f, 1.15f), new Vector2(-2.38f, 1.17f), new Vector2(-2.48f, 1.08f), new Vector2(-2.5f, .7f), new Vector2(-2.45f, .5f) };
            cabin = new[] { new Vector2(-2.38f, 1.14f), new Vector2(1.2f, 1.13f), new Vector2(.82f, 1.74f), new Vector2(.62f, 1.86f), new Vector2(-2.2f, 1.86f), new Vector2(-2.32f, 1.78f) };
        }
        else
        {
            lower = new[] { new Vector2(-2.6f, .45f), new Vector2(2.45f, .45f), new Vector2(2.58f, .6f), new Vector2(2.62f, .9f), new Vector2(2.48f, 1.08f), new Vector2(2.3f, 1.12f), new Vector2(-2.6f, 1.12f), new Vector2(-2.64f, .95f), new Vector2(-2.64f, .55f) };
            cabin = new[] { new Vector2(-.6f, 1.1f), new Vector2(1.25f, 1.1f), new Vector2(.85f, 1.7f), new Vector2(.65f, 1.8f), new Vector2(-.5f, 1.8f), new Vector2(-.58f, 1.72f) };
        }
        // Profiles run along local Z (car length); extrusion along X is the width.
        s.Extrude(lower, -hwid, hwid, body, body, .55f);
        if (g.Lod == 0)
            s.Extrude(cabin, -hwid + .08f, hwid - .08f, glass, glass, .9f, new[] { glass, glass, body, body, body, glass }, .9f);
        else
            s.Extrude(cabin, -hwid + .08f, hwid - .08f, glass, glass, .8f, new[] { glass, glass, body, body, body, glass });
        if (g.Lod == 0)
        {
            float wz = type == 0 ? 1.45f : 1.55f, wr = type == 0 ? .33f : .38f;
            foreach (float z in new[] { -wz, wz })
                foreach (float x in new[] { -hwid + .12f, hwid - .12f })
                {
                    g.PushM(Matrix4x4.TRS(new Vector3(x - .12f * Mathf.Sign(x), wr, z), Quaternion.Euler(0, 0, -90), Vector3.one));
                    s.Cyl(Vector3.zero, .24f, wr, wr, 12, new Color(.05f, .05f, .06f), .1f, true, true);
                    s.Cyl(new Vector3(0, .241f, 0), .01f, wr * .62f, wr * .62f, 10, new Color(.62f, .63f, .65f), .6f, true, false);
                    g.Pop();
                    // Wheel-arch shadow on the body side.
                    float sx = Mathf.Sign(x) * (hwid + .005f);
                    for (int k = 0; k < 6; k++)
                    {
                        float a0 = k * Mathf.PI / 6, a1 = (k + 1) * Mathf.PI / 6, ar = wr + .07f;
                        Vector3 cA = new Vector3(sx, wr, z);
                        Vector3 p0 = cA + new Vector3(0, Mathf.Sin(a0) * ar, Mathf.Cos(a0) * ar), p1 = cA + new Vector3(0, Mathf.Sin(a1) * ar, Mathf.Cos(a1) * ar);
                        if (sx > 0) s.Tri(cA, p0, p1, new Color(.04f, .04f, .045f)); else s.Tri(cA, p1, p0, new Color(.04f, .04f, .045f));
                    }
                }
            float front = lower[3].x, rear = lower[lower.Length - 2].x, ly = lower[3].y + .08f;
            s.Quad(new Vector3(-hwid + .1f, ly - .1f, front + .01f), new Vector3(-hwid + .1f, ly + .05f, front + .01f), new Vector3(-hwid + .45f, ly + .05f, front + .01f), new Vector3(-hwid + .45f, ly - .1f, front + .01f), new Color(.95f, .95f, .9f), .8f);
            s.Quad(new Vector3(hwid - .45f, ly - .1f, front + .01f), new Vector3(hwid - .45f, ly + .05f, front + .01f), new Vector3(hwid - .1f, ly + .05f, front + .01f), new Vector3(hwid - .1f, ly - .1f, front + .01f), new Color(.95f, .95f, .9f), .8f);
            float ry = lower[lower.Length - 3].y - .06f;
            s.Quad(new Vector3(-hwid + .45f, ry - .12f, rear - .01f), new Vector3(-hwid + .45f, ry + .05f, rear - .01f), new Vector3(-hwid + .1f, ry + .05f, rear - .01f), new Vector3(-hwid + .1f, ry - .12f, rear - .01f), new Color(.7f, .05f, .05f), .7f);
            s.Quad(new Vector3(hwid - .1f, ry - .12f, rear - .01f), new Vector3(hwid - .1f, ry + .05f, rear - .01f), new Vector3(hwid - .45f, ry + .05f, rear - .01f), new Vector3(hwid - .45f, ry - .12f, rear - .01f), new Color(.7f, .05f, .05f), .7f);
            if (type == 2) s.Box(new Vector3(0, 1.0f, -1.6f), new Vector3(hwid * 2 - .1f, .1f, 1.9f), new Color(.1f, .1f, .1f), 0, 16);
            float cabinFront = cabin[1].x, roofY = cabin[3].y, deckY = lower[5].y;
            // Grille, B-pillars, door mirrors and (SUV) roof rails.
            s.Quad(new Vector3(-hwid * .55f, lower[3].y - .12f, lower[3].x + .005f), new Vector3(-hwid * .55f, lower[3].y + .1f, lower[3].x + .005f), new Vector3(hwid * .55f, lower[3].y + .1f, lower[3].x + .005f), new Vector3(hwid * .55f, lower[3].y - .12f, lower[3].x + .005f), new Color(.06f, .06f, .07f), .5f);
            foreach (float sx in new[] { -1f, 1f })
            {
                float bx = sx * (hwid - .075f);
                s.Box(new Vector3(bx, (deckY + roofY) * .5f, (cabinFront + cabin[0].x) * .45f), new Vector3(.03f, roofY - deckY, .12f), body, .5f, sx > 0 ? 8 : 4);
                s.Box(new Vector3(sx * (hwid + .1f), deckY + .12f, cabinFront - .15f), new Vector3(.16f, .12f, .1f), body, .5f, 63);
                if (type == 1) s.Box(new Vector3(sx * (hwid - .25f), roofY + .05f, (cabin[3].x + cabin[4].x) * .5f), new Vector3(.05f, .06f, Mathf.Abs(cabin[3].x - cabin[4].x) * .9f), new Color(.12f, .12f, .13f), .4f, 31);
            }
        }
        g.Pop();
    }

    // ------------------------------------------------------------------ street props
    static void FlagPole(G g, Vector3 p, float h, bool flag)
    {
        if (g.Lod >= 2) return;
        g.S.Cyl(p, h, .09f, .06f, 6, new Color(.92f, .92f, .92f), .5f, false);
        if (!flag) return;
        // UAE flag: red vertical band at the hoist, green / white / black horizontal stripes.
        float fw = 3.2f, fh = 1.6f, top = p.y + h - .2f;
        Vector3 o = p + new Vector3(.1f, 0, 0);
        void Panel(float x0, float x1, float y0, float y1, Color c) =>
            g.F.Quad(new Vector3(o.x + x0, top - fh + y0, o.z + Mathf.Sin(x0) * .15f), new Vector3(o.x + x0, top - fh + y1, o.z + Mathf.Sin(x0) * .15f),
                     new Vector3(o.x + x1, top - fh + y1, o.z + Mathf.Sin(x1) * .15f), new Vector3(o.x + x1, top - fh + y0, o.z + Mathf.Sin(x1) * .15f), c, .05f);
        float bandW = fw / 4;
        Panel(0, bandW, 0, fh, new Color(.80f, .07f, .12f));
        for (int i = 0; i < 2; i++)
        {
            float x0 = bandW + i * (fw - bandW) / 2, x1 = bandW + (i + 1) * (fw - bandW) / 2;
            Panel(x0, x1, fh * 2 / 3, fh, new Color(.0f, .45f, .22f));
            Panel(x0, x1, fh / 3, fh * 2 / 3, new Color(.97f, .97f, .97f));
            Panel(x0, x1, 0, fh / 3, new Color(.05f, .05f, .05f));
        }
        if (g.Lod == 0) Count("UAE flag");
    }

    static void WaterFeature(G g, Vector3 c, float w, float d)
    {
        if (g.Lod >= 2) return;
        g.S.Box(c + Vector3.up * .25f, new Vector3(w + .6f, .5f, d + .6f), new Color(.88f, .86f, .80f), .1f, 31);
        g.S.Quad(c + new Vector3(-w / 2, .45f, -d / 2), c + new Vector3(-w / 2, .45f, d / 2), c + new Vector3(w / 2, .45f, d / 2), c + new Vector3(w / 2, .45f, -d / 2), new Color(.10f, .32f, .40f), .95f);
    }

    static void Bench(G g, Vector3 p, float yaw)
    {
        if (g.Lod != 0) return;
        g.PushM(Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one));
        g.S.Box(new Vector3(0, .46f, 0), new Vector3(1.9f, .08f, .5f), new Color(.52f, .36f, .22f), .1f, 31 | 32);
        g.S.Box(new Vector3(0, .75f, .23f), new Vector3(1.9f, .4f, .06f), new Color(.52f, .36f, .22f), .1f, 31);
        foreach (float x in new[] { -.8f, .8f }) g.S.Box(new Vector3(x, .23f, 0), new Vector3(.08f, .46f, .45f), new Color(.2f, .2f, .21f), .3f, 15);
        g.Pop();
    }

    // Abu Dhabi style enclosed, air-conditioned bus shelter.
    static void BusShelter(G g, Vector3 p, float yaw)
    {
        if (g.Lod >= 2) return;
        if (g.Lod == 0) Count("Bus shelter");
        g.PushM(Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one));
        var s = g.S;
        Color frame = new Color(.85f, .86f, .86f), glass = new Color(.35f, .45f, .50f);
        s.Box(new Vector3(0, .1f, 0), new Vector3(7, .2f, 2.6f), new Color(.75f, .74f, .7f), 0, 31);
        s.Box(new Vector3(0, 2.85f, 0), new Vector3(7.6f, .3f, 3.0f), frame, .3f, 63);
        s.Box(new Vector3(0, 1.5f, 0), new Vector3(6.6f, 2.5f, 2.2f), glass, .85f, 15);
        if (g.Lod == 0)
        {
            foreach (float x in new[] { -3.3f, 0f, 3.3f }) s.Box(new Vector3(x, 1.5f, 1.1f), new Vector3(.12f, 2.6f, .12f), frame, .3f, 15);
            s.Box(new Vector3(-3.6f, 1.5f, 0), new Vector3(.25f, 2.6f, 2.4f), new Color(.08f, .38f, .55f), .3f, 15 | 16);
            s.Rect(-.5f, 2.3f, .5f, 2.6f, 1.31f, new Color(.95f, .75f, .1f), .2f);
        }
        g.Pop();
        g.Collider(p + Vector3.up * 1.5f, new Vector3(7, 3, 2.6f), yaw);
    }

    static void ShadePavilion(G g, Vector3 p, float yaw, Color roof)
    {
        if (g.Lod >= 2) return;
        g.PushM(Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one));
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                g.S.Cyl(new Vector3(sx * 2.4f, 0, sz * 2.4f), 3, .12f, .12f, 6, new Color(.92f, .9f, .86f), .2f, false);
        g.S.Cyl(new Vector3(0, 3, 0), 1.6f, 3.6f, .1f, 4, roof, .1f, false, false, Mathf.PI / 4);
        g.S.Cyl(new Vector3(0, 2.95f, 0), .05f, 3.6f, 3.6f, 4, roof * .8f, .1f, false, false, Mathf.PI / 4);
        g.Pop();
    }

    static void PromenadeLamp(G g, Vector3 p)
    {
        if (g.Lod >= 2) return;
        g.S.Cyl(p, 6, .1f, .07f, 6, new Color(.25f, .24f, .22f), .4f, false);
        g.S.Cyl(p + Vector3.up * 6, .5f, .35f, .2f, 8, new Color(.98f, .92f, .75f), .2f, true);
    }
}
