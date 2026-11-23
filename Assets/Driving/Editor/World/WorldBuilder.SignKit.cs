using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// op qa-sign-kit (re-runnable): replaces every road sign face with the Blender-modelled sign kit
// (Assets/Driving/World/Signs/SignKit.fbx: SIGN_Stop, SIGN_Speed_60/70/80, SIGN_PedCrossing, SIGN_Way_Corniche,
// SIGN_Way_Waterfront). Real lettering geometry, no runtime fonts.
//  - pole signs: the old procedural plate + stroke legend is cut out of the combined furniture mesh (the pole stays),
//    the legacy TextMesh legends are removed, and the kit sign is placed on the same pole, facing the same traffic
//  - wayfinding boards: the old green boxes, their TextMesh lettering and the old post / border mesh are hidden and
//    the kit boards (with posts) take their place
//  - all kit signs are merged into one static mesh per 220 m area with the furniture material (vertex colours)
public static partial class WorldBuilder
{
    const string SignKitPath = "Assets/Driving/World/Signs/SignKit.fbx";
    const string SignKitOut = "Assets/Driving/World/Signs/Merged";

    // centre / oldRot: the old plate (local -Z faced drivers); kit placement: front (+Z) toward drivers, mounted on the
    // driver side of the pole (the old plate sat on the pole axis, so the pole showed through its face)
    struct SignPlace { public string kit; public Vector3 centre; public Quaternion rot; public bool pole;
        public Quaternion OldRot => rot * Quaternion.Euler(0, 180, 0);
        public Vector3 KitPos => pole ? centre + rot * Vector3.forward * .055f : centre; }

