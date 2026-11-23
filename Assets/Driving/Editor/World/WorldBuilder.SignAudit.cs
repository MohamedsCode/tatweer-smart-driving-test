using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Tatweer.RoadRules;

// op qa-sign-audit (read-only): for every speed-limit sign, lists every renderer that draws triangles inside the sign's
// plate volume, how many kit placements overlap there, and checks each kit sign mesh for coplanar overlapping faces
// (z-fighting). Written to Artifacts/Signs/sign-audit.txt.
public static partial class WorldBuilder
{
    static string QaSignAudit()
    {
        var log = new StringBuilder();
        var signs = Object.FindObjectsByType<SpeedLimitSign>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>("Assets/Driving/RoadRules/RoadNetwork.asset");
        log.AppendLine($"SpeedLimitSign components: {signs.Length}");
        var furnGo = GameObject.Find("Signal poles and sign plates");
        if (furnGo)
        {
            var fm = furnGo.GetComponent<MeshFilter>().sharedMesh; var fr = furnGo.GetComponent<MeshRenderer>();
            log.AppendLine($"Furniture mesh '{fm.name}' asset={AssetDatabase.GetAssetPath(fm)} submeshes {fm.subMeshCount} materials {fr.sharedMaterials.Length} index format {fm.indexFormat}: " +
                string.Join(", ", Enumerable.Range(0, fm.subMeshCount).Select(i => $"#{i} {fm.GetIndexCount(i) / 3} tris")) + $", total triangles[] {fm.triangles.Length / 3}");
        }

        // kit meshes and their single-sign triangle counts
        var kitRoot = AssetDatabase.LoadAssetAtPath<GameObject>(SignKitPath);
        var kitTris = new Dictionary<string, int>();
        if (kitRoot)
            foreach (var mf in kitRoot.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh) { kitTris[mf.name] = mf.sharedMesh.triangles.Length / 3; log.AppendLine($"  kit {mf.name}: {kitTris[mf.name]} tris, coplanar overlaps {CoplanarOverlaps(mf.sharedMesh)}"); }

        // duplicate sign components (same spot)
        int dupComp = 0;
        for (int i = 0; i < signs.Length; i++)
            for (int j = i + 1; j < signs.Length; j++)
                if ((signs[i].transform.position - signs[j].transform.position).sqrMagnitude < 4f) { dupComp++; log.AppendLine($"  DUPLICATE components {signs[i].name} / {signs[j].name} at {signs[i].transform.position:F1}"); }

        // all enabled mesh renderers (world triangles cached lazily per renderer)
        var rends = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh).ToArray();
        var summary = new Dictionary<string, int>(); int multi = 0, kitDup = 0, clean = 0, shots = 0;
        foreach (var sl in signs)
        {
            Vector3 travel = SegmentTangentNear(data, sl.segment, sl.transform.position) * (sl.travelAToB ? 1 : -1);
            var centre = new Vector3(sl.transform.position.x, 2.3f + .18f, sl.transform.position.z);
            var inv = Matrix4x4.TRS(centre, Quaternion.LookRotation(-travel, Vector3.up), Vector3.one).inverse;
            var box = new Bounds(centre, new Vector3(2f, 1.6f, 2f));
            var contrib = new List<string>(); int kitHere = 0; string kitName = "SIGN_Speed_" + sl.speedLimitKmh;
            foreach (var r in rends)
            {
                if (!r.bounds.Intersects(box)) continue;
                var m = r.GetComponent<MeshFilter>().sharedMesh; if (!m.isReadable) { contrib.Add(r.name + " (unreadable)"); continue; }
                var v = m.vertices; var t = m.triangles; var tr = r.localToWorldMatrix; int n = 0;
                Vector3 lmin = Vector3.one * 99, lmax = -Vector3.one * 99;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 c = (tr.MultiplyPoint3x4(v[t[i]]) + tr.MultiplyPoint3x4(v[t[i + 1]]) + tr.MultiplyPoint3x4(v[t[i + 2]])) / 3f;
                    Vector3 l = inv.MultiplyPoint3x4(c);
                    if (Mathf.Abs(l.x) < .62f && Mathf.Abs(l.y) < .62f && Mathf.Abs(l.z) < .25f) { n++; lmin = Vector3.Min(lmin, l); lmax = Vector3.Max(lmax, l); }
                }
                if (n == 0) continue;
                contrib.Add(r.name.StartsWith("Signal poles") ? $"{r.name}:{n} local {lmin:F3}..{lmax:F3}" : $"{r.name}:{n}");
                if (r.name.StartsWith("Road signs (kit)")) kitHere += n;
            }
            bool dupKit = kitTris.TryGetValue(kitName, out int one) && kitHere > one * 1.5f;
            if (dupKit) kitDup++;
            var others = contrib.Where(c => !c.StartsWith("Road signs (kit)")).ToList();
            foreach (var o in others) { string k = o.Split(':')[0]; summary[k] = summary.TryGetValue(k, out int q) ? q + 1 : 1; }
            if (shots < 4 && (sl.name.Contains("70") ? shots % 2 == 0 : shots % 2 == 1) && (centre - new Vector3(32.7f, 2.5f, 170.2f)).sqrMagnitude + 0 > -1 && (sl.transform.position - new Vector3(32.7f, 0, 170.2f)).sqrMagnitude < 4f || (shots < 4 && (sl.transform.position - new Vector3(386.1f, 0, 246.4f)).sqrMagnitude < 4f))
            {
                shots++;
                Shot($"sign-audit-{shots}-approach", centre - travel * 14f + Vector3.Cross(Vector3.up, travel) * -2.5f + Vector3.down * 1.2f, centre, 40);
                Shot($"sign-audit-{shots}-close", centre - travel * 3.2f + Vector3.Cross(Vector3.up, travel) * -1.2f, centre, 50);
                Shot($"sign-audit-{shots}-side", centre + Vector3.Cross(Vector3.up, travel) * 2.5f - travel * .6f, centre, 50);
            }
            if (others.Count > 0 || dupKit) { multi++; log.AppendLine($"  {sl.name} {sl.speedLimitKmh} at {centre:F1}: kit tris {kitHere} (one sign {one}){(dupKit ? " DUPLICATE KIT" : "")}; other renderers: {string.Join(", ", others)}"); }
            else clean++;
        }
        log.Insert(0, $"Speed signs: {signs.Length}, clean {clean}, with extra geometry {multi}, duplicate kit placements {kitDup}, duplicate components {dupComp}\n" +
                      "Other renderers inside sign plates (count of signs): " + string.Join(", ", summary.OrderByDescending(k => k.Value).Select(k => $"{k.Key} x{k.Value}")) + "\n");
        System.IO.Directory.CreateDirectory("Artifacts/Signs");
        System.IO.File.WriteAllText("Artifacts/Signs/sign-audit.txt", log.ToString());
        return log.ToString().Length > 6000 ? log.ToString().Substring(0, 6000) : log.ToString();
    }

    // coplanar, overlapping, same-facing triangles inside one mesh (z-fighting candidates): grid sample per plane
    static int CoplanarOverlaps(Mesh m)
    {
        var v = m.vertices; var t = m.triangles;
        var planes = new Dictionary<(int, int, int, int), List<int>>();
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-12f) continue; n.Normalize();
            var key = (Mathf.RoundToInt(n.x * 50), Mathf.RoundToInt(n.y * 50), Mathf.RoundToInt(n.z * 50), Mathf.RoundToInt(Vector3.Dot(n, a) * 2000));   // 0.5 mm planes
            if (!planes.TryGetValue(key, out var l)) planes[key] = l = new List<int>();
            l.Add(i);
        }
        int overlaps = 0;
        foreach (var kv in planes)
        {
            if (kv.Value.Count < 2) continue;
            Vector3 n = new Vector3(kv.Key.Item1, kv.Key.Item2, kv.Key.Item3).normalized;
            Vector3 ax = Vector3.Cross(n, Mathf.Abs(n.y) < .9f ? Vector3.up : Vector3.right).normalized, ay = Vector3.Cross(n, ax);
            var tris = kv.Value.Select(i => (P(v[t[i]]), P(v[t[i + 1]]), P(v[t[i + 2]]))).ToList();
            Vector2 P(Vector3 p) => new Vector2(Vector3.Dot(p, ax), Vector3.Dot(p, ay));
            // sample each triangle's centroid against the others (strictly inside -> genuine overlap)
            for (int i = 0; i < tris.Count; i++)
            {
                var c = (tris[i].Item1 + tris[i].Item2 + tris[i].Item3) / 3f;
                for (int j = 0; j < tris.Count; j++) if (i != j && Inside(c, tris[j].Item1, tris[j].Item2, tris[j].Item3)) { overlaps++; break; }
            }
        }
        return overlaps;
    }

    static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        const float e = 1e-7f;
        return (d1 > e && d2 > e && d3 > e) || (d1 < -e && d2 < -e && d3 < -e);
    }

    // Finds the procedurally built speed-sign plate (still in the furniture mesh) next to a SpeedLimitSign: the plate
    // centre maximises the number of furniture vertices inside the plate volume, searched sideways (and slightly along
    // the road) from the marker. Returns false when no plate is there (already replaced).
    static bool FindOldPlate(Vector3[] furnWorld, Vector3 marker, Vector3 travel, out Vector3 centre, out int count)
    {
        travel.y = 0; travel.Normalize();
        Vector3 lat = Vector3.Cross(Vector3.up, travel);
        var oldRot = Quaternion.LookRotation(travel, Vector3.up);
        var near = new List<Vector3>();
        Vector3 c0 = new Vector3(marker.x, 2.3f + .18f, marker.z);
        foreach (var w in furnWorld) if ((w - c0).sqrMagnitude < 4f) near.Add(w);
        centre = c0; count = 0;
        for (float d = -1.5f; d <= 1.5f; d += .01f)
            for (float a = -.3f; a <= .3f; a += .05f)
            {
                Vector3 c = c0 + lat * d + travel * a; var inv = Matrix4x4.TRS(c, oldRot, Vector3.one).inverse; int n = 0;
                foreach (var w in near) { var l = inv.MultiplyPoint3x4(w); if (Mathf.Abs(l.x) < .47f && Mathf.Abs(l.y) < .47f && l.z > -.045f && l.z < .012f) n++; }
                if (n > count) { count = n; centre = c; }
            }
        return count >= 20;
    }

    // op qa-sign-fix: moves each off-pole kit speed sign onto its real pole and removes the old plate left there.
    static string QaSignFix()
    {
        var log = new StringBuilder();
        var rules = GameObject.Find(RulesRootName); if (!rules) return "Road rules root missing.";
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>("Assets/Driving/RoadRules/RoadNetwork.asset");
        var furn = rules.transform.Find("Signal poles and sign plates");
        var fmf = furn.GetComponent<MeshFilter>(); var fm = fmf.sharedMesh;
        var fv = fm.vertices; var ft = fm.triangles; var ftr = furn.localToWorldMatrix;
        var fw = new Vector3[fv.Length]; for (int i = 0; i < fv.Length; i++) fw[i] = ftr.MultiplyPoint3x4(fv[i]);
        var inPlate = new bool[fv.Length];
        var kitRends = rules.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Road signs (kit)") && f.sharedMesh).ToList();
        var kitVerts = kitRends.ToDictionary(f => f, f => f.sharedMesh.vertices);
        int moved = 0, untouched = 0, kitMissing = 0;
        foreach (var sl in Object.FindObjectsByType<SpeedLimitSign>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Vector3 travel = SegmentTangentNear(data, sl.segment, sl.transform.position) * (sl.travelAToB ? 1 : -1);
            if (!FindOldPlate(fw, sl.transform.position, travel, out var plate, out int cnt)) { untouched++; continue; }
            var oldCentre = new Vector3(sl.transform.position.x, 2.3f + .18f, sl.transform.position.z);
            Vector3 delta = plate - oldCentre; delta.y = 0;
            // cut the old plate
            var inv = Matrix4x4.TRS(plate, Quaternion.LookRotation(travel, Vector3.up), Vector3.one).inverse;
            for (int i = 0; i < fw.Length; i++)
            {
                if ((fw[i] - plate).sqrMagnitude > 1f) continue;
                var l = inv.MultiplyPoint3x4(fw[i]);
                if (Mathf.Abs(l.x) < .52f && Mathf.Abs(l.y) < .52f && l.z > -.075f && l.z < .045f) inPlate[i] = true;
            }
            // slide the kit sign (merged) onto the pole
            var rot = Quaternion.LookRotation(-travel, Vector3.up);
            Vector3 kitPos = oldCentre + rot * Vector3.forward * .055f;
            var kinv = Matrix4x4.TRS(kitPos, rot, Vector3.one).inverse; int kv = 0;
            foreach (var kf in kitRends)
            {
                var verts = kitVerts[kf]; var tr = kf.transform.localToWorldMatrix; var itr = kf.transform.worldToLocalMatrix;
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = tr.MultiplyPoint3x4(verts[i]); var l = kinv.MultiplyPoint3x4(w);
                    if (Mathf.Abs(l.x) < .62f && Mathf.Abs(l.y) < .62f && Mathf.Abs(l.z) < .15f) { verts[i] = itr.MultiplyPoint3x4(w + delta); kv++; }
                }
            }
            if (kv == 0) kitMissing++;
            sl.transform.position += delta; EditorUtility.SetDirty(sl.transform);
            moved++;
            log.AppendLine($"  {sl.name} at {oldCentre:F1}: plate found {delta.magnitude:F2} m away ({cnt} verts), kit vertices moved {kv}");
        }
        int removed = 0; var keep = new List<int>(ft.Length);
        for (int i = 0; i < ft.Length; i += 3)
        {
            if (inPlate[ft[i]] && inPlate[ft[i + 1]] && inPlate[ft[i + 2]]) { removed++; continue; }
            keep.Add(ft[i]); keep.Add(ft[i + 1]); keep.Add(ft[i + 2]);
        }
        if (removed > 0) { fm.SetTriangles(keep, 0); EditorUtility.SetDirty(fm); }
        foreach (var kf in kitRends) { kf.sharedMesh.vertices = kitVerts[kf]; kf.sharedMesh.RecalculateBounds(); EditorUtility.SetDirty(kf.sharedMesh); }
        AssetDatabase.SaveAssets(); SaveSceneNow();
        log.Insert(0, $"Speed signs moved onto their poles: {moved} (kit not found for {kitMissing}); already correct: {untouched}; old plate triangles removed: {removed}.\n");
        return log.ToString();
    }

    // op qa-max-speed: vehicle top speed 70 km/h in the scene (DrivingSimulator.maxSpeed drives VehicleController)
    static string QaMaxSpeed()
    {
        var sim = Object.FindFirstObjectByType<Tatweer.DrivingSimulator>(FindObjectsInactive.Include);
        if (!sim) return "DrivingSimulator missing.";
        float was = sim.maxSpeed; sim.maxSpeed = 70; EditorUtility.SetDirty(sim);
        var cfg = AssetDatabase.LoadAssetAtPath<RoadRulesConfig>("Assets/Driving/RoadRules/RoadRulesConfig.asset");
        if (cfg) { cfg.vehicleMaxSpeedKmh = 70; cfg.pedestrianCrossSpeedScale = 1.3f; EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets(); }
        SaveSceneNow();
        return $"DrivingSimulator.maxSpeed {was} -> 70; config {(cfg ? cfg.vehicleMaxSpeedKmh : -1)}, crossing speed x{(cfg ? cfg.pedestrianCrossSpeedScale : -1)}";
    }
}
