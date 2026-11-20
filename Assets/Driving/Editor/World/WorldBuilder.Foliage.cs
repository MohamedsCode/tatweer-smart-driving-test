using UnityEditor;
using UnityEngine;

// Vegetation art pass: real CC0 foliage textures in one shared atlas (Assets/Driving/World/CC0/WB_FoliageAtlas.png,
// composed from the sources listed in CC0/ASSET_MANIFEST.md), drawn by the existing alpha-tested FoliageCards
// material in the cells' card meshes - so the whole city's vegetation stays one material / one draw per cell.
//  - Date palm: textured diamond leaf-base trunk, V-folded frond cards in phyllotactic whorls, hanging dead skirt.
//  - Ghaf / neem: small dark inner volume wrapped in real branch cards (also at LOD1, so mid-distance trees aren't blobs).
//  - Hedges get leaf-textured faces, lawn patches real grass, shrubs and flower beds real leaf / petal cards.
public static partial class WorldBuilder
{
    const string FoliageAtlasPath = "Assets/Driving/World/CC0/WB_FoliageAtlas.png";

    // Atlas regions (UV, origin bottom-left) - must match the composer's layout.
    static readonly Rect AtlasFrond = new Rect(0f, .5f, .125f, .5f);
    static readonly Rect AtlasDeadFrond = new Rect(.125f, .5f, .125f, .5f);
    static readonly Rect AtlasTrunk = new Rect(.25f, .5f, .25f, .5f);
    static readonly Rect AtlasGeneric = new Rect(.5f, .75f, .25f, .25f);
    static readonly Rect AtlasGrass = new Rect(.75f, .75f, .25f, .25f);
    static readonly Rect AtlasGhaf = new Rect(.5f, .5f, .25f, .25f);
    static readonly Rect AtlasNeem = new Rect(.75f, .5f, .25f, .25f);
    static readonly Rect AtlasHedge = new Rect(0f, .25f, .25f, .25f);
    static readonly Rect AtlasShrub = new Rect(.25f, .25f, .25f, .25f);
    static readonly Rect AtlasBougainvilleaLeaf = new Rect(.5f, .25f, .25f, .25f);
    static readonly Rect AtlasFlower = new Rect(.75f, .25f, .25f, .25f);
    static readonly Rect AtlasOleander = new Rect(0f, 0f, .25f, .25f);
    static readonly Rect AtlasLawn = new Rect(.25f, 0f, .25f, .25f);

    public static Rect DefaultCardRegion = new Rect(0, 0, 1, 1);
    static bool HasAtlas => DefaultCardRegion.width < .99f;

    static Rect Inset(Rect r, float px = 3f) { float d = px / 2048f; return new Rect(r.x + d, r.y + d, r.width - 2 * d, r.height - 2 * d); }

