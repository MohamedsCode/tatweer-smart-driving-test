using System.Collections.Generic;
using System.Linq;
using System.Text;
using Tatweer.RoadRules;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// op qa-mesh-cull: visibility-based removal of triangles the driver can never see (re-run after every `build`).
// The city's architecture meshes are assembled from stacked kit modules, so roughly half of their triangles are
// floor slabs between storeys, module internals and faces buried inside building volumes. Method:
//  1. sample points: driver eye positions on every lane of every road (both directions) and on both footways,
//     every 12 m, plus junction centres; at each, a 6-face cube (90 deg, 512 px) so mirror views are covered
//  2. per face: depth of every opaque static mesh (each with its material's own cull mode; alpha-cut foliage and
//     transparent surfaces never occlude), then the target meshes mark each front-most triangle in a GPU buffer
//  3. triangles never marked from any sample are removed (unused vertices compacted)
//  4. proof: a set of views rendered with the normal camera before and after must match pixel for pixel
//     (tolerance for MSAA / dithering); otherwise every mesh is restored and nothing is saved
public static partial class WorldBuilder
{
    // diagnostics: keepAll = rebuild meshes without removing anything (proof must be ~0); invert = swap the cull
    // winding of the visibility passes (render-texture Y flip reverses winding on some APIs)
    static bool cullKeepAll, cullInvert;
    static string QaMeshCullKeepAll() { cullKeepAll = true; try { return QaMeshCull(); } finally { cullKeepAll = false; } }
    static string QaMeshCullInvert() { cullInvert = true; try { return QaMeshCull(); } finally { cullInvert = false; } }

    static string QaMeshCull()
    {
        var log = new StringBuilder();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var root = GameObject.Find(RootName); if (!root) return "World root missing.";


        // targets: near-detail architecture (LOD0 of the kit and solid meshes)
        var targets = root.GetComponentsInChildren<MeshFilter>(true)
            .Where(mf => mf.sharedMesh && (mf.name == "Architecture kit LOD0" || mf.name == "Architecture LOD0") && mf.GetComponent<MeshRenderer>())
            .ToList();
        if (targets.Count == 0) return "No target meshes (expected 'Architecture kit LOD0' / 'Architecture LOD0').";
        var bases = new int[targets.Count]; int total = 0;
        for (int i = 0; i < targets.Count; i++) { bases[i] = total; total += targets[i].sharedMesh.triangles.Length / 3; }

        // occluders: opaque static meshes (not foliage cards, not transparent, not the far LOD stand-ins)
        Material CullMat(Material m) => m;   // (camera pass picks the cull mode from the real material; see IdMat)
        var occluders = new List<(Mesh mesh, Matrix4x4 m, Bounds b, Material mat, int target)>();
        var sim = (Tatweer.DrivingSimulator)FindDriver();
        var headCam = sim && sim.head ? sim.head.GetComponent<Camera>() : Camera.main;
        int viewMask = headCam ? headCam.cullingMask : ~0;
        int shadowOnly = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r => r.enabled && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly);
        log.AppendLine($"Head camera mask {viewMask:X}; shadow-only renderers excluded {shadowOnly}.");
        var targetIndex = new Dictionary<MeshFilter, int>(); for (int i = 0; i < targets.Count; i++) targetIndex[targets[i]] = i;
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            if (mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;          // shadow proxies are invisible to the camera
            if ((viewMask & (1 << mr.gameObject.layer)) == 0) continue;                   // layers the driver's camera never renders
            var mf = mr.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            bool isTarget = targetIndex.TryGetValue(mf, out int ti);
            if (!isTarget)
            {
                if (!mr.gameObject.isStatic) continue;
                if (mf.name.Contains("LOD1") || mf.name.Contains("LOD2")) continue;
                var m0 = mr.sharedMaterial;
                if (!m0 || m0.renderQueue >= 2450 || (m0.shader && (m0.shader.name.Contains("Foliage") || m0.shader.name.Contains("Water") || m0.shader.name.Contains("UI")))) continue;
            }
            occluders.Add((mf.sharedMesh, mr.localToWorldMatrix, mr.bounds, CullMat(mr.sharedMaterial), isTarget ? ti : -1));
        }

