using System.Collections.Generic;
using UnityEngine;

namespace Tatweer
{
    // A few small flocks circling high over the city (45-90 m): a quiet sign of life in the sky. Each flock is one
    // mesh of 5-9 V-shaped birds (wings flap in the Tatweer/Birds shader) on a slowly drifting circular path that
    // banks into its turn. Spawned at runtime around the start area; no assets, ~40 triangles per flock.
    public class BirdFlocks : MonoBehaviour
    {
        public int flocks = 4;
        public float radiusMin = 140f, radiusMax = 420f;
        readonly List<Flock> list = new List<Flock>();
        Material mat;

        class Flock { public Transform t; public Vector3 centre; public float r, speed, height, phase; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<BirdFlocks>() || !FindFirstObjectByType<DrivingSimulator>()) return;
            new GameObject("Bird flocks").AddComponent<BirdFlocks>();
        }

        void Start()
        {
            // the material ships in Resources (keeps its shader in the player build)
            var src = Resources.Load<Material>("Environment/WB_Birds");
            var shader = src ? src.shader : Shader.Find("Tatweer/Birds");
            if (!shader) { enabled = false; return; }
            mat = src ? new Material(src) : new Material(shader);
            mat.enableInstancing = true;
            var sim = FindFirstObjectByType<DrivingSimulator>();
            Vector3 origin = sim ? sim.transform.position : Vector3.zero;
            var rnd = new System.Random(4711);
            for (int i = 0; i < flocks; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, d = Mathf.Lerp(radiusMin, radiusMax, (float)rnd.NextDouble());
                var go = new GameObject("Flock " + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = FlockMesh(rnd, 5 + rnd.Next(5));
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                list.Add(new Flock
                {
                    t = go.transform,
                    centre = origin + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d),
                    r = 25f + (float)rnd.NextDouble() * 40f,
                    speed = (rnd.Next(2) == 0 ? 1 : -1) * (.10f + (float)rnd.NextDouble() * .08f),
                    height = 45f + (float)rnd.NextDouble() * 45f,
                    phase = (float)rnd.NextDouble() * 10f,
                });
            }
        }

        static Mesh FlockMesh(System.Random rnd, int birds)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int b = 0; b < birds; b++)
            {
                Vector3 o = new Vector3(((float)rnd.NextDouble() - .5f) * 9f, ((float)rnd.NextDouble() - .5f) * 3f, ((float)rnd.NextDouble() - .5f) * 9f);
                float s = .8f + (float)rnd.NextDouble() * .4f, ph = (float)rnd.NextDouble();
                int k = v.Count;
                // body + two wings (birds fly along +Z)
                v.Add(o + new Vector3(0, 0, .45f) * s); v.Add(o + new Vector3(0, 0, -.35f) * s);
                v.Add(o + new Vector3(-.75f, .05f, -.05f) * s); v.Add(o + new Vector3(.75f, .05f, -.05f) * s);
                c.Add(new Color(0, ph, 0)); c.Add(new Color(0, ph, 0)); c.Add(new Color(1, ph, 0)); c.Add(new Color(1, ph, 0));
                t.AddRange(new[] { k, k + 2, k + 1, k, k + 1, k + 3 });
            }
            var m = new Mesh { name = "Flock" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one * 2f);
            return m;
        }

        void Update()
        {
            float time = Time.time;
            foreach (var f in list)
            {
                float a = f.phase + time * f.speed;
                Vector3 drift = new Vector3(Mathf.Sin(time * .013f + f.phase) * 30f, 0, Mathf.Cos(time * .011f + f.phase) * 30f);
                Vector3 p = f.centre + drift + new Vector3(Mathf.Cos(a) * f.r, f.height + Mathf.Sin(time * .2f + f.phase) * 4f, Mathf.Sin(a) * f.r);
                Vector3 tangent = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * Mathf.Sign(f.speed);
                f.t.SetPositionAndRotation(p, Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(0, 0, -Mathf.Sign(f.speed) * 12f));
            }
        }

        void OnDestroy() { if (mat) Destroy(mat); }
    }
}
