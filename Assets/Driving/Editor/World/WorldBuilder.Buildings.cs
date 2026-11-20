using System.Collections.Generic;
using UnityEngine;

public static partial class WorldBuilder
{
    // ------------------------------------------------------------------ Abu Dhabi palette (sRGB)
    static readonly Color[] WallSand = {
        new Color(.86f, .78f, .63f), new Color(.92f, .88f, .79f), new Color(.95f, .94f, .90f), new Color(.83f, .69f, .53f),
        new Color(.80f, .78f, .73f), new Color(.89f, .77f, .58f), new Color(.88f, .73f, .63f), new Color(.97f, .96f, .93f),
        new Color(.77f, .71f, .61f), new Color(.91f, .84f, .71f), new Color(.84f, .80f, .70f), new Color(.93f, .86f, .74f) };
    static readonly Color[] WallModern = {
        new Color(.96f, .96f, .95f), new Color(.86f, .86f, .85f), new Color(.92f, .90f, .86f), new Color(.70f, .70f, .70f), new Color(.88f, .84f, .78f) };
    static readonly Color[] Trims = {
        new Color(.97f, .96f, .93f), new Color(.93f, .89f, .80f), new Color(.52f, .40f, .28f), new Color(.36f, .30f, .24f),
        new Color(.62f, .60f, .57f), new Color(.70f, .48f, .34f), new Color(.80f, .70f, .52f) };
    static readonly Color[] Glasses = {
        new Color(.12f, .21f, .26f), new Color(.17f, .29f, .37f), new Color(.21f, .23f, .24f), new Color(.15f, .27f, .27f),
        new Color(.27f, .36f, .43f), new Color(.24f, .21f, .17f), new Color(.30f, .40f, .44f) };
    static readonly Color[] Metals = {
        new Color(.30f, .26f, .20f), new Color(.17f, .17f, .18f), new Color(.43f, .30f, .19f), new Color(.88f, .87f, .84f),
        new Color(.19f, .32f, .24f), new Color(.58f, .50f, .38f), new Color(.40f, .14f, .12f) };
    static readonly Color[] SignColors = {
        new Color(.78f, .12f, .12f), new Color(.08f, .45f, .25f), new Color(.10f, .27f, .60f), new Color(.93f, .73f, .14f),
        new Color(.95f, .95f, .95f), new Color(.92f, .45f, .10f), new Color(.04f, .50f, .52f), new Color(.45f, .08f, .16f),
        new Color(.12f, .12f, .14f), new Color(.55f, .25f, .60f) };
    static readonly Color[] ShadeSail = {
        new Color(.94f, .93f, .89f), new Color(.86f, .78f, .62f), new Color(.17f, .32f, .25f), new Color(.15f, .22f, .38f),
        new Color(.48f, .14f, .16f), new Color(.68f, .64f, .58f) };
    static readonly Color Paving = new Color(.80f, .77f, .71f);
    static readonly Color PavingWarm = new Color(.82f, .74f, .64f);
    static readonly Color Asphalt = new Color(.26f, .26f, .27f);
    static readonly Color LawnCol = new Color(.32f, .52f, .18f);
    static readonly Color Gold = new Color(.86f, .70f, .36f);
    static readonly Color DarkWood = new Color(.36f, .23f, .14f);

    class Fac
    {
        public Color Wall, Trim, Glass, Accent, Metal;
        public int Win;        // 0 framed rect, 1 arched, 2 tall pairs, 3 ribbon, 4 curtain, 5 mashrabiya screened
        public float WinW = 1.6f, WinH = 1.8f, Bay = 3.4f;
        public bool Frames = true, Sills = true, Bands, Balconies, AC, Louvres;
        public Color Rail;
    }

    static string Sig(params object[] parts) => string.Join("|", parts);

    // ------------------------------------------------------------------ facade elements (frame: x across, y up, outward -Z)
    static void PushFace(G g, Vector3 baseCenter, Vector3 size, int side)
    {
        Vector3 dir = Quaternion.Euler(0, side * 90, 0) * Vector3.forward;
        float half = side % 2 == 0 ? size.z * .5f : size.x * .5f;
        float yaw = new[] { 180f, -90f, 0f, 90f }[side];
        g.Push(baseCenter + dir * half, yaw);
    }

    static float FaceWidth(Vector3 size, int side) => side % 2 == 0 ? size.x : size.z;

    // Building mass with chamfered vertical corners, a darker stone plinth and a projecting cornice.
    // Distant LOD stays a plain box. Facade elements keep working because the faces stay at +/- half size.
    static void MassBox(G g, Vector3 baseC, Vector3 size, Color wall, float chamfer, Color trim, float gloss = 0, bool plinth = true, bool cornice = true)
    {
        var s = g.S;
        if (g.Lod >= 2 || chamfer <= 0) { s.Box(baseC + Vector3.up * size.y / 2, size, wall, gloss, 31); return; }
        float hx = size.x / 2, hz = size.z / 2, c = Mathf.Min(chamfer, Mathf.Min(hx, hz) * .3f);
        Vector2[] Ring(float grow) => new[] {
            new Vector2(hx - c, -hz - grow), new Vector2(hx + grow, -hz + c), new Vector2(hx + grow, hz - c), new Vector2(hx - c, hz + grow),
            new Vector2(-hx + c, hz + grow), new Vector2(-hx - grow, hz - c), new Vector2(-hx - grow, -hz + c), new Vector2(-hx + c, -hz - grow) };
        Prism(s, baseC, Ring(0), 0, size.y, wall, gloss, true);
        if (plinth && gloss < .5f) Prism(s, baseC, Ring(.06f), 0, .55f, Color.Lerp(wall, new Color(.45f, .40f, .34f), .45f), .05f, false);
        if (cornice && g.Lod == 0) Prism(s, baseC, Ring(.12f), size.y - .32f, size.y + .02f, trim, .08f, true);
    }

    // Vertical prism from a CCW (x,z) footprint; flat-shaded sides, optional top cap.
    static void Prism(MB s, Vector3 b, Vector2[] ring, float y0, float y1, Color col, float gloss, bool cap)
    {
        int n = ring.Length;
        for (int i = 0; i < n; i++)
        {
            Vector2 p = ring[i], q = ring[(i + 1) % n];
            s.Quad(b + new Vector3(p.x, y0, p.y), b + new Vector3(p.x, y1, p.y), b + new Vector3(q.x, y1, q.y), b + new Vector3(q.x, y0, q.y), col, gloss);
        }
        if (!cap) return;
        Vector3 top = b + Vector3.up * y1;
        for (int i = 1; i < n - 1; i++)
            s.Tri(top + new Vector3(ring[0].x, 0, ring[0].y), top + new Vector3(ring[i + 1].x, 0, ring[i + 1].y), top + new Vector3(ring[i].x, 0, ring[i].y), col, gloss);
    }

    // Window surround bar: only the faces that are visible (front + the face toward the opening).
    static void FrameBar(MB s, float cx, float cy, float w, float h, float depth, Color c, int innerFace) =>
        s.Box(new Vector3(cx, cy, -depth / 2), new Vector3(w, h, depth), c, .08f, 1 | innerFace);

