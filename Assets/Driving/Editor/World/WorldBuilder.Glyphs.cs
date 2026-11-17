using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Geometry legends for road signs (stroked DIN-style digits/letters and Arabic-Indic digits) and the
// pedestrian robe skirt. Baked into the static sign mesh so legends never pop out with distance.
public static partial class WorldBuilder
{
    static List<Vector2> Arc(float cx, float cy, float rx, float ry, float a0, float a1, int n = 14)
    {
        var l = new List<Vector2>();
        for (int i = 0; i <= n; i++) { float a = Mathf.Lerp(a0, a1, i / (float)n) * Mathf.Deg2Rad; l.Add(new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry)); }
        return l;
    }

    static List<Vector2> Bez(Vector2 a, Vector2 c, Vector2 b, int n = 10)
    {
        var l = new List<Vector2>();
        for (int i = 0; i <= n; i++) { float t = i / (float)n; l.Add((1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b); }
        return l;
    }

    static List<Vector2> P(params float[] xy) { var l = new List<Vector2>(); for (int i = 0; i < xy.Length; i += 2) l.Add(new Vector2(xy[i], xy[i + 1])); return l; }
    static List<Vector2> Cat(List<Vector2> a, List<Vector2> b) { var l = new List<Vector2>(a); l.AddRange(b); return l; }

    // Unit glyphs: height 1, returns polylines and advance width.
    static List<List<Vector2>> Glyph(char ch, out float width)
    {
        width = .6f;
        var g = new List<List<Vector2>>();
        switch (ch)
        {
            case '0': g.Add(Arc(.3f, .5f, .3f, .5f, 0, 360, 30)); break;
            case '1': g.Add(P(.08f, .78f, .36f, 1f, .36f, 0f)); break;
            case '2': g.Add(Cat(Arc(.3f, .71f, .28f, .29f, 160, -28, 14), P(.02f, 0f, .6f, 0f))); break;
            case '3': g.Add(Arc(.3f, .755f, .26f, .245f, 150, -90, 12)); g.Add(Arc(.3f, .27f, .29f, .27f, 90, -150, 14)); break;
            case '4': g.Add(P(.47f, 0f, .47f, 1f, 0f, .3f, .62f, .3f)); break;
            case '5': g.Add(P(.56f, 1f, .1f, 1f, .06f, .56f)); g.Add(Arc(.3f, .33f, .3f, .33f, 140, -150, 16)); break;
            case '6': g.Add(Arc(.3f, .3f, .3f, .3f, 0, 360, 24)); g.Add(Bez(new Vector2(0f, .3f), new Vector2(.02f, .82f), new Vector2(.44f, 1f))); break;
            case '7': g.Add(P(0f, 1f, .6f, 1f, .2f, 0f)); break;
            case '8': g.Add(Arc(.3f, .765f, .24f, .235f, 0, 360, 22)); g.Add(Arc(.3f, .27f, .29f, .27f, 0, 360, 24)); break;
            case '9': g.Add(Arc(.3f, .7f, .3f, .3f, 0, 360, 24)); g.Add(Bez(new Vector2(.6f, .7f), new Vector2(.58f, .18f), new Vector2(.16f, 0f))); break;
            case 'S': g.Add(Arc(.3f, .75f, .28f, .25f, 25, 270, 14)); g.Add(Arc(.3f, .26f, .3f, .26f, 90, -205, 16)); break;
            case 'T': width = .62f; g.Add(P(0f, 1f, .62f, 1f)); g.Add(P(.31f, 1f, .31f, 0f)); break;
            case 'O': width = .66f; g.Add(Arc(.33f, .5f, .33f, .5f, 0, 360, 30)); break;
            case 'P': width = .56f; g.Add(Cat(P(.04f, 0f, .04f, 1f, .3f, 1f), Cat(Arc(.3f, .74f, .26f, .26f, 90, -90, 12), P(.04f, .48f)))); break;
            // Arabic-Indic digits
            case '٠': width = .3f; g.Add(P(.15f, .52f, .21f, .45f, .15f, .38f, .09f, .45f, .15f, .52f)); break;
            case '١': width = .3f; g.Add(P(.19f, 1f, .15f, 0f)); break;
            case '٢': width = .46f; g.Add(P(.14f, 0f, .14f, .8f)); g.Add(P(.14f, .8f, .28f, .97f, .42f, .84f)); break;
            case '٣': width = .52f; g.Add(P(.1f, 0f, .1f, .8f, .2f, .97f, .29f, .8f, .38f, .97f, .48f, .84f)); break;
            case '٤': width = .46f; g.Add(P(.4f, 1f, .12f, .75f, .36f, .55f, .1f, .3f, .28f, .04f, .44f, .1f)); break;
            case '٥': width = .46f; g.Add(Arc(.23f, .38f, .18f, .3f, 0, 360, 18)); break;
            case '٦': width = .46f; g.Add(P(.04f, .96f, .4f, .96f, .4f, 0f)); break;
            case '٧': width = .5f; g.Add(P(0f, 1f, .25f, 0f, .5f, 1f)); break;
            case '٨': width = .5f; g.Add(P(0f, 0f, .25f, 1f, .5f, 0f)); break;
            case '٩': width = .44f; g.Add(Arc(.22f, .74f, .17f, .2f, 0, 360, 16)); g.Add(P(.39f, .74f, .39f, 0f)); break;
        }
        return g;
    }

    // Draws text centred at 'centre' (sign-local, front faces -Z). Strokes are quads with round joints.
    static void StrokeText(MB b, string text, Vector3 centre, float height, float halfWidth, Color col, bool arabicDigits)
    {
        if (arabicDigits)
        {
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++) if (chars[i] >= '0' && chars[i] <= '9') chars[i] = (char)('٠' + (chars[i] - '0'));
            text = new string(chars);
        }
        float gap = arabicDigits ? .22f : .17f;
        float total = 0; var widths = new List<float>();
        foreach (char c in text) { Glyph(c, out float w); widths.Add(w); total += w; }
        total += gap * (text.Length - 1);
        float x = -total * .5f;
        for (int i = 0; i < text.Length; i++)
        {
            foreach (var line in Glyph(text[i], out _))
            {
                var pts = new List<Vector3>();
                foreach (var p in line) pts.Add(centre + new Vector3((x + p.x) * height, (p.y - .5f) * height, 0));
                for (int k = 0; k + 1 < pts.Count; k++)
                {
                    Vector3 a = pts[k], c = pts[k + 1], d = c - a; if (d.sqrMagnitude < 1e-10f) continue;
                    Vector3 n = new Vector3(-d.y, d.x, 0).normalized * halfWidth;
                    b.Quad(a - n, a + n, c + n, c - n, col, .3f);
                }
                foreach (var p in pts) Disc(b, p + new Vector3(0, 0, -.0005f), halfWidth, col, 8);
            }
            x += widths[i] + gap;
        }
    }

    // Ankle-length robe skirt (hip -> hem), slightly flared; animated by DesertDrive/ClothSway.
    static Mesh RobeSkirt(Color col)
    {
        const int rings = 9, seg = 18;
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
        for (int r = 0; r < rings; r++)
        {
            float f = r / (float)(rings - 1);
            float y = Mathf.Lerp(.96f, .06f, f);
            float e = f * f * .6f + f * .4f;
            float rx = Mathf.Lerp(.205f, .3f, e), rz = Mathf.Lerp(.13f, .235f, e);
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * rx, y, Mathf.Sin(a) * rz));
                c.Add(col * Mathf.Lerp(1f, .93f, f));
            }
        }
        for (int r = 0; r + 1 < rings; r++)
            for (int i = 0; i < seg; i++)
            {
                int a = r * seg + i, b2 = r * seg + (i + 1) % seg, d = (r + 1) * seg + i, e2 = (r + 1) * seg + (i + 1) % seg;
                t.AddRange(new[] { a, b2, d, b2, e2, d });
            }
        var m = new Mesh { name = "Robe skirt" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.bounds = new Bounds(new Vector3(0, .5f, 0), new Vector3(1.2f, 1.1f, 1.4f));   // room for the sway
        AssetDatabase.CreateAsset(m, $"{RulesFolder}/Meshes/{meshSerial++:000}_Robe_skirt.asset");
        return m;
    }

    static Material ClothMaterial()
    {
        string path = RulesFolder + "/Cloth Sway.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("DesertDrive/ClothSway")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("DesertDrive/ClothSway");
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }
}