    static string QaSignKit()
    {
        var log = new StringBuilder();
        var kitRoot = AssetDatabase.LoadAssetAtPath<GameObject>(SignKitPath);
        if (!kitRoot) return "Sign kit not found at " + SignKitPath;
        // kit meshes in the kit root's frame (FBX import rotation folded in)
        var kit = new Dictionary<string, (Mesh mesh, Matrix4x4 m)>();
        foreach (var mf in kitRoot.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh) kit[mf.name] = (mf.sharedMesh, kitRoot.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix);
        log.AppendLine("Kit meshes: " + string.Join(", ", kit.Select(k => $"{k.Key} ({k.Value.mesh.triangles.Length / 3} tris, {k.Value.mesh.bounds.size:F2})")));

        var rules = GameObject.Find(RulesRootName); if (!rules) return "Road rules root missing.";
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>("Assets/Driving/RoadRules/RoadNetwork.asset");
        var places = new List<SignPlace>();

        // stop signs: legend objects carry the plate's position and facing (LookRotation(travel))
        foreach (var t in rules.GetComponentsInChildren<TextMesh>(true).Where(t => t.transform.parent && t.transform.parent.name == "Stop sign").ToList())
        {
            Vector3 travel = t.transform.forward; travel.y = 0; travel.Normalize();
            places.Add(new SignPlace { kit = "SIGN_Stop", centre = new Vector3(t.transform.position.x, 2.1f + .18f, t.transform.position.z) + travel * .03f, rot = Quaternion.LookRotation(-travel, Vector3.up), pole = true });
            Object.DestroyImmediate(t.gameObject);
        }
        // speed limit signs: centred on the real plate / pole (marker objects can sit off the pole); marker realigned
        var furn0 = rules.transform.Find("Signal poles and sign plates");
        var fw0 = furn0 ? furn0.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => furn0.localToWorldMatrix.MultiplyPoint3x4(v)).ToArray() : new Vector3[0];
        foreach (var sl in Object.FindObjectsByType<SpeedLimitSign>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Vector3 travel = SegmentTangentNear(data, sl.segment, sl.transform.position) * (sl.travelAToB ? 1 : -1);
            string k = "SIGN_Speed_" + sl.speedLimitKmh; if (!kit.ContainsKey(k)) { log.AppendLine("No kit sign for " + k); continue; }
            var c = new Vector3(sl.transform.position.x, 2.3f + .18f, sl.transform.position.z);
            if (FindOldPlate(fw0, sl.transform.position, travel, out var plate, out _)) { var d = plate - c; d.y = 0; c += d; sl.transform.position += d; EditorUtility.SetDirty(sl.transform); }
            places.Add(new SignPlace { kit = k, centre = c, rot = Quaternion.LookRotation(-travel, Vector3.up), pole = true });
        }
        // pedestrian crossing signs (same rule as the road-rules builder)
        if (data && data.crossings != null)
            foreach (var cr in data.crossings)
            {
                if (cr.type != CrossingType.Zebra || cr.node >= 0) continue;
                foreach (float sg in new[] { 1f, -1f })
                {
                    Vector3 travel = cr.roadDir * sg; travel.y = 0; travel.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, travel);
                    Vector3 p = cr.center - travel * 30 + right * (cr.halfLength + 1.2f);
                    places.Add(new SignPlace { kit = "SIGN_PedCrossing", centre = new Vector3(p.x, 2.2f + .18f, p.z), rot = Quaternion.LookRotation(-travel, Vector3.up), pole = true });
                }
            }

        // cut the old plates out of the furniture mesh (only signs whose plate is found there get a kit sign)
        var furn = rules.transform.Find("Signal poles and sign plates");
        var fmf = furn.GetComponent<MeshFilter>(); var fm = fmf.sharedMesh;
        var fv = fm.vertices; var ft = fm.triangles; var ftr = furn.localToWorldMatrix;
        var fw = new Vector3[fv.Length]; for (int i = 0; i < fv.Length; i++) fw[i] = ftr.MultiplyPoint3x4(fv[i]);
        var inPlate = new bool[fv.Length];
        var kept = new List<SignPlace>();
        foreach (var p in places.Where(p => p.pole))
        {
            var inv = Matrix4x4.TRS(p.centre, p.OldRot, Vector3.one).inverse; int hit = 0;
            float half = p.kit == "SIGN_PedCrossing" ? .4f : .52f;
            for (int i = 0; i < fw.Length; i++)
            {
                if ((fw[i] - p.centre).sqrMagnitude > 1f) continue;
                Vector3 l = inv.MultiplyPoint3x4(fw[i]);
                if (Mathf.Abs(l.x) < half && Mathf.Abs(l.y) < half && l.z > -.075f && l.z < .045f) { inPlate[i] = true; hit++; }
            }
            if (hit >= 6) kept.Add(p); else log.AppendLine($"  no plate found for {p.kit} at {p.centre:F1} (skipped)");
        }
        int removed = 0; var keepTris = new List<int>(ft.Length);
        for (int i = 0; i < ft.Length; i += 3)
        {
            if (inPlate[ft[i]] && inPlate[ft[i + 1]] && inPlate[ft[i + 2]]) { removed++; continue; }
            keepTris.Add(ft[i]); keepTris.Add(ft[i + 1]); keepTris.Add(ft[i + 2]);
        }
        if (removed > 0) { fm.SetTriangles(keepTris, 0); EditorUtility.SetDirty(fm); }
        log.AppendLine($"Pole signs: {kept.Count} of {places.Count} placed (stop {kept.Count(k => k.kit == "SIGN_Stop")}, speed {kept.Count(k => k.kit.StartsWith("SIGN_Speed"))}, crossing {kept.Count(k => k.kit == "SIGN_PedCrossing")}); old plate triangles removed {removed}.");

        // wayfinding boards: kit board replaces the box, its lettering and the old posts / border
        var city = GameObject.Find("ABU DHABI / curated city");
        if (city)
            foreach (Transform b in city.transform)
            {
                if (!b.name.StartsWith("Wayfinding /")) continue;
                string k = b.name.Contains("CORNICHE") ? "SIGN_Way_Corniche" : "SIGN_Way_Waterfront";
                // readable face of the old box is its -Z side; the kit's front is +Z
                // the kit board's posts end 4.0 m below the panel centre: stand it on the ground (never floating)
                Vector3 bc = b.position; float ground = 0f;
                if (Physics.Raycast(bc + Vector3.up * 2f, Vector3.down, out var gh, 20f, ~0, QueryTriggerInteraction.Ignore)) ground = gh.point.y;
                bc.y = ground + 4.0f;
                kept.Add(new SignPlace { kit = k, centre = bc, rot = b.rotation * Quaternion.Euler(0, 180, 0), pole = false });
                foreach (var r in b.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; EditorUtility.SetDirty(r); }
            }
        var posts = GameObject.Find("Direction sign posts"); if (posts) { posts.SetActive(false); EditorUtility.SetDirty(posts); }

        // merge per area
        foreach (Transform t in rules.transform.Cast<Transform>().ToList()) if (t.name.StartsWith("Road signs (kit)")) Object.DestroyImmediate(t.gameObject);
        if (AssetDatabase.IsValidFolder(SignKitOut)) AssetDatabase.DeleteAsset(SignKitOut);
        EnsureFolder(SignKitOut);
        var groups = kept.Where(p => kit.ContainsKey(p.kit)).GroupBy(p => new Vector2Int(Mathf.FloorToInt(p.centre.x / 220f), Mathf.FloorToInt(p.centre.z / 220f)));
        var mat = furn.GetComponent<MeshRenderer>().sharedMaterial;
        int meshes = 0, tris = 0;
        foreach (var g in groups)
        {
            var combine = g.Select(p => new CombineInstance { mesh = kit[p.kit].mesh, transform = Matrix4x4.TRS(p.KitPos, p.rot, Vector3.one) * kit[p.kit].m }).ToArray();
            var mesh = new Mesh { name = $"Road signs {g.Key.x}_{g.Key.y}", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(combine, true, true);
            // kit vertex colours are sRGB; the vertex-colour shaders take linear albedo (alpha = gloss, unchanged)
            var cols = mesh.colors;
            for (int ci = 0; ci < cols.Length; ci++) { var lc = cols[ci].linear; lc.a = cols[ci].a; cols[ci] = lc; }
            mesh.colors = cols;
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{SignKitOut}/RoadSigns_{g.Key.x}_{g.Key.y}.asset");
            var go = new GameObject($"Road signs (kit) {g.Key.x}_{g.Key.y}"); go.transform.SetParent(rules.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
            go.isStatic = true; meshes++; tris += mesh.triangles.Length / 3;
        }
        AssetDatabase.SaveAssets();
        SaveSceneNow();
        log.AppendLine($"Kit signs merged into {meshes} area meshes, {tris} triangles; legacy sign TextMesh removed; old wayfinding boxes and posts hidden.");
        return log.ToString();
    }

    static Vector3 SegmentTangentNear(RoadNetworkData data, int seg, Vector3 p)
    {
        if (!data || seg < 0 || seg >= data.segments.Length) return Vector3.forward;
        var pts = data.segments[seg].points; int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < pts.Length; i++) { float d = (pts[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
        int a = Mathf.Max(0, best - 1), b = Mathf.Min(pts.Length - 1, best + 1);
        Vector3 t = pts[b] - pts[a]; t.y = 0;
        return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
    }
}