    static void Window(G g, float x, float yb, float w, float h, Fac f, int style)
    {
        var s = g.S;
        if (g.Lod >= 2) return;
        if (g.Lod == 1)
        {
            if (f.Frames) s.Rect(x - w / 2 - .13f, yb - .13f, x + w / 2 + .13f, yb + h + .13f + (style == 1 ? w * .4f : 0), -.02f, f.Trim, .1f);
            s.Rect(x - w / 2, yb, x + w / 2, yb + h + (style == 1 ? w * .4f : 0), -.04f, f.Glass, .75f);
            return;
        }
        float fr = .13f, depth = .16f;
        if (f.Frames)
        {
            // Protruding surround: head, sill-side and jambs; the glass sits behind it, so the opening reads as recessed.
            if (style != 1) FrameBar(s, x, yb + h + fr / 2, w + fr * 2, fr * 1.3f, depth * 1.15f, f.Trim, 32);
            FrameBar(s, x, yb - fr / 2, w + fr * 2, fr, depth, f.Trim, 16);
            FrameBar(s, x - w / 2 - fr / 2, yb + h / 2, fr, h, depth, f.Trim, 8);
            FrameBar(s, x + w / 2 + fr / 2, yb + h / 2, fr, h, depth, f.Trim, 4);
        }
        else s.Rect(x - w / 2 - .07f, yb - .07f, x + w / 2 + .07f, yb + h + .07f, -.012f, f.Wall * .55f, .05f); // shadowed reveal
        s.Rect(x - w / 2, yb, x + w / 2, yb + h, -.025f, f.Glass, .85f);
        if (h > 1.4f && style != 4) s.Rect(x - w / 2, yb + h * .72f - .025f, x + w / 2, yb + h * .72f + .025f, -.04f, f.Metal, .3f); // transom
        if (style == 1)
        {
            // Arched head: glass fan with a trim surround.
            Vector3 c = new Vector3(x, yb + h, -.025f), cb = new Vector3(x, yb + h, -.02f);
            int n = 6;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI - i * Mathf.PI / n, a1 = Mathf.PI - (i + 1) * Mathf.PI / n;
                float r = w / 2, rb = w / 2 + fr;
                if (f.Frames) s.Tri(cb - new Vector3(0, 0, .14f), cb - new Vector3(0, 0, .14f) + new Vector3(Mathf.Cos(a0) * rb, Mathf.Sin(a0) * rb, 0), cb - new Vector3(0, 0, .14f) + new Vector3(Mathf.Cos(a1) * rb, Mathf.Sin(a1) * rb, 0), f.Trim, .1f);
                s.Tri(c, c + new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0), c + new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0), f.Glass, .85f);
            }
        }
        if (style == 5)
        {
            // Mashrabiya lattice in front of the glass.
            for (int i = 1; i < 4; i++) s.Rect(x - w / 2 + w * i / 4 - .035f, yb, x - w / 2 + w * i / 4 + .035f, yb + h, -.09f, f.Accent, .1f);
            for (int i = 1; i < 6; i++) s.Rect(x - w / 2, yb + h * i / 6 - .035f, x + w / 2, yb + h * i / 6 + .035f, -.10f, f.Accent, .1f);
        }
        else if (style != 4 && w > 1.1f)
            s.Rect(x - .035f, yb, x + .035f, yb + h, -.06f, f.Trim, .1f); // mullion
        if (f.Sills) s.Box(new Vector3(x, yb - .07f, -.12f), new Vector3(w + .35f, .1f, .24f), f.Trim, .1f, 1 | 16);
        if (f.Louvres && style != 1)
            for (int i = 0; i < 4; i++) s.Box(new Vector3(x - w / 2 + (i + .5f) * w / 4, yb + h / 2, -.25f), new Vector3(.06f, h + .2f, .35f), f.Accent, .05f, 1 | 4 | 8);
    }

    static void Balcony(G g, float x, float y, float w, Fac f)
    {
        if (g.Lod >= 2) return;
        var s = g.S;
        s.Box(new Vector3(x, y, -.7f), new Vector3(w, .2f, 1.4f), f.Wall, 0, 1 | 4 | 8 | 16 | 32);
        if (g.Lod == 1) return;
        s.Rect(x - w / 2 + .05f, y + .1f, x + w / 2 - .05f, y + 1.05f, -1.36f, f.Rail, f.Rail.b > .3f && f.Rail.r < .4f ? .7f : .2f);
        s.Box(new Vector3(x, y + 1.08f, -1.36f), new Vector3(w, .07f, .08f), f.Metal, .3f, 1 | 16);
        int posts = Mathf.Max(2, Mathf.RoundToInt(w / 1.1f));
        for (int i = 0; i <= posts; i++) s.Box(new Vector3(x - w / 2 + .04f + i * (w - .08f) / posts, y + .62f, -1.36f), new Vector3(.05f, 1.0f, .05f), f.Metal, .35f, 1 | 4 | 8);
        s.Box(new Vector3(x, y + .16f, -1.36f), new Vector3(w, .05f, .06f), f.Metal, .3f, 1 | 16);
    }

    static void ACUnit(G g, float x, float y)
    {
        if (g.Lod != 0) return;
        g.S.Box(new Vector3(x, y, -.25f), new Vector3(.85f, .55f, .45f), new Color(.86f, .86f, .84f), .1f, 1 | 4 | 8 | 16 | 32);
        g.S.Rect(x - .3f, y - .2f, x + .3f, y + .2f, -.48f, new Color(.35f, .36f, .37f));
    }

    // Facade systems modelled on the user's reference photos (6-10), rendered as geometry + vertex colour.
    //  6 grouped bands: four framed panes per group, recessed piers between groups (grey cladding office)
    //  7 stone grid: alternating narrow + wide dark windows in a pale travertine frame
    //  8 curtain wall with louvred metal spandrel bands
    //  9 punched paired windows with deep lintels (stucco instead of brick)
    // 10 stone panels with grouped windows on a darker granite sill band
    static void RefGrid(G g, float width, float y0, int floors, float fh, Fac f)
    {
        var s = g.S;
        bool lod0 = g.Lod == 0;
        for (int k = 0; k < floors; k++)
        {
            float y = y0 + k * fh;
            switch (f.Win)
            {
                case 6:
                {
                    int groups = Mathf.Max(1, Mathf.RoundToInt(width / 11f));
                    float gw = width / groups;
                    float wy = y + fh * .38f, wh = fh * .42f;
                    for (int i = 0; i < groups; i++)
                    {
                        float x0 = -width / 2 + i * gw + .9f, x1 = -width / 2 + (i + 1) * gw - .9f;
                        if (!lod0) { s.Rect(x0, wy, x1, wy + wh, -.04f, f.Glass, .8f); continue; }
                        s.Rect(x0 - .08f, wy - .08f, x1 + .08f, wy + wh + .08f, -.03f, f.Metal, .4f);
                        for (int p = 0; p < 4; p++)
                        {
                            float a = Mathf.Lerp(x0, x1, p / 4f) + .06f, b = Mathf.Lerp(x0, x1, (p + 1) / 4f) - .06f;
                            s.Rect(a, wy, b, wy + wh, -.05f, f.Glass * (p % 3 == 1 ? 1.12f : 1f), .85f);
                        }
                        if (k == 0) s.Box(new Vector3(-width / 2 + i * gw, y0 + floors * fh / 2, -.12f), new Vector3(.7f, floors * fh, .24f), f.Wall * .88f, 0, 1 | 4 | 8);
                    }
                    break;
                }
                case 7:
                {
                    float unit = 4.4f;
                    int n = Mathf.Max(1, Mathf.FloorToInt((width - .8f) / unit));
                    float uw = (width - .8f) / n;
                    float wy = y + .55f, wh = fh - 1.25f;
                    for (int i = 0; i < n; i++)
                    {
                        float x = -width / 2 + .4f + i * uw;
                        s.Rect(x + .35f, wy, x + uw * .3f, wy + wh, -.05f, f.Glass, .5f);
                        s.Rect(x + uw * .3f + .35f, wy, x + uw - .35f, wy + wh, -.05f, f.Glass, .5f);
                        if (lod0)
                        {
                            s.Rect(x + uw * .3f + .35f + (uw * .7f - .7f) / 2 - .03f, wy, x + uw * .3f + .35f + (uw * .7f - .7f) / 2 + .03f, wy + wh, -.07f, f.Metal, .3f);
                            for (int b = 1; b < 6; b++) s.Rect(x + .35f, wy + wh * b / 6 - .01f, x + uw - .35f, wy + wh * b / 6 + .01f, -.06f, f.Glass * 1.4f, .2f);
                        }
                    }
                    if (lod0) s.Box(new Vector3(0, y + .25f, -.1f), new Vector3(width, .5f, .2f), f.Wall * 1.03f, .05f, 1 | 16);
                    break;
                }
                case 8:
                {
                    s.Rect(-width / 2 + .3f, y + .9f, width / 2 - .3f, y + fh - .05f, -.04f, f.Glass, .85f);
                    s.Rect(-width / 2 + .3f, y + .05f, width / 2 - .3f, y + .9f, -.05f, f.Accent, .4f);
                    if (lod0)
                    {
                        for (int l = 1; l < 5; l++) s.Box(new Vector3(0, y + .05f + l * .17f, -.1f), new Vector3(width - .6f, .03f, .1f), f.Accent * 1.15f, .5f, 1 | 16);
                        for (float x = -width / 2 + 1.25f; x < width / 2 - .4f; x += 1.25f) s.Box(new Vector3(x, y + fh / 2, -.09f), new Vector3(.07f, fh, .1f), f.Metal, .4f, 1 | 4 | 8);
                    }
                    break;
                }
                case 9:
                {
                    int n = Mathf.Max(1, Mathf.FloorToInt((width - 1) / 3.6f));
                    float uw = (width - 1) / n;
                    float wy = y + .8f, wh = fh - 1.6f;
                    for (int i = 0; i < n; i++)
                    {
                        float cx = -width / 2 + .5f + (i + .5f) * uw, hw = uw * .3f;
                        s.Rect(cx - hw, wy, cx + hw, wy + wh, -.05f, f.Glass, .7f);
                        if (!lod0) continue;
                        s.Box(new Vector3(cx, wy + wh + .2f, -.12f), new Vector3(hw * 2 + .3f, .4f, .24f), f.Trim, .05f, 1 | 16 | 32);
                        s.Box(new Vector3(cx, wy - .06f, -.1f), new Vector3(hw * 2 + .2f, .08f, .2f), f.Trim, .05f, 1 | 16);
                        s.Rect(cx - .03f, wy, cx + .03f, wy + wh, -.07f, f.Metal, .2f);
                        if (f.AC && (i + k) % 5 == 2) ACUnit(g, cx, wy + .4f);
                    }
                    break;
                }
                default:
                {
                    float wy = y + .7f, wh = fh - 1.3f;
                    float[] pattern = { .14f, .14f, .3f, .3f };
                    float x = -width / 2 + 1.0f;
                    int i = 0;
                    while (x < width / 2 - 1.5f)
                    {
                        float w = pattern[i % pattern.Length] * 10;
                        float xe = Mathf.Min(x + w, width / 2 - 1);
                        s.Rect(x, wy, xe, wy + wh, -.05f, f.Glass, .6f);
                        if (lod0)
                        {
                            s.Rect(x - .08f, wy - .08f, xe + .08f, wy + wh + .08f, -.03f, f.Metal, .3f);
                            for (float m = x + 1.0f; m < xe - .3f; m += 1.0f) s.Rect(m - .03f, wy, m + .03f, wy + wh, -.07f, f.Metal, .3f);
                        }
                        x = xe + (i % 2 == 0 ? .9f : 1.6f);
                        i++;
                    }
                    s.Box(new Vector3(0, wy - .2f, -.1f), new Vector3(width, .4f, .2f), f.Accent, .25f, lod0 ? 1 | 16 | 32 : 1);
                    break;
                }
            }
        }
    }

    // Window grid on one face; floors start at y0. 'skipBayAtGround' leaves room for an entrance.
    static void FaceGrid(G g, float width, float y0, int floors, float fh, Fac f, bool balconies, int skipGroundBay = -99, bool backSide = false)
    {
        if (g.Lod >= 2) return;
        if (f.Win >= 6) { RefGrid(g, width, y0, floors, fh, f); return; }
        int bays = Mathf.Max(1, Mathf.FloorToInt((width - 1.2f) / f.Bay));
        float bw = (width - 1.2f) / bays;
        for (int k = 0; k < floors; k++)
        {
            float y = y0 + k * fh;
            if (f.Win == 3 || f.Win == 4)
            {
                // Ribbon/curtain: continuous glazing with mullions.
                float top = f.Win == 4 ? y + fh - .55f : y + .9f + f.WinH;
                float bot = f.Win == 4 ? y + .15f : y + .9f;
                g.S.Rect(-width / 2 + .6f, bot, width / 2 - .6f, top, -.04f, f.Glass, .85f);
                if (g.Lod == 0)
                {
                    float step = f.Win == 4 ? 1.5f : bw;
                    for (float x = -width / 2 + .6f + step; x < width / 2 - .6f - .1f; x += step)
                        g.S.Box(new Vector3(x, (bot + top) / 2, -.1f), new Vector3(.08f, top - bot, .14f), f.Metal, .3f, 1 | 4 | 8);
                }
            }
            else
            {
                for (int b = 0; b < bays; b++)
                {
                    if (k == 0 && b == skipGroundBay) continue;
                    float x = -width / 2 + .6f + bw * (b + .5f);
                    float yb = y + Mathf.Max(.6f, (fh - f.WinH) * .55f);
                    if (f.Win == 2)
                    {
                        Window(g, x - bw * .2f, yb, f.WinW * .45f, f.WinH, f, 0);
                        Window(g, x + bw * .2f, yb, f.WinW * .45f, f.WinH, f, 0);
                    }
                    else Window(g, x, yb, f.WinW, f.WinH, f, f.Win);
                    if (balconies && k > 0 && (b % 2 == 0 || f.Balconies)) Balcony(g, x, y, bw * .86f, f);
                    if (f.AC && backSide && (b + k) % 2 == 0) ACUnit(g, x + f.WinW * .5f + .55f, yb + .3f);
                }
            }
            if (f.Bands && k > 0 && g.Lod == 0) g.S.Box(new Vector3(0, y, -.09f), new Vector3(width + .1f, .26f, .18f), f.Trim, .05f, 1 | 16 | 32);
        }
    }

    // Ground floor shopfronts with sign boards, columns, awnings and fake lettering.
    static void Shopfronts(G g, float width, float gh, Rng r, Fac f)
    {
        if (g.Lod >= 2) return;
        int units = Mathf.Max(1, Mathf.RoundToInt(width / 7f));
        float uw = width / units;
        var s = g.S;
        for (int u = 0; u < units; u++)
        {
            float cx = -width / 2 + uw * (u + .5f);
            Color sign = r.Pick(SignColors);
            Color letters = sign.grayscale > .6f ? new Color(.1f, .12f, .2f) : (r.Chance(.5f) ? Color.white : new Color(.98f, .86f, .3f));
            bool awning = r.Chance(.3f);
            Color awn = r.Pick(SignColors);
            int words = r.Int(2, 5);
            if (g.Lod == 1)
            {
                s.Rect(cx - uw / 2 + .3f, .2f, cx + uw / 2 - .3f, gh * .68f, -.05f, new Color(.25f, .30f, .32f), .7f);
                s.Rect(cx - uw / 2 + .3f, gh * .72f, cx + uw / 2 - .3f, gh * .93f, -.06f, sign, .2f);
                continue;
            }
            s.Rect(cx - uw / 2 + .35f, .2f, cx + uw / 2 - .35f, gh * .68f, -.05f, new Color(.30f, .36f, .38f), .8f);
            s.Rect(cx - .8f, .2f, cx + .8f, 2.5f, -.07f, new Color(.14f, .16f, .17f), .6f);
            s.Box(new Vector3(cx - uw / 2, gh / 2, -.2f), new Vector3(.5f, gh, .4f), f.Trim, .05f, 1 | 4 | 8);
            s.Box(new Vector3(cx, gh * .82f, -.25f), new Vector3(uw - .5f, gh * .22f, .3f), sign, .25f, 1 | 4 | 8 | 16 | 32);
            float lx = cx - (uw - 1.6f) / 2;
            for (int wd = 0; wd < words; wd++)
            {
                float len = (uw - 1.6f) / words * r.Range(.55f, .9f);
                s.Rect(lx, gh * .78f, lx + len, gh * .87f, -.41f, letters, .3f);
                lx += (uw - 1.6f) / words;
            }
            if (awning)
                s.Quad2(new Vector3(cx - uw / 2 + .4f, gh * .69f, -.08f), new Vector3(cx + uw / 2 - .4f, gh * .69f, -.08f), new Vector3(cx + uw / 2 - .4f, gh * .6f, -1.5f), new Vector3(cx - uw / 2 + .4f, gh * .6f, -1.5f), awn, .1f);
        }
        s.Box(new Vector3(width / 2, gh / 2, -.2f), new Vector3(.5f, gh, .4f), f.Trim, .05f, 1 | 4 | 8);
    }

    // Roof parapet, Emirati crenellation (shurafat), water tanks, lift room, AC condensers and dishes.
    static void Roof(G g, Vector3 c, float w, float d, float y, Fac f, Rng r, int crown, bool tanks)
    {
        var s = g.S;
        if (g.Lod >= 2) { s.Box(new Vector3(c.x, y + .45f, c.z), new Vector3(w, .9f, d), f.Wall, 0, 31); return; }
        float ph = crown == 2 ? .6f : 1.05f;
        s.Box(new Vector3(c.x, y + ph / 2, c.z + d / 2 - .15f), new Vector3(w, ph, .3f), f.Wall, 0, 1 | 2 | 16);
        s.Box(new Vector3(c.x, y + ph / 2, c.z - d / 2 + .15f), new Vector3(w, ph, .3f), f.Wall, 0, 1 | 2 | 16);
        s.Box(new Vector3(c.x - w / 2 + .15f, y + ph / 2, c.z), new Vector3(.3f, ph, d - .6f), f.Wall, 0, 4 | 8 | 16);
        s.Box(new Vector3(c.x + w / 2 - .15f, y + ph / 2, c.z), new Vector3(.3f, ph, d - .6f), f.Wall, 0, 4 | 8 | 16);
        if (g.Lod == 0)
        {
            s.Box(new Vector3(c.x, y + ph + .05f, c.z + d / 2 - .15f), new Vector3(w + .2f, .12f, .45f), f.Trim, .05f, 31);
            s.Box(new Vector3(c.x, y + ph + .05f, c.z - d / 2 + .15f), new Vector3(w + .2f, .12f, .45f), f.Trim, .05f, 31);
            if (crown == 1)
            {
                // Stepped merlons along the parapet: a traditional Gulf roofline.
                foreach (int side in new[] { -1, 1 })
                {
                    for (float x = -w / 2 + .5f; x < w / 2 - .3f; x += 1.0f)
                    {
                        s.Box(new Vector3(c.x + x, y + ph + .35f, c.z + side * (d / 2 - .15f)), new Vector3(.5f, .5f, .28f), f.Wall, 0, 1 | 2 | 4 | 8 | 16);
                        s.Box(new Vector3(c.x + x, y + ph + .72f, c.z + side * (d / 2 - .15f)), new Vector3(.24f, .26f, .28f), f.Wall, 0, 1 | 2 | 4 | 8 | 16);
                    }
                }
            }
            if (crown == 3)
            {
                // Pergola frame on the roof terrace.
                for (int i = 0; i < 6; i++) s.Box(new Vector3(c.x - w * .25f + i * w * .1f, y + 3.1f, c.z), new Vector3(.18f, .22f, d * .45f), f.Accent, .05f, 31 | 32);
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                        s.Box(new Vector3(c.x + sx * w * .27f, y + 1.5f, c.z + sz * d * .2f), new Vector3(.25f, 3, .25f), f.Accent, 0, 15);
            }
        }
        if (tanks)
        {
            int n = r.Int(1, 4);
            for (int i = 0; i < n; i++)
                s.Cyl(new Vector3(c.x + w * .3f - i * 1.6f, y, c.z - d * .25f), 1.3f, .6f, .6f, g.Lod == 0 ? 10 : 6, new Color(.94f, .94f, .92f), .2f);
        }
        float lw = Mathf.Min(4, w * .3f), ld = Mathf.Min(4, d * .3f);
        s.Box(new Vector3(c.x - w * .2f, y + 1.5f, c.z + d * .15f), new Vector3(lw, 3, ld), f.Wall, 0, 31);
        if (g.Lod == 0)
        {
            int ac = r.Int(0, 5);
            for (int i = 0; i < ac; i++) s.Box(new Vector3(c.x + w * .25f - i * 1.1f, y + .4f, c.z + d * .3f), new Vector3(.9f, .8f, .7f), new Color(.82f, .83f, .82f), .1f, 31);
            if (r.Chance(.5f)) s.Cyl(new Vector3(c.x + w * .35f, y + .4f, c.z + d * .35f), .25f, .55f, .1f, 8, new Color(.9f, .9f, .9f), .2f, false);
        }
    }

    static Fac RandomFac(Rng r, bool modern, int win)
    {
        var f = new Fac();
        f.Wall = modern ? r.Pick(WallModern) : r.Pick(WallSand);
        f.Trim = modern ? r.Pick(new[] { new Color(.17f, .17f, .18f), new Color(.43f, .30f, .19f), new Color(.92f, .92f, .9f) }) : r.Pick(Trims);
        if (Mathf.Abs(f.Trim.grayscale - f.Wall.grayscale) < .04f) f.Trim = f.Wall * .86f;
        f.Glass = r.Pick(Glasses);
        f.Accent = r.Pick(new[] { new Color(.43f, .30f, .19f), new Color(.30f, .26f, .20f), new Color(.88f, .87f, .84f), new Color(.58f, .50f, .38f), new Color(.70f, .48f, .34f), new Color(.19f, .32f, .24f) });
        f.Metal = r.Pick(Metals);
        f.Rail = r.Chance(.5f) ? new Color(.45f, .60f, .66f) : f.Metal;
        f.Win = win;
        f.WinW = r.Range(1.3f, 2.1f);
        f.WinH = r.Range(1.5f, 2.2f);
        f.Bay = r.Range(3.0f, 4.2f);
        f.Frames = !modern || r.Chance(.3f);
        f.Sills = r.Chance(.7f);
        f.Bands = r.Chance(.5f);
        f.AC = r.Chance(.55f);
        f.Louvres = modern && r.Chance(.35f);
        return f;
    }

    // ------------------------------------------------------------------ villa (Khalifa City / MBZ / Al Mushrif)
    static void Villa(G g, float W, float D, int seed)
    {
        var r = new Rng(seed);
        bool modern = r.Chance(.32f);
        int win = modern ? r.Pick(new[] { 0, 3, 4 }) : r.Pick(new[] { 0, 1, 1, 2, 5, 1 });
        var f = RandomFac(r, modern, win);
        f.WinH = r.Range(1.8f, 2.4f);
        f.WinW = r.Range(1.3f, 1.8f);
        Color fence = r.Chance(.6f) ? f.Wall : r.Pick(WallSand);
        Color gate = r.Pick(Metals);
        float wallH = r.Range(2.3f, 3.0f);
        float hw = W * r.Range(.55f, .68f), hd = D * r.Range(.40f, .50f);
        float fh = r.Range(3.6f, 4.1f);
        int floors = r.Chance(.12f) ? 3 : 2;
        float H = floors * fh;
        float hz = D / 2 - r.Range(8.5f, 10.5f) - hd / 2, hx = r.Range(-1.5f, 1.5f);
        bool wing = r.Chance(.65f); float wingSide = r.Sign, wingW = r.Range(5, 8), wingD = hd * r.Range(.55f, .85f); int wingFloors = r.Chance(.5f) ? 1 : 2;
        int portal = modern ? 3 : r.Int(0, 3);
        int crown = modern ? 2 : (r.Chance(.55f) ? 1 : r.Chance(.5f) ? 3 : 0);
        bool dome = !modern && r.Chance(.22f);
        bool barjeel = !modern && r.Chance(.28f);
        bool penthouse = r.Chance(.45f);
        bool shade = r.Chance(.75f); Color sail = r.Pick(ShadeSail);
        int palms = r.Int(1, 4);
        bool boug = r.Chance(.65f); Color bougCol = r.Pick(BougainvilleaColors);
        float gateSide = r.Sign;
        int cars = r.Int(0, 3);
        int carSeed = r.Int(0, 1 << 30), plantSeed = r.Int(0, 1 << 30), roofSeed = r.Int(0, 1 << 30);
        bool lawnLeft = r.Chance(.5f);
        if (g.Lod == 0)
        {
            Count(modern ? "Villa (modern)" : "Villa (Emirati)");
            designs.Add(Sig("villa", modern, win, crown, portal, dome, barjeel, wing, floors, f.Wall, f.Trim, Mathf.Round(hw), Mathf.Round(hd)));
        }
        var s = g.S;
        float yb = g.Lod == 0 ? .07f : .25f;

        // Plot surface and garden.
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-W / 2, yb, -D / 2), new Vector3(-W / 2, yb, D / 2), new Vector3(W / 2, yb, D / 2), new Vector3(W / 2, yb, -D / 2), modern ? Paving : PavingWarm);
            if (g.Lod == 0)
            {
                float lx = lawnLeft ? -W / 2 + .6f : 1;
                s.Quad(new Vector3(lx, .12f, D / 2 - 8), new Vector3(lx, .12f, D / 2 - .8f), new Vector3(lx + W / 2 - 1.6f, .12f, D / 2 - .8f), new Vector3(lx + W / 2 - 1.6f, .12f, D / 2 - 8), LawnCol);
                s.Quad(new Vector3(-W / 2 + .6f, .12f, -D / 2 + .6f), new Vector3(-W / 2 + .6f, .12f, hz - hd / 2 - 1), new Vector3(W / 2 - .6f, .12f, hz - hd / 2 - 1), new Vector3(W / 2 - .6f, .12f, -D / 2 + .6f), LawnCol * .95f);
            }
        }

        // Boundary walls with pillars, coping, gates.
        if (g.Lod < 2)
        {
            float gw = 5.2f, gx = gateSide * W * .22f, px = -gateSide * W * .3f;
            float z = D / 2 - .2f;
            void FrontRun(float a, float b)
            {
                if (b - a < .3f) return;
                s.Box(new Vector3((a + b) / 2, wallH / 2, z), new Vector3(b - a, wallH, .3f), fence, 0, 1 | 2 | 4 | 8 | 16);
            }
            float g0 = gx - gw / 2, g1 = gx + gw / 2, p0 = px - .7f, p1 = px + .7f;
            var cuts = new List<float> { -W / 2, Mathf.Min(g0, p0), Mathf.Min(g1, p1), Mathf.Max(g0, p0), Mathf.Max(g1, p1), W / 2 };
            FrontRun(cuts[0], cuts[1]); FrontRun(cuts[2], cuts[3]); FrontRun(cuts[4], cuts[5]);
            s.Box(new Vector3(-W / 2 + .15f, wallH / 2, 0), new Vector3(.3f, wallH, D), fence, 0, 4 | 8 | 16);
            s.Box(new Vector3(W / 2 - .15f, wallH / 2, 0), new Vector3(.3f, wallH, D), fence, 0, 4 | 8 | 16);
            s.Box(new Vector3(0, wallH / 2, -D / 2 + .15f), new Vector3(W, wallH, .3f), fence, 0, 1 | 2 | 16);
            s.Box(new Vector3(gx, wallH * .48f, z - .1f), new Vector3(gw, wallH * .92f, .1f), gate, .35f, 1 | 2 | 16);
            s.Box(new Vector3(px, 1.15f, z - .1f), new Vector3(1.3f, 2.3f, .1f), gate, .35f, 1 | 2 | 16);
            if (g.Lod == 0)
            {
                // Coping, pillars with caps and gate bars.
                s.Box(new Vector3(0, wallH + .06f, z), new Vector3(W + .1f, .12f, .42f), f.Trim, .05f, 1 | 2 | 16);
                for (float x = -W / 2; x <= W / 2 + .1f; x += W / Mathf.Max(2, Mathf.Round(W / 4.5f)))
                {
                    if (Mathf.Abs(x - gx) < gw / 2 - .2f || Mathf.Abs(x - px) < .6f) continue;
                    s.Box(new Vector3(x, (wallH + .4f) / 2, z), new Vector3(.62f, wallH + .4f, .62f), fence, 0, 1 | 2 | 4 | 8);
                    s.Box(new Vector3(x, wallH + .48f, z), new Vector3(.78f, .16f, .78f), f.Trim, .05f, 31);
                }
                foreach (float x in new[] { g0, g1 })
                {
                    s.Box(new Vector3(x, (wallH + .9f) / 2, z), new Vector3(.8f, wallH + .9f, .8f), f.Trim, 0, 1 | 2 | 4 | 8 | 16);
                    s.Cyl(new Vector3(x, wallH + .9f, z), .35f, .35f, .02f, 6, Gold, .6f, false);
                }
                for (int i = 0; i < 9; i++) s.Rect(gx - gw / 2 + (i + .5f) * gw / 9 - .05f, .2f, gx - gw / 2 + (i + .5f) * gw / 9 + .05f, wallH * .9f, z - .7f + .55f - .02f, gate * 1.35f, .4f);
                s.Rect(gx - gw / 2, wallH * .62f, gx + gw / 2, wallH * .7f, z - .7f + .55f - .03f, Gold, .6f);
            }
            g.Collider(new Vector3(0, wallH / 2, z), new Vector3(W, wallH, .4f));
            g.Collider(new Vector3(-W / 2 + .15f, wallH / 2, 0), new Vector3(.4f, wallH, D));
            g.Collider(new Vector3(W / 2 - .15f, wallH / 2, 0), new Vector3(.4f, wallH, D));
            g.Collider(new Vector3(0, wallH / 2, -D / 2 + .15f), new Vector3(W, wallH, .4f));
        }

        // Main mass and wing.
        Vector3 hc = new Vector3(hx, 0, hz), hs = new Vector3(hw, H, hd);
        MassBox(g, hc, hs, f.Wall, modern ? .12f : .3f, f.Trim);
        Vector3 wc = new Vector3(hx + wingSide * (hw / 2 + wingW / 2 - .1f), 0, hz + (hd - wingD) / 2 - 1);
        Vector3 ws = new Vector3(wingW, wingFloors * fh, wingD);
        if (wing && hw + wingW < W - 3) MassBox(g, wc, ws, f.Wall * .97f, modern ? .1f : .25f, f.Trim);
        else wing = false;
        if (penthouse) s.Box(hc + new Vector3(-hw * .2f, H + 1.6f, -hd * .15f), new Vector3(hw * .42f, 3.2f, hd * .5f), f.Wall, 0, 31);

        if (g.Lod < 2)
        {
            // Facades: front gets the entrance; sides and back are quieter.
            for (int side = 0; side < 4; side++)
            {
                float fw = FaceWidth(hs, side);
                PushFace(g, hc, hs, side);
                int bays = Mathf.Max(1, Mathf.FloorToInt((fw - 1.2f) / f.Bay));
                FaceGrid(g, fw, 0, floors, fh, f, side == 0 && !modern && r.Chance(.5f), side == 0 ? bays / 2 : -99, side == 2);
                if (modern && side == 0 && g.Lod == 0)
                    for (int k = 1; k < floors; k++) s.Box(new Vector3(0, k * fh, -.9f), new Vector3(fw + 1.2f, .3f, 1.8f), f.Wall, 0, 31 | 32);
                g.Pop();
            }
            if (wing)
                for (int side = 0; side < 4; side++)
                {
                    if (side == (wingSide > 0 ? 3 : 1)) continue;
                    PushFace(g, wc, ws, side);
                    FaceGrid(g, FaceWidth(ws, side), 0, wingFloors, fh, f, false);
                    g.Pop();
                }
            // Entrance portal.
            Vector3 front = hc + new Vector3(0, 0, hd / 2);
            if (portal == 0)
            {
                // Grand double-height arch with columns (majlis entrance).
                float ah = H * .78f, aw = 4.4f;
                s.Box(front + new Vector3(0, ah + .7f, 1.6f), new Vector3(aw + 1.6f, 1.4f, 3.2f), f.Wall, 0, 31 | 32);
                foreach (int sx in new[] { -1, 1 })
                {
                    if (g.Lod == 0) s.Cyl(front + new Vector3(sx * aw / 2, 0, 2.9f), ah, .32f, .28f, 10, f.Trim, .1f, false);
                    else s.Box(front + new Vector3(sx * aw / 2, ah / 2, 2.9f), new Vector3(.6f, ah, .6f), f.Trim, 0, 15);
                    s.Box(front + new Vector3(sx * (aw / 2 + .6f), ah / 2, 1.6f), new Vector3(.8f, ah, 3.2f), f.Wall, 0, 15);
                }
                if (g.Lod == 0) ArchBand(g, front + new Vector3(0, ah - aw / 2, 3.2f), aw / 2, .5f, f.Trim);
            }
            else if (portal == 1)
            {
                s.Box(front + new Vector3(0, fh - .1f, 1.8f), new Vector3(5.6f, .35f, 3.6f), f.Trim, .05f, 31 | 32);
                foreach (int sx in new[] { -1, 1 })
                    s.Cyl(front + new Vector3(sx * 2.4f, 0, 3.3f), fh - .25f, .25f, .25f, g.Lod == 0 ? 10 : 6, f.Trim, .1f, false);
            }
            else if (portal == 2)
            {
                s.Box(front + new Vector3(0, H / 2 + .3f, .9f), new Vector3(5.4f, H + .6f, 1.8f), f.Trim, 0, 31);
                if (g.Lod == 0) ArchBand(g, front + new Vector3(0, fh * 1.2f, 1.82f), 1.6f, .35f, f.Wall);
            }
            else
            {
                // Modern cantilevered entrance canopy.
                s.Box(front + new Vector3(0, fh - .2f, 2.2f), new Vector3(7, .4f, 4.4f), f.Trim, .1f, 31 | 32);
                s.Box(front + new Vector3(2.8f, (fh - .4f) / 2, 4f), new Vector3(.3f, fh - .4f, .3f), f.Trim, .2f, 15);
            }
            // Door.
            PushFace(g, hc, hs, 0);
            s.Rect(-1.3f, .1f, 1.3f, 3.3f, -.06f, modern ? new Color(.2f, .2f, .21f) : DarkWood, .35f);
            if (g.Lod == 0) s.Rect(-1.45f, .1f, 1.45f, 3.45f, -.03f, f.Trim, .1f);
            g.Pop();
        }

        Roof(g, hc, hw, hd, H, f, new Rng(roofSeed), crown, true);
        if (g.Lod == 0 && wing) s.Box(wc + Vector3.up * (ws.y + .4f), new Vector3(ws.x, .8f, ws.z), f.Wall, 0, 15 | 16);
        if (modern && g.Lod < 2) s.Box(hc + Vector3.up * (H + .2f), new Vector3(hw + 1.6f, .4f, hd + 1.6f), f.Trim, .1f, 31 | 32);

        if (dome && g.Lod < 2)
        {
            Vector3 dc = hc + new Vector3(hw * .2f, H, -hd * .1f);
            s.Cyl(dc, 1.2f, 2.3f, 2.3f, g.Lod == 0 ? 16 : 8, f.Wall, 0, false, false);
            s.Dome(dc + Vector3.up * 1.2f, 2.3f, 1.05f, g.Lod == 0 ? 16 : 8, g.Lod == 0 ? 5 : 3, f.Trim.grayscale > .7f ? f.Trim : new Color(.95f, .94f, .9f), .25f);
            if (g.Lod == 0) s.Cyl(dc + Vector3.up * 3.6f, .7f, .08f, .02f, 6, Gold, .7f, false);
        }
        if (barjeel)
        {
            // Wind tower (barjeel) rising from a roof corner.
            Vector3 bc = hc + new Vector3(-hw / 2 + 1.5f, H, hd / 2 - 1.5f);
            s.Box(bc + Vector3.up * 2.4f, new Vector3(2.6f, 4.8f, 2.6f), f.Wall, 0, 31);
            if (g.Lod == 0)
                for (int side = 0; side < 4; side++)
                {
                    PushFace(g, bc, new Vector3(2.6f, 0, 2.6f), side);
                    for (int i = 0; i < 3; i++) s.Rect(-.85f + i * .7f, 1.2f, -.55f + i * .7f, 4.2f, -.03f, new Color(.25f, .2f, .16f));
                    g.Pop();
                    s.Box(bc + new Vector3(0, 4.95f, 0), new Vector3(2.9f, .3f, 2.9f), f.Trim, 0, 31);
                }
        }

        // Shade sail over the parking court, and cars.
        if (g.Lod < 2)
        {
            float gx = gateSide * W * .22f;
            Vector3 sc = new Vector3(gx, 0, D / 2 - 4.6f);
            if (shade)
            {
                float sw = 6.4f, sd = 5.6f;
                if (g.Lod == 0)
                    foreach (int sx in new[] { -1, 1 }) s.Box(sc + new Vector3(sx * sw / 2, 1.4f, -sd / 2), new Vector3(.14f, 2.8f, .14f), new Color(.85f, .85f, .83f), .3f, 15);
                s.Quad2(sc + new Vector3(-sw / 2, 2.85f, -sd / 2), sc + new Vector3(-sw / 2, 2.35f, sd / 2), sc + new Vector3(sw / 2, 2.35f, sd / 2), sc + new Vector3(sw / 2, 2.85f, -sd / 2), sail, .05f);
            }
            var cr = new Rng(carSeed);
            for (int i = 0; i < cars; i++) Car(g, sc + new Vector3((i - (cars - 1) * .5f) * 2.7f, 0, 0), 90 + cr.Range(-4, 4), cr);
        }

        // Garden planting: palms over the wall, bougainvillea spilling over the coping.
        if (g.Lod < 2)
        {
            var pr = new Rng(plantSeed);
            for (int i = 0; i < palms; i++)
            {
                Vector3 pp = new Vector3((lawnLeft ? -1 : 1) * pr.Range(2, W / 2 - 2.5f), .1f, D / 2 - pr.Range(2.5f, 6.5f));
                if (pr.Chance(.7f)) DatePalm(g, pp, pr.Range(5.5f, 8.5f), pr.Int(0, 1 << 30));
                else NeemTree(g, pp, pr.Range(.8f, 1.1f), pr.Int(0, 1 << 30));
            }
            if (pr.Chance(.6f)) GhafTree(g, new Vector3(pr.Range(-W / 3, W / 3), .1f, -D / 2 + 4), pr.Range(.8f, 1.15f), pr.Int(0, 1 << 30));
            if (boug)
            {
                float bx = -gateSide * pr.Range(1, W / 2 - 2);
                Bougainvillea(g, new Vector3(bx, wallH - .3f, D / 2 - .5f), pr.Range(2.5f, 4.5f), bougCol, pr.Int(0, 1 << 30));
            }
            if (g.Lod == 0) Hedge(g, new Vector3(0, .1f, D / 2 - .9f), W - 1.4f, .9f, 1.2f, new Color(.22f, .36f, .17f), 0);
        }

        g.Collider(hc + Vector3.up * H / 2, new Vector3(hw, H, hd));
    }

    // Semicircular arch band in the XY plane (facing +Z), centre at springing line.
    static void ArchBand(G g, Vector3 c, float radius, float band, Color col)
    {
        int n = 10;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI / n, a1 = (i + 1) * Mathf.PI / n;
            Vector3 i0 = c + new Vector3(Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius, 0), i1 = c + new Vector3(Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius, 0);
            Vector3 o0 = c + new Vector3(Mathf.Cos(a0) * (radius + band), Mathf.Sin(a0) * (radius + band), 0), o1 = c + new Vector3(Mathf.Cos(a1) * (radius + band), Mathf.Sin(a1) * (radius + band), 0);
            g.S.Quad(i0, o0, o1, i1, col, .1f);
            g.S.Quad(i1 - Vector3.forward * .4f, i1, i0, i0 - Vector3.forward * .4f, col * .9f, .1f);
        }
    }

    // ------------------------------------------------------------------ apartment block with ground-floor shops
    static void Apartment(G g, float W, float D, int minF, int maxF, bool shops, int seed)
    {
        var r = new Rng(seed);
        bool modern = r.Chance(.4f);
        int win = modern ? r.Pick(new[] { 0, 3, 4, 2, 6, 7, 8, 10 }) : r.Pick(new[] { 0, 0, 2, 1, 5, 3, 9, 9, 7, 10 });
        var f = RandomFac(r, modern, win);
        if (win == 6) { f.Wall = r.Pick(new[] { new Color(.45f, .44f, .43f), new Color(.58f, .56f, .53f), new Color(.70f, .66f, .60f) }); f.Metal = new Color(.85f, .85f, .84f); }
        if (win == 7 || win == 10) { f.Wall = r.Pick(new[] { new Color(.88f, .85f, .78f), new Color(.84f, .82f, .78f), new Color(.92f, .89f, .82f) }); f.Glass = new Color(.16f, .16f, .17f); f.Metal = new Color(.2f, .2f, .21f); f.Accent = new Color(.55f, .42f, .38f); }
        if (win == 8) { f.Glass = new Color(.30f, .45f, .60f); f.Accent = new Color(.78f, .80f, .82f); f.Metal = new Color(.25f, .27f, .30f); }
        if (win == 9) { f.Wall = r.Pick(new[] { new Color(.80f, .62f, .52f), new Color(.86f, .72f, .58f), new Color(.74f, .56f, .44f) }); f.Trim = new Color(.70f, .64f, .54f); }
        f.Balconies = r.Chance(.4f);
        int floors = r.Int(minF, maxF + 1);
        float fh = 3.25f, gh = shops ? 5f : 3.6f;
        float bw = W - r.Range(3, 6), bd = Mathf.Min(D - 12, r.Range(15, 22));
        float bz = D / 2 - 11 - bd / 2;
        float H = gh + floors * fh;
        bool setback = r.Chance(.4f) && floors > 5;
        bool cornerTower = r.Chance(.35f);
        bool feature = r.Chance(.45f);
        Color featureCol = r.Chance(.5f) ? f.Glass : r.Pick(WallSand);
        int crown = r.Pick(new[] { 0, 0, 1, 3, 2 });
        bool balconies = r.Chance(.6f);
        int sigSeed = r.Int(0, 1 << 30), roofSeed = r.Int(0, 1 << 30), lotSeed = r.Int(0, 1 << 30);
        if (g.Lod == 0)
        {
            Count(shops ? "Apartment with shops" : "Apartment");
            designs.Add(Sig("apt", modern, win, floors, setback, cornerTower, feature, crown, balconies, f.Wall, f.Glass, Mathf.Round(bw)));
        }
        var s = g.S;
        Vector3 bc = new Vector3(0, 0, bz);
        int mainF = setback ? floors - 2 : floors;
        float mainH = gh + mainF * fh;
        MassBox(g, bc, new Vector3(bw, mainH, bd), f.Wall, .35f, f.Trim);
        if (g.Lod < 2)
        {
            for (int side = 0; side < 4; side++)
            {
                float fw = FaceWidth(new Vector3(bw, 0, bd), side);
                PushFace(g, bc, new Vector3(bw, 0, bd), side);
                if (shops && side == 0) Shopfronts(g, fw, gh, new Rng(sigSeed), f);
                else if (g.Lod == 0 && side == 0) s.Rect(-1.5f, .1f, 1.5f, 3f, -.05f, new Color(.25f, .3f, .32f), .7f);
                if (shops && side != 0 && g.Lod == 0) FaceGrid(g, fw, 0, 1, gh, f, false);
                FaceGrid(g, fw, gh, mainF, fh, f, balconies && side == 0, -99, side == 2);
                if (g.Lod == 0 && f.Win < 6 && (side == 0 || side == 2))
                {
                    // Pilasters on every other bay boundary give the facade vertical rhythm and depth.
                    int bays = Mathf.Max(1, Mathf.FloorToInt((fw - 1.2f) / f.Bay));
                    float bayW = (fw - 1.2f) / bays;
                    Color pier = Color.Lerp(f.Wall, f.Trim, .35f);
                    for (int k = 0; k <= bays; k += 2)
                        s.Box(new Vector3(-fw / 2 + .6f + k * bayW, gh + (mainH - gh) / 2, -.13f), new Vector3(.42f, mainH - gh, .26f), pier, .05f, 1 | 4 | 8 | 16);
                }
                if (g.Lod < 2 && !(shops && side == 0))
                {
                    // Stone-clad ground storey.
                    Color stoneBase = Color.Lerp(f.Wall, new Color(.55f, .50f, .44f), .4f);
                    s.Box(new Vector3(0, gh / 2, -.05f), new Vector3(fw + .1f, gh, .1f), stoneBase, .08f, 1 | 4 | 8 | 16);
                    if (g.Lod == 0) s.Box(new Vector3(0, gh + .06f, -.12f), new Vector3(fw + .2f, .14f, .24f), f.Trim, .05f, 1 | 16 | 32);
                }
                if (shops && g.Lod == 0) s.Box(new Vector3(0, gh, -.6f), new Vector3(fw + .2f, .3f, 1.2f), f.Trim, .05f, 31 | 32);
                g.Pop();
            }
            if (feature)
            {
                // Vertical feature strip (glass or contrasting stone) breaking up the front facade.
                float fx = r.Range(-bw * .25f, bw * .25f);
                s.Box(bc + new Vector3(fx, (mainH + gh) / 2 + 1, bd / 2 + .4f), new Vector3(3.6f, mainH - gh + 2, .8f), featureCol, featureCol == f.Glass ? .8f : 0, 1 | 2 | 4 | 8 | 16);
            }
        }
        if (cornerTower)
        {
            float tw = Mathf.Min(7, bw * .25f);
            Vector3 tc = bc + new Vector3(bw / 2 - tw / 2 + .5f, 0, bd / 2 - tw / 2 + .5f);
            s.Box(tc + Vector3.up * (mainH + 3) / 2, new Vector3(tw, mainH + 3, tw), f.Trim.grayscale > .5f ? f.Trim : f.Wall * .92f, 0, 31);
            if (g.Lod < 2) for (int side = 0; side < 2; side++) { PushFace(g, tc, new Vector3(tw, 0, tw), side); FaceGrid(g, tw, gh, mainF, fh, f, false); g.Pop(); }
        }
        float topH = mainH;
        if (setback)
        {
            Vector3 sc = bc + new Vector3(0, mainH, -1.2f);
            Vector3 ss = new Vector3(bw - 5, 2 * fh, bd - 4);
            s.Box(sc + Vector3.up * ss.y / 2, ss, f.Wall, 0, 31);
            if (g.Lod < 2) for (int side = 0; side < 4; side++) { PushFace(g, sc, ss, side); FaceGrid(g, FaceWidth(ss, side), 0, 2, fh, f, false); g.Pop(); }
            if (g.Lod == 0) s.Box(bc + new Vector3(0, mainH + .55f, bd / 2 - 1.3f), new Vector3(bw, 1.1f, .25f), new Color(.45f, .6f, .66f), .7f, 1 | 2 | 16);
            topH = mainH + ss.y;
            Roof(g, sc, ss.x, ss.z, topH, f, new Rng(roofSeed), crown, true);
        }
        else Roof(g, bc, bw, bd, topH, f, new Rng(roofSeed), crown, true);
        if (crown == 2 && g.Lod < 2)
        {
            // Decorative crown frame (common on Abu Dhabi mid-rises).
            s.Box(bc + new Vector3(0, topH + 3.2f, bd / 2 - .3f), new Vector3(bw * .5f, .6f, .6f), f.Trim, .05f, 31 | 32);
            foreach (int sx in new[] { -1, 1 }) s.Box(bc + new Vector3(sx * bw * .25f, topH + 1.6f, bd / 2 - .3f), new Vector3(.6f, 3.2f, .6f), f.Trim, .05f, 15);
        }
        if (g.Lod < 2) ParkingFront(g, W, D / 2, 10.5f, new Rng(lotSeed), true);
        g.Collider(bc + Vector3.up * topH / 2, new Vector3(bw, topH, bd));
    }

    // Parking strip between building and road verge: asphalt, bay lines, cars, palms in planters.
    static void ParkingFront(G g, float W, float frontZ, float depth, Rng r, bool palms)
    {
        var s = g.S;
        float y = g.Lod == 0 ? .08f : .25f;
        float z0 = frontZ - depth, z1 = frontZ - .3f;
        s.Quad(new Vector3(-W / 2, y, z0), new Vector3(-W / 2, y, z1), new Vector3(W / 2, y, z1), new Vector3(W / 2, y, z0), Asphalt);
        if (g.Lod == 0)
        {
            s.Quad(new Vector3(-W / 2, .1f, z0 - 1.6f), new Vector3(-W / 2, .1f, z0), new Vector3(W / 2, .1f, z0), new Vector3(W / 2, .1f, z0 - 1.6f), Paving);
            int bays = Mathf.FloorToInt((W - 4) / 2.7f);
            for (int b = 0; b <= bays; b++)
            {
                float x = -W / 2 + 2 + b * 2.7f;
                s.Quad(new Vector3(x - .06f, .095f, z0 + .3f), new Vector3(x - .06f, .095f, z0 + 5.3f), new Vector3(x + .06f, .095f, z0 + 5.3f), new Vector3(x + .06f, .095f, z0 + .3f), new Color(.92f, .92f, .9f));
            }
        }
        int nb = Mathf.FloorToInt((W - 4) / 2.7f);
        for (int b = 0; b < nb; b++)
        {
            bool parked = r.Chance(.55f);
            int carSeed = r.Int(0, 1 << 30);
            if (parked) Car(g, new Vector3(-W / 2 + 2 + (b + .5f) * 2.7f, 0, z0 + 2.8f), r.Chance(.5f) ? 0 : 180, new Rng(carSeed));
        }
        if (palms)
        {
            int seedA = r.Int(0, 1 << 30), seedB = r.Int(0, 1 << 30);
            Planter(g, new Vector3(-W / 2 + 1.2f, 0, frontZ - 2), seedA);
            Planter(g, new Vector3(W / 2 - 1.2f, 0, frontZ - 2), seedB);
        }
    }

    static void Planter(G g, Vector3 p, int seed)
    {
        if (g.Lod >= 2) return;
        g.S.Box(p + new Vector3(0, .4f, 0), new Vector3(1.8f, .8f, 1.8f), new Color(.82f, .78f, .70f), 0, 15 | 16);
        DatePalm(g, p + Vector3.up * .8f, new Rng(seed).Range(4.5f, 6.5f), seed);
    }

    // ------------------------------------------------------------------ office / commercial tower
    static void Office(G g, float W, float D, int minF, int maxF, int seed)
    {
        var r = new Rng(seed);
        int podF = r.Int(1, 4);
        float podH = podF * 4.6f;
        int floors = r.Int(minF, maxF + 1);
        float fh = 3.9f;
        float tw = Mathf.Min(W - 10, r.Range(18, 30)), td = Mathf.Min(D - 18, r.Range(16, 26));
        int shape = r.Pick(new[] { 0, 0, 1, 2, 3, 4, 0, 1 });
        int skin = r.Pick(new[] { 0, 1, 2, 3, 0, 4, 4, 5 });
        int crown = r.Pick(new[] { 0, 1, 2, 3, 0 });
        Color glass = r.Pick(Glasses) * r.Range(.9f, 1.15f);
        Color spandrel = r.Chance(.5f) ? r.Pick(WallModern) : r.Pick(WallSand);
        Color accent = r.Pick(new[] { new Color(.58f, .50f, .38f), new Color(.86f, .86f, .84f), new Color(.30f, .26f, .20f), new Color(.70f, .55f, .35f) });
        Color stone = r.Pick(WallSand);
        Color cladding = r.Pick(new[] { new Color(.45f, .44f, .43f), new Color(.56f, .54f, .51f), new Color(.66f, .63f, .58f) });
        float twist = r.Range(1.2f, 2.4f) * r.Sign;
        int lotSeed = r.Int(0, 1 << 30);
        if (g.Lod == 0)
        {
            Count("Office tower");
            designs.Add(Sig("office", shape, skin, crown, floors, podF, glass, spandrel, Mathf.Round(tw), Mathf.Round(td)));
        }
        var s = g.S;
        float bz = D / 2 - 14 - td / 2;
        Vector3 bc = new Vector3(0, 0, bz);
        // Podium.
        Vector3 ps = new Vector3(Mathf.Min(W - 6, tw + 12), podH, Mathf.Min(D - 16, td + 8));
        Vector3 pc = new Vector3(0, 0, D / 2 - 13 - ps.z / 2);
        MassBox(g, pc, ps, stone, .4f, accent, 0, true, false);
        if (g.Lod < 2)
            for (int side = 0; side < 4; side++)
            {
                PushFace(g, pc, ps, side);
                float fw = FaceWidth(ps, side);
                for (int k = 0; k < podF; k++) s.Rect(-fw / 2 + .8f, k * 4.6f + .3f, fw / 2 - .8f, k * 4.6f + 3.9f, -.05f, glass, .85f);
                if (g.Lod == 0) for (float x = -fw / 2 + 3; x < fw / 2 - 1; x += 3) s.Box(new Vector3(x, podH / 2, -.25f), new Vector3(.4f, podH, .5f), accent, .3f, 1 | 4 | 8);
                g.Pop();
            }
        if (g.Lod < 2)
        {
            s.Box(pc + new Vector3(0, 4.4f, ps.z / 2 + 2.5f), new Vector3(12, .5f, 5), accent, .4f, 31 | 32);
            s.Box(pc + new Vector3(0, podH + .5f, 0), new Vector3(ps.x + .3f, 1, ps.z + .3f), accent, .2f, 15 | 16);
        }
        float th = floors * fh, y0 = podH;
        Vector3 tc = bc + Vector3.up * y0;
        if (shape == 2)
        {
            float rad = Mathf.Min(tw, td) * .55f;
            s.Cyl(tc, th, rad, rad * .97f, g.Lod == 0 ? 28 : g.Lod == 1 ? 16 : 10, glass, .85f, true);
            if (g.Lod < 2) for (int k = 1; k < floors; k += g.Lod == 0 ? 1 : 3) s.Cyl(tc + Vector3.up * (k * fh - .45f), .9f, rad * (1 - .03f * k / floors) + .12f, rad * (1 - .03f * k / floors) + .12f, g.Lod == 0 ? 28 : 16, spandrel, .1f, false);
        }
        else if (shape == 4)
        {
            // Gently twisting tower: stacked floor plates.
            int step = g.Lod == 0 ? 1 : g.Lod == 1 ? 2 : 4;
            for (int k = 0; k < floors; k += step)
            {
                var rot = Quaternion.Euler(0, k * twist, 0);
                float h = fh * Mathf.Min(step, floors - k);
                s.BoxR(tc + Vector3.up * (k * fh + h / 2), new Vector3(tw, h, td), rot, glass, .85f, k + step >= floors ? 31 : 15);
                if (g.Lod < 2) s.BoxR(tc + Vector3.up * (k * fh + .4f), new Vector3(tw + .5f, .8f, td + .5f), rot, spandrel, .1f, 15 | 16);
            }
        }
        else
        {
            int tiers = shape == 3 ? 3 : 1;
            float tierH = th / tiers;
            for (int t = 0; t < tiers; t++)
            {
                float sc = 1 - t * .18f;
                Vector3 size = new Vector3(tw * sc, tierH, td * sc);
                Vector3 c = tc + Vector3.up * (t * tierH);
                if (shape == 1)
                    s.Cyl(c, tierH, size.x * .62f, size.x * .62f, 8, glass, .85f, true, false, Mathf.PI / 8);
                else
                    s.Box(c + Vector3.up * tierH / 2, size, skin == 2 ? spandrel : skin == 5 ? cladding : glass, skin == 2 || skin == 5 ? .1f : .85f, 31);
                if (g.Lod >= 2) continue;
                int fl = Mathf.RoundToInt(tierH / fh);
                if (shape == 1)
                {
                    for (int k = 1; k < fl; k += g.Lod == 0 ? 1 : 3) s.Cyl(c + Vector3.up * (k * fh - .45f), .9f, size.x * .62f + .12f, size.x * .62f + .12f, 8, spandrel, .1f, false, false, Mathf.PI / 8);
                    continue;
                }
                for (int side = 0; side < 4; side++)
                {
                    float fw = FaceWidth(size, side);
                    PushFace(g, c, size, side);
                    if (skin >= 4)
                        RefGrid(g, fw, 0, fl, fh, new Fac { Wall = cladding, Glass = skin == 4 ? new Color(.30f, .45f, .60f) : new Color(.62f, .70f, .74f), Accent = new Color(.80f, .82f, .84f), Metal = skin == 4 ? new Color(.25f, .27f, .30f) : new Color(.86f, .86f, .85f), Trim = spandrel, Win = skin == 4 ? 8 : 6 });
                    else if (skin == 0)
                        for (int k = 1; k < fl; k += g.Lod == 0 ? 1 : 2) s.Box(new Vector3(0, k * fh, -.08f), new Vector3(fw + .1f, 1.0f, .16f), spandrel, .1f, 1 | 16 | 32);
                    else if (skin == 1 && g.Lod == 0)
                        for (float x = -fw / 2 + 1.5f; x < fw / 2 - .5f; x += 1.5f) s.Box(new Vector3(x, tierH / 2, -.2f), new Vector3(.12f, tierH, .4f), accent, .4f, 1 | 4 | 8);
                    else if (skin == 2)
                    {
                        // Punched stone facade with deep vertical windows.
                        int cols = Mathf.FloorToInt(fw / 2.2f);
                        for (int k = 0; k < fl; k++)
                            for (int cIdx = 0; cIdx < cols; cIdx++)
                            {
                                float x = -fw / 2 + (cIdx + .5f) * fw / cols;
                                s.Rect(x - .6f, k * fh + .5f, x + .6f, k * fh + fh - .4f, -.04f, glass, .85f);
                            }
                    }
                    else if (skin == 3 && (side == 0 || side == 3))
                        Mashrabiya(g, fw, tierH, accent);
                    else if (skin == 1)
                        for (int k = 1; k < fl; k += 3) s.Box(new Vector3(0, k * fh, -.08f), new Vector3(fw + .1f, .4f, .16f), spandrel, .1f, 1 | 16);
                    g.Pop();
                }
                if (t < tiers - 1) s.Box(c + Vector3.up * (tierH + .4f), new Vector3(size.x + .2f, .8f, size.z + .2f), spandrel, .1f, 15 | 16);
            }
        }
        float top = y0 + th;
        if (g.Lod < 2)
        {
            if (crown == 1) Wedge(g, tc + Vector3.up * th, tw * (shape == 3 ? .64f : 1), td * (shape == 3 ? .64f : 1), r.Range(5, 10), glass * 1.1f);
            else if (crown == 2) s.Cyl(tc + Vector3.up * th, r.Range(12, 30), .5f, .05f, 6, new Color(.85f, .85f, .85f), .5f, false);
            else if (crown == 3)
            {
                float fw = tw * (shape == 3 ? .64f : 1) + .6f, fd = td * (shape == 3 ? .64f : 1) + .6f;
                foreach (int sx in new[] { -1, 1 }) s.Box(tc + new Vector3(sx * fw / 2, th + 3, 0), new Vector3(.6f, 6, fd), accent, .3f, 31);
                s.Box(tc + new Vector3(0, th + 6, 0), new Vector3(fw, .6f, fd), accent, .3f, 31 | 32);
            }
            else s.Box(tc + Vector3.up * (th + 1.5f), new Vector3(tw * .5f, 3, td * .5f), spandrel, .1f, 31);
            // Forecourt plaza with palms and flags.
            float y = g.Lod == 0 ? .08f : .25f;
            s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), Paving);
            var lr = new Rng(lotSeed);
            for (int i = 0; i < 4; i++) DatePalm(g, new Vector3(-W / 2 + 3 + i * (W - 6) / 3, .1f, D / 2 - 3.5f), lr.Range(6, 8), lr.Int(0, 1 << 30));
            if (lr.Chance(.5f)) for (int i = 0; i < 3; i++) FlagPole(g, new Vector3(-4 + i * 4, .1f, D / 2 - 8), 10, i == 1);
            else WaterFeature(g, new Vector3(0, .1f, D / 2 - 7.5f), 9, 3);
        }
        g.Collider(pc + Vector3.up * podH / 2, ps);
        g.Collider(tc + Vector3.up * th / 2, new Vector3(tw, th, td));
    }

    // Diamond (Al Bahar-style) screen: rhombus panels in front of the glass.
    static void Mashrabiya(G g, float width, float height, Color col)
    {
        if (g.Lod >= 2) return;
        float cw = g.Lod == 0 ? 3f : 6f, ch = g.Lod == 0 ? 4f : 8f;
        for (float y = 0; y < height - ch * .5f; y += ch)
            for (float x = -width / 2 + cw / 2; x < width / 2; x += cw)
            {
                float yy = y + ch / 2, sx = cw * .42f, sy = ch * .42f, z = -.7f;
                g.S.Quad(new Vector3(x, yy - sy, z), new Vector3(x - sx, yy, z), new Vector3(x, yy + sy, z), new Vector3(x + sx, yy, z), col, .25f);
            }
    }

    static void Wedge(G g, Vector3 c, float w, float d, float h, Color col)
    {
        var s = g.S;
        Vector3 a = c + new Vector3(-w / 2, 0, -d / 2), b = c + new Vector3(w / 2, 0, -d / 2), e = c + new Vector3(w / 2, 0, d / 2), f = c + new Vector3(-w / 2, 0, d / 2);
        Vector3 at = a + Vector3.up * h, bt = b + Vector3.up * h;
        s.Quad(at, f, e, bt, col, .85f);
        s.Quad(a, at, bt, b, col, .85f);
        s.Tri(a, f, at, col, .85f);
        s.Tri(b, bt, e, col, .85f);
    }

    // ------------------------------------------------------------------ neighbourhood shopping parade with arcade
    static void ShopParade(G g, float W, float D, int seed)
    {
        var r = new Rng(seed);
        var f = RandomFac(r, r.Chance(.3f), 0);
        int floors = r.Chance(.5f) ? 0 : 1;
        float gh = 5.5f, H = gh + floors * 3.4f;
        float bw = W - 4, bd = r.Range(12, 16);
        float bz = -D / 2 + 2 + bd / 2;
        bool arches = r.Chance(.6f);
        int sigSeed = r.Int(0, 1 << 30), lotSeed = r.Int(0, 1 << 30);
        Color sail = r.Pick(ShadeSail);
        if (g.Lod == 0) { Count("Shopping parade"); designs.Add(Sig("parade", floors, arches, f.Wall, f.Trim, Mathf.Round(bw))); }
        var s = g.S;
        Vector3 bc = new Vector3(0, 0, bz);
        MassBox(g, bc, new Vector3(bw, H, bd), f.Wall, .3f, f.Trim);
        if (g.Lod < 2)
        {
            PushFace(g, bc, new Vector3(bw, 0, bd), 0);
            Shopfronts(g, bw, gh, new Rng(sigSeed), f);
            if (floors > 0) FaceGrid(g, bw, gh, floors, 3.4f, f, false);
            g.Pop();
            // Arcade: columns + roof slab (with arches at LOD0).
            float az = bz + bd / 2 + 1.8f;
            s.Box(new Vector3(0, gh - .2f, az), new Vector3(bw, .5f, 3.6f), f.Wall, 0, 31 | 32);
            int cols = Mathf.FloorToInt(bw / 4.2f);
            for (int i = 0; i <= cols; i++)
            {
                float x = -bw / 2 + i * bw / cols;
                s.Box(new Vector3(x, (gh - .45f) / 2, az + 1.5f), new Vector3(.55f, gh - .45f, .55f), f.Trim, 0, 15);
                if (arches && g.Lod == 0 && i < cols) ArchBand(g, new Vector3(x + bw / cols / 2, gh - .45f - bw / cols / 2 + .25f, az + 1.78f), bw / cols / 2 - .3f, .3f, f.Wall);
            }
            Roof(g, bc, bw, bd, H, f, new Rng(lotSeed), r.Chance(.5f) ? 1 : 0, false);
            // Parking with shade sails in front.
            float y = g.Lod == 0 ? .08f : .25f;
            float pz0 = az + 3.2f, pz1 = D / 2 - .3f;
            s.Quad(new Vector3(-W / 2, y, pz0), new Vector3(-W / 2, y, pz1), new Vector3(W / 2, y, pz1), new Vector3(W / 2, y, pz0), Asphalt);
            var lr = new Rng(lotSeed);
            for (float x = -W / 2 + 4; x < W / 2 - 3; x += 6)
            {
                if (g.Lod == 0) s.Box(new Vector3(x, 1.4f, pz0 + 6.5f), new Vector3(.15f, 2.8f, .15f), new Color(.85f, .85f, .83f), .3f, 15);
                s.Quad2(new Vector3(x - 3, 2.9f, pz0 + .8f), new Vector3(x - 3, 2.6f, pz0 + 6.3f), new Vector3(x + 3, 2.6f, pz0 + 6.3f), new Vector3(x + 3, 2.9f, pz0 + .8f), sail, .05f);
                for (int k = -1; k <= 1; k += 2)
                    if (lr.Chance(.6f)) Car(g, new Vector3(x + k * 1.35f, 0, pz0 + 3.4f), lr.Chance(.5f) ? 0 : 180, new Rng(lr.Int(0, 1 << 30)));
            }
            Planter(g, new Vector3(-W / 2 + 1.5f, 0, D / 2 - 1.5f), lr.Int(0, 1 << 30));
            Planter(g, new Vector3(W / 2 - 1.5f, 0, D / 2 - 1.5f), lr.Int(0, 1 << 30));
        }
        g.Collider(bc + Vector3.up * H / 2, new Vector3(bw, H, bd));
    }

    // ------------------------------------------------------------------ neighbourhood mosque
    static void Mosque(G g, float W, float D, int seed)
    {
        var r = new Rng(seed);
        Color wall = r.Pick(new[] { new Color(.96f, .95f, .91f), new Color(.92f, .87f, .76f), new Color(.88f, .80f, .66f) });
        Color dome = r.Pick(new[] { new Color(.97f, .96f, .93f), new Color(.97f, .96f, .93f), new Color(.80f, .72f, .52f), new Color(.30f, .52f, .55f), new Color(.82f, .68f, .38f) });
        Color trim = r.Pick(new[] { new Color(.78f, .66f, .45f), new Color(.55f, .45f, .32f), new Color(.85f, .83f, .78f) });
        int minarets = r.Chance(.45f) ? 2 : 1;
        bool square = r.Chance(.35f);
        float hw = r.Range(18, 24), hd = r.Range(15, 20), hh = r.Range(7.5f, 9);
        float mh = r.Range(24, 33);
        int lotSeed = r.Int(0, 1 << 30);
        if (g.Lod == 0) { Count("Mosque"); designs.Add(Sig("mosque", minarets, square, wall, dome, Mathf.Round(hw), Mathf.Round(mh))); }
        var s = g.S;
        var f = new Fac { Wall = wall, Trim = trim, Glass = new Color(.20f, .30f, .32f), Accent = trim, Metal = trim, Frames = true, Sills = false, WinW = 1.4f, WinH = 2.6f, Bay = 3.4f, Win = 1 };
        float y = g.Lod == 0 ? .08f : .25f;
        if (g.Lod < 2)
        {
            s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), new Color(.88f, .86f, .80f));
            // Low perimeter wall with arched openings (simplified).
            s.Box(new Vector3(0, .8f, D / 2 - .2f), new Vector3(W, 1.6f, .3f), wall, 0, 1 | 2 | 16);
            s.Box(new Vector3(-W / 2 + .15f, .8f, 0), new Vector3(.3f, 1.6f, D), wall, 0, 4 | 8 | 16);
            s.Box(new Vector3(W / 2 - .15f, .8f, 0), new Vector3(.3f, 1.6f, D), wall, 0, 4 | 8 | 16);
        }
        Vector3 hc = new Vector3(0, 0, -D / 2 + 3 + hd / 2);
        Vector3 hs = new Vector3(hw, hh, hd);
        MassBox(g, hc, hs, wall, .3f, trim);
        if (g.Lod < 2)
        {
            for (int side = 0; side < 4; side++) { PushFace(g, hc, hs, side); FaceGrid(g, FaceWidth(hs, side), .4f, 1, hh - 1, f, false, side == 0 ? 2 : -99); g.Pop(); }
            // Entrance portico with arches.
            Vector3 pc = hc + new Vector3(0, 0, hd / 2 + 2);
            s.Box(pc + Vector3.up * (hh - .6f), new Vector3(hw * .7f, 1.2f, 4), wall, 0, 31 | 32);
            int n = 4;
            for (int i = 0; i <= n; i++)
            {
                float x = -hw * .35f + i * hw * .7f / n;
                s.Box(pc + new Vector3(x, (hh - 1.2f) / 2, 1.6f), new Vector3(.6f, hh - 1.2f, .6f), wall, 0, 15);
                if (g.Lod == 0 && i < n) ArchBand(g, pc + new Vector3(x + hw * .35f / n, hh - 1.2f - hw * .35f / n, 1.92f), hw * .35f / n - .3f, .3f, trim);
            }
            s.Box(hc + Vector3.up * (hh + .3f), new Vector3(hw + .3f, .6f, hd + .3f), trim, .05f, 15 | 16);
            if (g.Lod == 0)
                for (float x = -hw / 2 + .5f; x < hw / 2; x += 1.1f)
                    foreach (int sz in new[] { -1, 1 }) s.Box(hc + new Vector3(x, hh + .9f, sz * hd / 2), new Vector3(.45f, .7f, .3f), wall, 0, 31);
        }
        // Main dome on an octagonal drum, corner domes.
        float dr = Mathf.Min(hw, hd) * .3f;
        int ds = g.Lod == 0 ? 20 : g.Lod == 1 ? 12 : 8, dr_ = g.Lod == 0 ? 6 : 3;
        s.Cyl(hc + Vector3.up * hh, 2.2f, dr + .3f, dr + .3f, 8, wall, 0, false, false, Mathf.PI / 8);
        s.Dome(hc + Vector3.up * (hh + 2.2f), dr, 1.15f, ds, dr_, dome, .35f);
        if (g.Lod < 2)
        {
            s.Cyl(hc + Vector3.up * (hh + 2.2f + dr * 1.15f), 2.2f, .12f, .03f, 6, Gold, .7f, false);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                {
                    Vector3 cc = hc + new Vector3(sx * (hw / 2 - 2), hh, sz * (hd / 2 - 2));
                    s.Cyl(cc, .8f, 1.3f, 1.3f, 8, wall, 0, false, false);
                    s.Dome(cc + Vector3.up * .8f, 1.3f, 1.1f, g.Lod == 0 ? 10 : 6, g.Lod == 0 ? 3 : 2, dome, .35f);
                }
        }
        for (int m = 0; m < minarets; m++)
        {
            float sx = minarets == 1 ? hw / 2 + 2.5f : (m == 0 ? -1 : 1) * (hw / 2 + 2.5f);
            Minaret(g, new Vector3(sx, 0, hc.z + hd / 2 - 1), mh, square, wall, trim, dome, 1);
        }
        if (g.Lod < 2)
        {
            var lr = new Rng(lotSeed);
            for (int i = 0; i < 4; i++) DatePalm(g, new Vector3(-W / 2 + 3 + i * (W - 6) / 3, .1f, D / 2 - 3.5f), lr.Range(6, 8.5f), lr.Int(0, 1 << 30));
            if (g.Lod == 0) Hedge(g, new Vector3(0, .1f, D / 2 - 1.3f), W - 3, .8f, .9f, new Color(.22f, .36f, .17f), 0);
        }
        g.Collider(hc + Vector3.up * hh / 2, hs);
    }

    static void Minaret(G g, Vector3 b, float h, bool square, Color wall, Color trim, Color cap, float scale)
    {
        var s = g.S;
        int sides = g.Lod == 0 ? 8 : 6;
        float baseH = h * .2f, r0 = 1.2f * scale;
        if (square) s.Box(b + Vector3.up * baseH / 2, new Vector3(3.2f, baseH, 3.2f) * scale, wall, 0, 31);
        else s.Cyl(b, baseH, r0 * 1.4f, r0 * 1.4f, 8, wall, 0, true, false, Mathf.PI / 8);
        float shaftH = h * .55f;
        if (square) s.Box(b + Vector3.up * (baseH + shaftH / 2), new Vector3(2.4f, shaftH, 2.4f) * scale, wall, 0, 15);
        else s.Cyl(b + Vector3.up * baseH, shaftH, r0, r0 * .9f, sides, wall, 0, false, sides > 6);
        float by = baseH + shaftH;
        if (g.Lod < 2)
        {
            s.Cyl(b + Vector3.up * (by - .5f), .5f, r0 * .9f, r0 * 1.7f, sides, trim, .05f, true, false);
            if (g.Lod == 0) s.Cyl(b + Vector3.up * by, 1.0f, r0 * 1.7f, r0 * 1.7f, 12, trim * .95f, .1f, false, true);
        }
        float upH = h * .17f;
        if (square) s.Box(b + Vector3.up * (by + upH / 2), new Vector3(1.9f, upH, 1.9f) * scale, wall, 0, 15);
        else s.Cyl(b + Vector3.up * by, upH, r0 * .8f, r0 * .75f, sides, wall, 0, false, sides > 6);
        float ty = by + upH;
        s.Cyl(b + Vector3.up * ty, .4f, r0 * 1.05f, r0 * 1.05f, sides, trim, .05f, true, false);
        if (square) s.Cyl(b + Vector3.up * (ty + .4f), h * .08f, r0 * .9f, .05f, 4, cap, .35f, false, false, Mathf.PI / 4);
        else s.Dome(b + Vector3.up * (ty + .4f), r0 * .85f, 1.6f, g.Lod == 0 ? 10 : 6, g.Lod == 0 ? 4 : 2, cap, .35f);
        if (g.Lod < 2) s.Cyl(b + Vector3.up * (ty + .4f + r0 * 1.35f), 1.6f * scale, .07f * scale, .02f, 5, Gold, .7f, false);
        g.Collider(b + Vector3.up * h / 2, new Vector3(2.6f, h, 2.6f) * scale);
    }

    // ------------------------------------------------------------------ petrol station (unbranded)
    static void PetrolStation(G g, float W, float D, int seed)
    {
        var r = new Rng(seed);
        Color brand = r.Pick(new[] { new Color(.06f, .38f, .62f), new Color(.08f, .50f, .30f), new Color(.80f, .15f, .12f) });
        if (g.Lod == 0) { Count("Petrol station"); designs.Add(Sig("petrol", brand)); }
        var s = g.S;
        float y = g.Lod == 0 ? .08f : .25f;
        s.Quad(new Vector3(-W / 2, y, -D / 2), new Vector3(-W / 2, y, D / 2), new Vector3(W / 2, y, D / 2), new Vector3(W / 2, y, -D / 2), new Color(.70f, .70f, .68f));
        Vector3 cc = new Vector3(0, 0, D / 2 - 13);
        s.Box(cc + Vector3.up * 5.6f, new Vector3(24, 1.1f, 13), new Color(.95f, .95f, .94f), .1f, 63);
        if (g.Lod < 2)
        {
            s.Box(cc + Vector3.up * 5.6f, new Vector3(24.2f, .45f, 13.2f), brand, .2f, 15);
            for (int i = -1; i <= 1; i += 2) for (int k = -1; k <= 1; k++)
                {
                    s.Box(cc + new Vector3(k * 7.5f, 2.6f, i * 3.2f), new Vector3(.5f, 5.2f, .5f), new Color(.85f, .85f, .85f), .3f, 15);
                    if (g.Lod == 0)
                    {
                        s.Box(cc + new Vector3(k * 7.5f, .15f, i * 3.2f), new Vector3(1.4f, .3f, 4.2f), new Color(.8f, .8f, .78f), 0, 31);
                        s.Box(cc + new Vector3(k * 7.5f, 1.05f, i * 3.2f + 1.2f), new Vector3(.8f, 1.8f, .5f), Color.white, .2f, 31);
                    }
                }
            // Shop.
            Vector3 sc = new Vector3(0, 0, -D / 2 + 7);
            s.Box(sc + Vector3.up * 2.4f, new Vector3(16, 4.8f, 9), new Color(.93f, .92f, .9f), 0, 31);
            PushFace(g, sc, new Vector3(16, 0, 9), 0);
            s.Rect(-7, .2f, 7, 3.2f, -.05f, new Color(.25f, .32f, .35f), .8f);
            s.Rect(-7.5f, 3.5f, 7.5f, 4.5f, -.06f, brand, .2f);
            g.Pop();
            // Price totem near the road.
            s.Box(new Vector3(W / 2 - 3, 3.5f, D / 2 - 2), new Vector3(1.8f, 7, .6f), brand, .2f, 31);
            var cr = new Rng(seed + 7);
            for (int i = 0; i < 3; i++) if (cr.Chance(.7f)) Car(g, cc + new Vector3(-7.5f + i * 7.5f, 0, cr.Sign * 5.4f), 90, cr);
        }
        g.Collider(cc + Vector3.up * 5.6f, new Vector3(24, 1.1f, 13));
        g.Collider(new Vector3(0, 2.4f, -D / 2 + 7), new Vector3(16, 4.8f, 9));
    }

    // ------------------------------------------------------------------ mid-distance and far-distance buildings
    static void MidBuilding(G g, float w, float d, float h, Color wall, Color glass, int kind, int seed)
    {
        var s = g.S;
        float fh = kind == 2 ? 3.9f : 3.3f;
        int floors = Mathf.Max(2, Mathf.RoundToInt(h / fh));
        h = floors * fh;
        Color body = kind == 2 ? glass : wall;
        MassBox(g, Vector3.zero, new Vector3(w, h, d), body, kind == 2 ? .5f : .4f, wall * .9f, kind == 2 ? .8f : 0, kind != 2, false);
        if (g.Lod >= 2) return;
        for (int side = 0; side < 4; side++)
        {
            float fw = side % 2 == 0 ? w : d;
            PushFace(g, Vector3.zero, new Vector3(w, 0, d), side);
            int step = g.Lod == 0 ? 1 : 2;
            for (int k = 0; k < floors; k += step)
            {
                float y = k * fh;
                if (kind == 2) s.Rect(-fw / 2 - .02f, y + fh - .9f, fw / 2 + .02f, y + fh - .1f, -.03f, wall, .1f);
                else s.Rect(-fw / 2 + .8f, y + 1f, fw / 2 - .8f, y + 1f + fh * .45f, -.03f, glass, .75f);
            }
            g.Pop();
        }
        var r = new Rng(seed);
        s.Box(new Vector3(0, h + .5f, 0), new Vector3(w + .3f, 1, d + .3f), wall * .92f, 0, 15 | 16);
        if (r.Chance(.6f)) s.Box(new Vector3(r.Range(-w / 4, w / 4), h + 2, r.Range(-d / 4, d / 4)), new Vector3(w * .3f, 3, d * .3f), wall, 0, 31);
        if (kind == 1 && r.Chance(.5f) && g.Lod == 0)
            for (int i = 0; i < 2; i++) s.Cyl(new Vector3(-w * .3f + i * 1.6f, h + 1, -d * .3f), 1.3f, .6f, .6f, 6, new Color(.94f, .94f, .92f), .1f);
    }

    // Distant skyline tower in the kit's architectural language (Abu Dhabi palette): podium, banded shaft
    // (glass ribbons every ~3 floors on stone bodies, stone spandrels on glass bodies), and a crown. ~60-110 triangles.
    static void FarTower(MB s, Vector3 p, float w, float d, float h, Rng r)
    {
        bool glassBody = r.Chance(.35f);
        Color stone = r.Pick(new[] { Hex("EDE3CF"), Hex("E3D3B5"), Hex("D1C9B5"), Hex("F4F1EA"), Hex("D8C7A6") });
        Color glass = r.Pick(new[] { Hex("5E7A80"), Hex("6B8790"), Hex("53707A"), Hex("7A8F94") });
        Color body = glassBody ? glass : stone, band = glassBody ? stone : glass;
        float gl = glassBody ? .6f : 0f, glB = glassBody ? 0f : .6f;
        float podium = Mathf.Min(10f, h * .15f);
        s.Box(p + Vector3.up * podium / 2, new Vector3(w * 1.25f, podium, d * 1.25f), stone * .96f, 0, 15 | 16);
        int crown = r.Int(0, 4);
        float shaft = h * (crown == 0 ? .82f : .9f);
        bool round = r.Chance(.18f);
        if (round) s.Cyl(p + Vector3.up * podium, shaft - podium, w * .55f, w * .52f, 10, body, gl, true);
        else s.Box(p + Vector3.up * (podium + (shaft - podium) / 2), new Vector3(w, shaft - podium, d), body, gl, 31);
        // horizontal bands every ~3 floors (10.8 m): strong enough to read at 1-3 km without shimmering
        int bands = Mathf.Clamp(Mathf.FloorToInt((shaft - podium) / 10.8f), 1, 14);
        for (int i = 1; i <= bands; i++)
        {
            float y = podium + i * (shaft - podium) / (bands + 1);
            if (round) s.Cyl(p + Vector3.up * (y - .8f), 1.6f, w * .56f, w * .56f, 10, band, glB, false);
            else s.Box(p + Vector3.up * y, new Vector3(w + .3f, glassBody ? 1.2f : 2.6f, d + .3f), band, glB, 15);
        }
        switch (crown)
        {
            case 0:   // setback crown
                s.Box(p + Vector3.up * (shaft + (h - shaft) * .5f), new Vector3(w * .72f, h - shaft, d * .72f), body, gl, 31);
                s.Box(p + Vector3.up * (h + .6f), new Vector3(w * .76f, 1.2f, d * .76f), stone, 0, 31);
                break;
            case 1:   // slim spire
                s.Box(p + Vector3.up * (shaft + .8f), new Vector3(w + .6f, 1.6f, d + .6f), stone, 0, 31);
                s.Cyl(p + Vector3.up * (shaft + 1.6f), h * .18f, .7f, .1f, 4, stone, .2f, false);
                break;
            case 2:   // louvred plant-room crown
                s.Box(p + Vector3.up * (shaft + 3f), new Vector3(w * .6f, 6f, d * .6f), band, glB, 31);
                s.Box(p + Vector3.up * (shaft + .5f), new Vector3(w + .4f, 1f, d + .4f), stone, 0, 31);
                break;
            default:  // parapet
                s.Box(p + Vector3.up * (shaft + .9f), new Vector3(w + .4f, 1.8f, d + .4f), stone, 0, 31);
                break;
        }
    }
}
