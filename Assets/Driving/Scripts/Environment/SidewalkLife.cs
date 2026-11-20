using System.Collections.Generic;
using Tatweer.RoadRules;
using UnityEngine;

namespace Tatweer
{
    // People walking along the footways around the driver (not only at crossings). Walkers are runtime copies of
    // the crossing pedestrians (same skinned / low-poly LOD figures and walk animation), kept on the footway between
    // the kerb and the plot edge, clear of junctions and crossings, and never on the carriageway, so they take no
    // part in the rules or tests. They spawn 60-150 m from the car, turn back at the end of a block, and are
    // recycled once the car has left them behind. Pure ambience: no colliders, no physics.
    [DefaultExecutionOrder(200)]
    public class SidewalkLife : MonoBehaviour
    {
        public int walkers = 10;
        public float spawnMin = 60f, spawnMax = 150f, recycleDistance = 190f;
        public float laneFromKerb = 3.0f;                 // footway runs kerb (halfWidth) .. halfWidth + 4 m
        const float FootwayY = .18f;

        class Walker
        {
            public PedestrianAgent agent; public bool live;
            public int seg; public float along, dir, side, lateral, speed, lo, hi, pauseUntil;
        }
        readonly List<Walker> list = new List<Walker>();
        RoadNetwork net;
        System.Random rnd = new System.Random(2718);
        float totalLength;
        public int LiveCount { get; private set; }        // tests

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<SidewalkLife>() || !FindFirstObjectByType<RoadNetwork>()) return;
            new GameObject("Pavement walkers").AddComponent<SidewalkLife>();
        }

        void Start()
        {
            net = RoadNetwork.Instance ? RoadNetwork.Instance : FindFirstObjectByType<RoadNetwork>();
            if (!net || net.data == null || net.data.segments == null) { enabled = false; return; }
            // templates: the crossing pedestrians (several clothing styles)
            var templates = new List<PedestrianAgent>();
            foreach (var c in FindObjectsByType<PedestrianCrossingController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.agents != null) foreach (var a in c.agents) if (a && templates.Count < 24) templates.Add(a);
            if (templates.Count == 0) { enabled = false; return; }
            for (int i = 0; i < walkers; i++)
            {
                var src = templates[(i * 7 + 3) % templates.Count];
                bool was = src.gameObject.activeSelf;
                src.gameObject.SetActive(false);                    // clone inactive: no Awake/OnEnable side effects yet
                var go = Instantiate(src.gameObject, transform);
                src.gameObject.SetActive(was);
                go.name = "Pavement walker " + i;
                list.Add(new Walker { agent = go.GetComponent<PedestrianAgent>() });
            }
            foreach (var s in net.data.segments) totalLength += s.length;
        }

        void Update()
        {
            if (!net) return;
            Vector3 player = net.Player.position;
            if (player == Vector3.zero && net.simulator && net.simulator.Car) player = net.simulator.Car.transform.position;
            float dt = Time.deltaTime;
            bool spawnedThisFrame = false;
            LiveCount = 0;
            foreach (var w in list)
            {
                if (!w.live)
                {
                    if (!spawnedThisFrame && dt > 0) spawnedThisFrame = TrySpawn(w, player);
                    continue;
                }
                LiveCount++;
                bool walking = Time.time >= w.pauseUntil && dt > 0;
                if (walking)
                {
                    w.along += w.dir * w.speed * dt;
                    if (w.along < w.lo || w.along > w.hi)
                    {
                        // end of the block: turn round after a short pause
                        w.along = Mathf.Clamp(w.along, w.lo, w.hi); w.dir = -w.dir;
                        w.pauseUntil = Time.time + 1f + (float)rnd.NextDouble() * 2.5f;
                    }
                }
                Pose(w, out var pos, out var fwd);
                w.agent.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
                w.agent.Animate(walking, w.speed);
                if ((pos - player).sqrMagnitude > recycleDistance * recycleDistance) { w.live = false; w.agent.gameObject.SetActive(false); }
            }
        }

        bool TrySpawn(Walker w, Vector3 player)
        {
            var segs = net.data.segments;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                // pick a segment weighted by length, then a spot on one of its footways
                float pick = (float)rnd.NextDouble() * totalLength; int si = 0;
                for (; si < segs.Length - 1; si++) { if (pick < segs[si].length) break; pick -= segs[si].length; }
                var s = segs[si];
                if (s.points == null || s.points.Length < 2) continue;
                float lo = JunctionClear(s.nodeA) , hi = s.length - JunctionClear(s.nodeB);
                if (hi - lo < 25) continue;
                w.seg = si; w.lo = lo; w.hi = hi;
                w.along = Mathf.Lerp(lo, hi, (float)rnd.NextDouble());
                w.side = rnd.Next(2) == 0 ? -1 : 1;
                w.lateral = s.halfWidth + laneFromKerb + ((float)rnd.NextDouble() - .5f) * .8f;
                w.dir = rnd.Next(2) == 0 ? -1 : 1;
                w.speed = 1.05f + (float)rnd.NextDouble() * .45f;
                Pose(w, out var pos, out _);
                float d2 = (pos - player).sqrMagnitude;
                if (d2 < spawnMin * spawnMin || d2 > spawnMax * spawnMax) continue;
                if (NearCrossing(pos, 16f) || NearOtherWalker(w, pos, 5f)) continue;
                w.live = true; w.pauseUntil = 0;
                w.agent.transform.position = pos;
                w.agent.gameObject.SetActive(true);
                return true;
            }
            return false;
        }

        float JunctionClear(int node)
        {
            var n = net.data.nodes;
            return (node >= 0 && node < n.Length ? n[node].junctionRadius : 15f) + 8f;
        }

        void Pose(Walker w, out Vector3 pos, out Vector3 fwd)
        {
            var s = net.data.segments[w.seg];
            var p = s.points; var a = s.along;
            int i = 0;
            if (a != null && a.Length == p.Length) { while (i < p.Length - 2 && a[i + 1] < w.along) i++; }
            float seglen = a != null && a.Length == p.Length ? Mathf.Max(.01f, a[i + 1] - a[i]) : Vector3.Distance(p[i], p[i + 1]);
            float u = a != null && a.Length == p.Length ? Mathf.Clamp01((w.along - a[i]) / seglen) : 0;
            Vector3 c = Vector3.Lerp(p[i], p[i + 1], u);
            Vector3 tan = (p[i + 1] - p[i]); tan.y = 0; tan.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, tan);
            pos = c + right * (w.side * w.lateral); pos.y = FootwayY;
            fwd = tan * w.dir;
        }

        bool NearCrossing(Vector3 p, float r)
        {
            var cs = net.data.crossings; if (cs == null) return false;
            foreach (var c in cs) { var d = c.center - p; d.y = 0; if (d.sqrMagnitude < (r + c.halfLength) * (r + c.halfLength)) return true; }
            return false;
        }

        bool NearOtherWalker(Walker self, Vector3 p, float r)
        {
            foreach (var w in list) if (w != self && w.live && (w.agent.transform.position - p).sqrMagnitude < r * r) return true;
            return false;
        }
    }
}