        // samples
        var data = AssetDatabase.LoadAssetAtPath<RoadNetworkData>("Assets/Driving/RoadRules/RoadNetwork.asset");
        var samples = new List<Vector3>();
        foreach (var s in data.segments)
        {
            for (float d = 0; d <= s.length; d += 12f)
            {
                int k = 0; while (k < s.along.Length - 2 && s.along[k + 1] < d) k++;
                float u = Mathf.InverseLerp(s.along[k], s.along[k + 1], d);
                Vector3 p = Vector3.Lerp(s.points[k], s.points[k + 1], u);
                Vector3 t = s.points[k + 1] - s.points[k]; t.y = 0; if (t.sqrMagnitude < 1e-6f) continue; t.Normalize();
                Vector3 r = Vector3.Cross(Vector3.up, t);
                float inner = s.medianHalfWidth + 1.8f, outer = Mathf.Max(inner, s.edgeLineOffset - 1.6f), foot = s.halfWidth + 2.5f;
                foreach (float lat in new[] { inner, outer, foot, -inner, -outer, -foot }) samples.Add(p + r * lat + Vector3.up * 1.25f);
            }
        }
        foreach (var n in data.nodes) samples.Add(n.position + Vector3.up * 1.25f);
        log.AppendLine($"Targets {targets.Count} meshes / {total:N0} tris; occluders {occluders.Count}; samples {samples.Count}.");