    static Texture2D FoliageAtlas()
    {
        var ti = AssetImporter.GetAtPath(FoliageAtlasPath) as TextureImporter;
        if (!ti) return null;
        bool dirty = false;
        if (!ti.mipMapsPreserveCoverage || ti.maxTextureSize != 2048 || !ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp)
        {
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = .45f;
            ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 2; ti.maxTextureSize = 2048;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_6x6 });
            dirty = true;
        }
        if (dirty) ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageAtlasPath);
    }

    // ------------------------------------------------------------------ textured date palm
    static void TexturedDatePalm(G g, Vector3 p, float h, int seed, bool collider)
    {
        var r = new Rng(seed);
        if (g.Lod == 0) Count("Date palm");
        var k = g.K;
        Vector3 lean = new Vector3(r.Range(-.35f, .35f), 0, r.Range(-.35f, .35f));
        float rad = r.Range(.24f, .3f);
        Color bark = Color.white * r.Range(.86f, 1.0f); bark.a = 1;
        TexturedTrunk(k, p, h, lean, rad, g.Lod == 0 ? 8 : 6, Inset(AtlasTrunk), bark, 1.45f, g.Lod == 0 ? 7 : 3);
        Vector3 top = p + Vector3.up * h + lean;
        // living fronds: grey-green (date palms are glaucous), three whorls by phyllotaxis
        int fronds = g.Lod == 0 ? 22 : 11, segs = g.Lod == 0 ? 6 : 2;
        Color green = Color.Lerp(new Color(.86f, .92f, .82f), new Color(1f, 1f, .9f), r.V);
        for (int i = 0; i < fronds; i++)
        {
            float az = i * 137.5f * Mathf.Deg2Rad + r.Range(-.12f, .12f);
            float layer = i / (float)fronds;
            float elev = Mathf.Lerp(66, -30, layer) + r.Range(-7, 7);
            float len = r.Range(3.4f, 4.3f) * (layer < .15f ? .72f : 1f);
            Color c = green * r.Range(.88f, 1.06f) * Mathf.Lerp(1.05f, .82f, layer); c.a = 1;   // lower fronds sit in the crown's shade
            FrondCard(k, top + Vector3.up * .15f, az, elev, len, len * .25f, segs, Inset(AtlasFrond), c, .32f, .36f);
        }
        if (g.Lod == 0)
        {
            // dead-frond skirt hanging under the crown
            int dead = r.Int(5, 8);
            for (int i = 0; i < dead; i++)
            {
                float az = r.Range(0, Mathf.PI * 2);
                Color c = new Color(.95f, .92f, .86f) * r.Range(.8f, 1f); c.a = 1;
                FrondCard(k, top - Vector3.up * r.Range(.25f, .6f), az, r.Range(-82, -64), r.Range(2.2f, 3.0f), .62f, 3, Inset(AtlasDeadFrond), c, .15f, .1f);
            }
            if (r.Chance(.35f))
                for (int i = 0; i < 3; i++)
                {
                    float a = r.Range(0, Mathf.PI * 2);
                    g.F.Blob(top + new Vector3(Mathf.Cos(a) * .5f, -.85f, Mathf.Sin(a) * .5f), new Vector3(.2f, .34f, .2f), 6, 4, new Color(.48f, .25f, .09f), new Color(.72f, .44f, .16f), r, .35f);   // date bunches
                }
        }
        if (collider) g.TreeCollider(p, .35f);
    }

    // Cylinder trunk mapped to an atlas region that repeats every 'repeatH' metres (bands split at each repeat so the
    // texture never wraps inside the atlas). Slight flare at the foot.
    static void TexturedTrunk(MB k, Vector3 p, float h, Vector3 lean, float rad, int sides, Rect reg, Color tint, float repeatH, int segs)
    {
        var cuts = new System.Collections.Generic.List<float> { 0, h };
        for (int i = 1; i < segs; i++) cuts.Add(h * i / segs);
        for (float y = repeatH; y < h; y += repeatH) cuts.Add(y);
        cuts.Sort();
        var col = MB.Col(tint, 0f);                                             // trunks: no flutter (the crown sway leans them)
        Vector3 Center(float y) { float t = y / h; return p + Vector3.up * y + lean * t * t; }
        float Radius(float y) { float t = y / h; float flare = y < .9f ? Mathf.Lerp(1.45f, 1f, y / .9f) : 1f; return rad * (1.06f - t * .14f) * flare; }
        for (int b = 0; b + 1 < cuts.Count; b++)
        {
            float y0 = cuts[b], y1 = cuts[b + 1]; if (y1 - y0 < .02f) continue;
            float block = Mathf.Floor((y0 + .001f) / repeatH);
            float v0 = y0 / repeatH - block, v1 = Mathf.Min(1f, y1 / repeatH - block);
            Vector3 c0 = Center(y0), c1 = Center(y1); float r0 = Radius(y0), r1 = Radius(y1);
            const int reps = 2;                                            // the pattern repeats twice around the trunk
            for (int i = 0; i < sides; i++)
            {
                float ua = i * reps / (float)sides, ub = (i + 1) * reps / (float)sides;
                float blk = Mathf.Floor(ua + 1e-4f); float u0 = ua - blk, u1 = Mathf.Min(1f, ub - blk);
                float a0 = i / (float)sides * Mathf.PI * 2, a1 = (i + 1) / (float)sides * Mathf.PI * 2;
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), n1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                int q = k.V.Count;
                k.VertUV(c0 + n0 * r0, n0, col, new Vector2(reg.x + reg.width * u0, reg.y + reg.height * v0));
                k.VertUV(c0 + n1 * r0, n1, col, new Vector2(reg.x + reg.width * u1, reg.y + reg.height * v0));
                k.VertUV(c1 + n0 * r1, n0, col, new Vector2(reg.x + reg.width * u0, reg.y + reg.height * v1));
                k.VertUV(c1 + n1 * r1, n1, col, new Vector2(reg.x + reg.width * u1, reg.y + reg.height * v1));
                k.T.Add(q); k.T.Add(q + 2); k.T.Add(q + 3); k.T.Add(q); k.T.Add(q + 3); k.T.Add(q + 1);
            }
        }
    }

    // One frond: a curved rib with a V-folded textured strip (u across the leaf, v from base to tip).
    static void FrondCard(MB k, Vector3 top, float az, float elevDeg, float len, float width, int n, Rect reg, Color tint, float fold, float droop)
    {
        Vector3 dir = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        float e = elevDeg * Mathf.Deg2Rad;
        var rib = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            rib[i] = top + dir * (len * t * Mathf.Cos(e)) + Vector3.up * (len * t * Mathf.Sin(e) - len * droop * t * t);
        }
        int s0 = k.V.Count;
        for (int i = 0; i <= n; i++)
        {
            // wind weight (vertex alpha): rooted at the crown, freest at the tip; leaflet edges flutter a bit more
            float wgt = Mathf.Pow(i / (float)n, 1.3f) * .9f + .04f;
            var col = MB.Col(tint, wgt); var colEdge = MB.Col(tint, Mathf.Min(1f, wgt + .1f));
            Vector3 ribDir = (rib[Mathf.Min(i + 1, n)] - rib[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 up = Vector3.Cross(ribDir, side).normalized; if (up.y < 0) up = -up;
            float hw = width * .5f, v = reg.y + reg.height * i / n;
            k.VertUV(rib[i] - side * hw + up * hw * fold, (up - side * .35f).normalized, colEdge, new Vector2(reg.xMin, v));
            k.VertUV(rib[i], up, col, new Vector2(reg.center.x, v));
            k.VertUV(rib[i] + side * hw + up * hw * fold, (up + side * .35f).normalized, colEdge, new Vector2(reg.xMax, v));
        }
        for (int i = 0; i < n; i++)
        {
            int a = s0 + i * 3, b = a + 3;
            k.T.Add(a); k.T.Add(b); k.T.Add(b + 1); k.T.Add(a); k.T.Add(b + 1); k.T.Add(a + 1);
            k.T.Add(a + 1); k.T.Add(b + 1); k.T.Add(b + 2); k.T.Add(a + 1); k.T.Add(b + 2); k.T.Add(a + 2);
        }
    }

    // Crossed branch cards on a canopy shell, mapped to an atlas region (real leaf texture: tints stay near white).
    static void BranchCards(G g, Vector3 center, Vector3 radii, int count, Color tint, float cardSize, int seed, float droop, Rect reg)
    {
        var r = new Rng(seed);
        reg = Inset(reg);
        for (int i = 0; i < count; i++)
        {
            float az = r.Range(0, Mathf.PI * 2), el = Mathf.Asin(r.Range(-.45f, 1f));
            Vector3 dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
            Vector3 pos = center + Vector3.Scale(dir, radii) * r.Range(.72f, 1.05f) - Vector3.up * droop * (1 - dir.y);
            Vector3 n = Vector3.Scale(dir, new Vector3(1 / radii.x, 1 / radii.y, 1 / radii.z)).normalized;
            float s = cardSize * r.Range(.8f, 1.25f);
            float shade = Mathf.Lerp(.72f, 1.08f, Mathf.Clamp01(dir.y * .5f + .5f)) * r.Range(.9f, 1.06f);   // darker underside
            Color col = tint * shade; col.a = 1;
            Vector3 outward = new Vector3(dir.x, 0, dir.z).normalized; if (outward.sqrMagnitude < .1f) outward = Vector3.forward;
            // branch card leans outward and droops (texture base towards the trunk)
            Vector3 right = Vector3.Cross(Vector3.up, outward).normalized;
            Vector3 up = Quaternion.AngleAxis(r.Range(-25, 35), right) * outward;
            up = (up + Vector3.up * r.Range(.2f, .7f)).normalized;
            g.K.CardUV(pos, right * s * .5f, up * s * .5f, n, col, reg);
            Vector3 right2 = Vector3.Cross(up, right).normalized;
            g.K.CardUV(pos, right2 * s * .5f, up * s * .5f, n, col * .95f, reg);
        }
    }

    // Leaf-textured faces on a hedge (sides + top), tiled about once per metre. LOD0 only.
    static void HedgeFaces(G g, float len, float depth, float h, Color tint)
    {
        var reg = Inset(AtlasHedge, 4);
        int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.1f));
        float d2 = depth / 2 + .025f, step = len / n;
        Color c = tint; c.a = 1;
        for (int i = 0; i < n; i++)
        {
            float z = -len / 2 + (i + .5f) * step;
            float hz = step * .5f + .01f;
            // sides
            g.K.CardUV(new Vector3(d2, h * .5f, z), new Vector3(0, 0, hz), new Vector3(0, h * .5f, 0), Vector3.right, c, reg, 0f, .06f);
            g.K.CardUV(new Vector3(-d2, h * .5f, z), new Vector3(0, 0, -hz), new Vector3(0, h * .5f, 0), Vector3.left, c, reg, 0f, .06f);
            // top
            g.K.CardUV(new Vector3(0, h + .02f, z), new Vector3(0, 0, hz), new Vector3(d2, 0, 0), Vector3.up, c * 1.05f, reg, .06f, .06f);
        }
        // end caps
        foreach (float sgn in new[] { -1f, 1f })
            g.K.CardUV(new Vector3(0, h * .5f, sgn * (len / 2 + .025f)), new Vector3(d2, 0, 0), new Vector3(0, h * .5f, 0), new Vector3(0, 0, sgn), c * .95f, reg, 0f, .06f);
    }

    // Lawn patch with the real grass texture, tiled every ~2.5 m (LOD0).
    static void LawnTiles(G g, float w, float d, float y)
    {
        var reg = Inset(AtlasLawn, 4);
        int nx = Mathf.Max(1, Mathf.RoundToInt(w / 2.5f)), nz = Mathf.Max(1, Mathf.RoundToInt(d / 2.5f));
        float sx = w / nx, sz = d / nz;
        Color c = new Color(.7f, .8f, .64f);                               // irrigated lawn, not neon
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
                g.K.CardUV(new Vector3(-w / 2 + (i + .5f) * sx, y, -d / 2 + (j + .5f) * sz), new Vector3(sx * .5f + .005f, 0, 0), new Vector3(0, 0, sz * .5f + .005f), Vector3.up, c, reg, 0f, 0f);
    }
}