        // proof views: freeze every time-driven effect (cloud drift, foliage wind, water, jets, flags) so the
        // before / after renders differ only by geometry
        var frozen = new List<(Material m, string prop, Vector4 v, bool isVec)>();
        var mats = new HashSet<Material>(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).SelectMany(r => r.sharedMaterials).Where(m => m));
        if (RenderSettings.skybox) mats.Add(RenderSettings.skybox);
        foreach (var m in mats)
            foreach (var prop in new[] { "_Wind", "_Ripple", "_Flow", "_Speed", "_Amplitude" })
            {
                if (!m.HasProperty(prop)) continue;
                int id = Shader.PropertyToID(prop);
                bool vec = m.shader.FindPropertyIndex(prop) >= 0 && m.shader.GetPropertyType(m.shader.FindPropertyIndex(prop)) == UnityEngine.Rendering.ShaderPropertyType.Vector;
                frozen.Add((m, prop, vec ? m.GetVector(id) : new Vector4(m.GetFloat(id), 0, 0, 0), vec));
                if (vec) m.SetVector(id, Vector4.zero); else m.SetFloat(id, 0);
            }
        void Unfreeze() { foreach (var f in frozen) { if (f.isVec) f.m.SetVector(f.prop, f.v); else f.m.SetFloat(f.prop, f.v.x); } }

        // proof views (before)
        var proof = new List<(Vector3 pos, Quaternion rot)>();
        var rnd = new System.Random(17);
        for (int i = 0; i < 24; i++) { var p = samples[rnd.Next(samples.Count)]; proof.Add((p, Quaternion.Euler(rnd.Next(-8, 12), rnd.Next(0, 360), 0))); }
        var before = proof.Select(v => RenderView(v.pos, v.rot)).ToList();

        // visibility pass, through a normal camera (projection, render-texture flip, winding and depth exactly as in
        // the game): temporary proxies on a spare layer draw triangle IDs (targets) or black (occluders), each with
        // its real material's cull mode; every face is read back and decoded
        const int ProxyLayer = 29, Res = 512;
        var idShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Editor/World/TriId.shader");
        var idMats = new Dictionary<float, Material>();
        Material IdMat(Material src)
        {
            float c = src && src.HasProperty("_Cull") ? src.GetFloat("_Cull") : 2f;
            if (!idMats.TryGetValue(c, out var m)) { m = new Material(idShader); m.SetFloat("_Cull", c); idMats[c] = m; }
            return m;
        }
        var proxyRoot = new GameObject("__cull proxies");
        var props = new MaterialPropertyBlock();
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            var mf = mr.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            bool isTarget = targetIndex.TryGetValue(mf, out int ti);
            if (!isTarget && !occluders.Any(o => o.mesh == mf.sharedMesh && o.m == mr.localToWorldMatrix)) continue;
            var go = new GameObject("p") { layer = ProxyLayer, hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(proxyRoot.transform, false);
            go.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); go.transform.localScale = mr.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var pr = go.AddComponent<MeshRenderer>();
            pr.sharedMaterials = Enumerable.Repeat(IdMat(mr.sharedMaterial), mf.sharedMesh.subMeshCount).ToArray();
            pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false; pr.lightProbeUsage = LightProbeUsage.Off; pr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            props.Clear(); props.SetFloat("_BaseF", isTarget ? bases[ti] : -1f); pr.SetPropertyBlock(props);
        }
        var camGo = new GameObject("__cull camera") { hideFlags = HideFlags.HideAndDontSave };
        var vcam = camGo.AddComponent<Camera>();
        vcam.cullingMask = 1 << ProxyLayer; vcam.clearFlags = CameraClearFlags.SolidColor; vcam.backgroundColor = Color.black;
        vcam.fieldOfView = 90; vcam.aspect = 1; vcam.nearClipPlane = .05f; vcam.farClipPlane = 2500f;  // tall towers stay at LOD0 far away (LOD is by screen size)
        vcam.allowHDR = false; vcam.allowMSAA = false; vcam.useOcclusionCulling = false;
        var rt = new RenderTexture(Res, Res, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { antiAliasing = 1 }; rt.Create();
        vcam.targetTexture = rt;
        var tex = new Texture2D(Res, Res, TextureFormat.RGBA32, false, true);
        var faces = new[] { Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back), Quaternion.LookRotation(Vector3.right), Quaternion.LookRotation(Vector3.left), Quaternion.LookRotation(Vector3.up, Vector3.back), Quaternion.LookRotation(Vector3.down, Vector3.forward) };
        var flags = new uint[total];
        int draws = 0;
        for (int si = 0; si < samples.Count; si++)
        {
            foreach (var q in faces)
            {
                camGo.transform.SetPositionAndRotation(samples[si], q);
                vcam.Render(); draws++;
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, Res, Res), 0, 0, false); RenderTexture.active = null;
                var px = tex.GetRawTextureData<Color32>();
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i]; uint id = (uint)(c.r | (c.g << 8) | (c.b << 16));
                    if (id != 0 && id - 1 < (uint)total) flags[id - 1] = 1;
                }
            }
            if (si % 100 == 0) EditorUtility.DisplayProgressBar("Triangle visibility", $"sample {si}/{samples.Count}", si / (float)samples.Count);
        }
        // shadow casters: everything the sun sees (roofs, sun-facing rear walls) shapes the shadows the driver sees,
        // so it is kept even if the driver never sees those faces directly. Orthographic tiles from the sun.
        var sun = RenderSettings.sun;
        if (sun)
        {
            Bounds all = targets[0].GetComponent<MeshRenderer>().bounds;
            foreach (var t in targets) all.Encapsulate(t.GetComponent<MeshRenderer>().bounds);
            Vector3 sd = sun.transform.forward;
            vcam.orthographic = true; vcam.orthographicSize = 40f; vcam.nearClipPlane = .1f; vcam.farClipPlane = 4000f;
            var sunRot = Quaternion.LookRotation(sd, Mathf.Abs(sd.y) > .95f ? Vector3.forward : Vector3.up);
            Vector3 sx = sunRot * Vector3.right, sy = sunRot * Vector3.up;
            // tile the projection of the city's bounds onto the sun's view plane
            var corners = new List<Vector3>();
            for (int cx = 0; cx < 2; cx++) for (int cy = 0; cy < 2; cy++) for (int cz = 0; cz < 2; cz++)
                corners.Add(new Vector3(cx == 0 ? all.min.x : all.max.x, cy == 0 ? all.min.y : all.max.y, cz == 0 ? all.min.z : all.max.z));
            float minX = corners.Min(c => Vector3.Dot(c, sx)), maxX = corners.Max(c => Vector3.Dot(c, sx));
            float minY = corners.Min(c => Vector3.Dot(c, sy)), maxY = corners.Max(c => Vector3.Dot(c, sy));
            int sunTiles = 0;
            for (float x = minX + 40; x < maxX + 40; x += 76f)
                for (float y = minY + 40; y < maxY + 40; y += 76f)
                {
                    Vector3 c = sx * x + sy * y + all.center - sx * Vector3.Dot(all.center, sx) - sy * Vector3.Dot(all.center, sy);
                    camGo.transform.SetPositionAndRotation(c - sd * 2000f, sunRot);
                    vcam.Render(); sunTiles++;
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, Res, Res), 0, 0, false); RenderTexture.active = null;
                    var px = tex.GetRawTextureData<Color32>();
                    for (int i = 0; i < px.Length; i++)
                    {
                        var cc = px[i]; uint id = (uint)(cc.r | (cc.g << 8) | (cc.b << 16));
                        if (id != 0 && id - 1 < (uint)total) flags[id - 1] = 1;
                    }
                }
            log.AppendLine($"Shadow casters: {sunTiles} sun tiles.");
        }
        EditorUtility.ClearProgressBar();
        vcam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        Object.DestroyImmediate(camGo); Object.DestroyImmediate(proxyRoot);
        foreach (var m in idMats.Values) Object.DestroyImmediate(m);
        int visible = flags.Count(f => f != 0);
        int zeroMeshes = 0; var fracs = new List<float>();
        for (int i = 0; i < targets.Count; i++)
        {
            int n = (i + 1 < targets.Count ? bases[i + 1] : total) - bases[i], seen = 0;
            for (int k = 0; k < n; k++) if (flags[bases[i] + k] != 0) seen++;
            if (seen == 0)
            {
                zeroMeshes++;
                if (zeroMeshes <= 8)
                {
                    var b0 = targets[i].GetComponent<MeshRenderer>().bounds; float near = float.MaxValue;
                    foreach (var sp in samples) near = Mathf.Min(near, b0.SqrDistance(sp));
                    log.AppendLine($"  unseen: {targets[i].transform.parent.name}/{targets[i].name} centre {b0.center:F0} size {b0.size:F0} nearest sample {Mathf.Sqrt(near):0} m, verts {targets[i].sharedMesh.vertexCount}, idx {targets[i].sharedMesh.indexFormat}, scale {targets[i].transform.lossyScale:F2}");
                }
            }
            fracs.Add(seen / (float)Mathf.Max(1, n));
        }
        int firstQuarter = 0; for (int k = 0; k < total / 4; k++) if (flags[k] != 0) firstQuarter++;
        log.AppendLine($"Debug: meshes with nothing seen {zeroMeshes}/{targets.Count}; median seen {fracs.OrderBy(x => x).ElementAt(fracs.Count / 2):P0}; seen in first quarter of the buffer {firstQuarter:N0}.");
        log.AppendLine($"Visibility: {draws:N0} draws, {visible:N0} of {total:N0} triangles seen ({100f * visible / total:0.0}%), {sw.Elapsed.TotalSeconds:0} s.");

        // apply (keep originals in memory for a restore)
        var originals = new List<(Mesh mesh, Vector3[] v, Vector3[] n, Color32[] c, Vector2[] uv, Vector2[] uv2, int[] t, IndexFormat f)>();
        long trisBefore = 0, trisAfter = 0, vertsBefore = 0, vertsAfter = 0;
        for (int i = 0; i < targets.Count; i++)
        {
            var m = targets[i].sharedMesh;
            var ob = m.bounds;
            var t = m.triangles; var v = m.vertices; var nr = m.normals; var c = m.colors32; var uv = m.uv; var uv2 = m.uv2;
            originals.Add((m, v, nr, c, uv, uv2, t, m.indexFormat));
            trisBefore += t.Length / 3; vertsBefore += v.Length;
            var keep = new List<int>(t.Length);
            for (int k = 0; k < t.Length / 3; k++) if (cullKeepAll || flags[bases[i] + k] != 0) { keep.Add(t[k * 3]); keep.Add(t[k * 3 + 1]); keep.Add(t[k * 3 + 2]); }
            // compact vertices
            var remap = new Dictionary<int, int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nc = new List<Color32>(); var nu = new List<Vector2>(); var nu2 = new List<Vector2>();
            var nt = new int[keep.Count];
            for (int k = 0; k < keep.Count; k++)
            {
                int o = keep[k];
                if (!remap.TryGetValue(o, out int ni))
                {
                    ni = nv.Count; remap[o] = ni; nv.Add(v[o]);
                    if (nr.Length > o) nn.Add(nr[o]); if (c.Length > o) nc.Add(c[o]); if (uv.Length > o) nu.Add(uv[o]); if (uv2.Length > o) nu2.Add(uv2[o]);
                }
                nt[k] = ni;
            }
            m.Clear();
            m.indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(nv); if (nn.Count == nv.Count) m.SetNormals(nn); if (nc.Count == nv.Count) m.SetColors(nc);
            if (nu.Count == nv.Count) m.SetUVs(0, nu); if (nu2.Count == nv.Count) m.SetUVs(1, nu2);
            m.SetTriangles(nt, 0, false);
            m.bounds = ob;                                                          // keep LOD / culling bounds
            trisAfter += nt.Length / 3; vertsAfter += nv.Count;
        }

        // proof views (after)
        var after = proof.Select(v => RenderView(v.pos, v.rot)).ToList();
        double worst = 0, mean = 0; int worstI = 0;
        for (int i = 0; i < proof.Count; i++) { double d = PixelDiff(before[i], after[i]); if (d > worst) { worst = d; worstI = i; } mean += d / proof.Count; }
        System.IO.File.WriteAllBytes("Artifacts/Visual/cull-proof-before.png", before[worstI].EncodeToPNG());
        System.IO.File.WriteAllBytes("Artifacts/Visual/cull-proof-after.png", after[worstI].EncodeToPNG());
        log.AppendLine($"Worst view {worstI}: pos {proof[worstI].pos:F1} rot {proof[worstI].rot.eulerAngles:F0}; target submesh counts: {string.Join(",", targets.Select(t => t.sharedMesh.subMeshCount).Distinct())}");
        foreach (var t in before.Concat(after)) Object.DestroyImmediate(t);
        Unfreeze();
        log.AppendLine($"Proof: {proof.Count} views, changed pixels mean {mean * 100:0.000}%, worst {worst * 100:0.000}%.");
        if (worst > .002)
        {
            foreach (var o in originals)
            {
                o.mesh.Clear(); o.mesh.indexFormat = o.f; o.mesh.vertices = o.v; o.mesh.normals = o.n; o.mesh.colors32 = o.c;
                if (o.uv.Length > 0) o.mesh.uv = o.uv; if (o.uv2.Length > 0) o.mesh.uv2 = o.uv2; o.mesh.triangles = o.t; o.mesh.RecalculateBounds();
            }
            log.AppendLine("Visible change above tolerance: all meshes RESTORED, nothing saved.");
            return log.ToString();
        }
        foreach (var o in originals) EditorUtility.SetDirty(o.mesh);
        AssetDatabase.SaveAssets();
        log.AppendLine($"Removed {trisBefore - trisAfter:N0} of {trisBefore:N0} triangles ({100f * (trisBefore - trisAfter) / trisBefore:0.0}%), vertices {vertsBefore:N0} -> {vertsAfter:N0}. Saved. Total {sw.Elapsed.TotalSeconds:0} s.");
        System.IO.File.WriteAllText("Artifacts/Visual/mesh-cull.txt", log.ToString());
        return log.ToString();
    }

    static Texture2D RenderView(Vector3 pos, Quaternion rot)
    {
        const int W = 640, H = 400;
        var go = new GameObject("cull proof cam"); var cam = go.AddComponent<Camera>();
        cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = 70; cam.nearClipPlane = .05f; cam.farClipPlane = 2500;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 1 };
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
        return tex;
    }

    static double PixelDiff(Texture2D a, Texture2D b)
    {
        var pa = a.GetPixels32(); var pb = b.GetPixels32(); int diff = 0;
        for (int i = 0; i < pa.Length; i++)
            if (Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b) > 24) diff++;
        return diff / (double)pa.Length;
    }
}
