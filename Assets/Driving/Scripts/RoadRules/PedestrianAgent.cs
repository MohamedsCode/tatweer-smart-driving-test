using UnityEngine;

namespace Tatweer.RoadRules
{
    // Lightweight pedestrian: procedural low-poly body with swinging limbs, no NavMesh, no colliders.
    // Robed styles (kandura, abaya) have a separate skirt mesh animated on the GPU (Tatweer/ClothSway)
    // and feet-only legs with a shorter stride, so the legs never cut through the cloth.
    public class PedestrianAgent : MonoBehaviour
    {
        // Distance LOD (checked every few frames): the skinned character near the driver, the low-poly figure far
        // away. The walk animation plays in place at a rate matched to walking speed; standing holds frame 0.
        void AnimateSkin(bool walking, float speed)
        {
            if (++lodFrame % 6 == 0 || !lodInit)
            {
                if (!viewer) { var cam = Camera.main; viewer = cam ? cam.transform : null; }
                bool near = !viewer || (viewer.position - transform.position).sqrMagnitude < lodDistance * lodDistance;
                if (near != nearShown || !lodInit)
                {
                    nearShown = near; lodInit = true;
                    if (skinRoot) skinRoot.SetActive(near);
                    foreach (var r in lowParts) if (r) r.enabled = !near;
                }
            }
            if (!nearShown || !skin.isActiveAndEnabled) return;
            float target = walking ? Mathf.Clamp(speed / 1.3f, .6f, 2.4f) * 1.15f : 0f;
            if (!walking && skin.speed > 0) skin.Play("Walk", 0, 0f);       // settle into the stance frame
            skin.speed = target;
        }

        public Transform legL, legR, armL, armR, body;
        public Renderer skirt;
        [Header("Skinned model (near) / low-poly figure (far)")]
        public Animator skin;
        public GameObject skinRoot;
        public Renderer[] lowParts = new Renderer[0];
        public float lodDistance = 55f;
        bool nearShown, lodInit; int lodFrame;
        static Transform viewer;
        public float stride = 7f;
        public float legSwingDeg = 26f;
        public float hipY = .95f, hemY = .06f, legLength = .84f;
        float phase, amount;
        MaterialPropertyBlock block;
        static readonly int WalkId = Shader.PropertyToID("_Walk"), StrideId = Shader.PropertyToID("_Stride");

        public void Animate(bool walking, float speed)
        {
            float dt = Time.deltaTime;
            if (skin) AnimateSkin(walking, speed);
            if (walking) phase += dt * stride * Mathf.Clamp(speed / 1.3f, .5f, 1.5f);
            amount = Mathf.MoveTowards(amount, walking ? 1 : 0, dt * 3f);
            if (!walking && amount <= 0) phase = Mathf.MoveTowards(phase, Mathf.Round(phase / Mathf.PI) * Mathf.PI, dt * 4f);
            float a = Mathf.Sin(phase) * legSwingDeg * amount;
            if (legL) legL.localRotation = Quaternion.Euler(a, 0, 0);
            if (legR) legR.localRotation = Quaternion.Euler(-a, 0, 0);
            if (armL) armL.localRotation = Quaternion.Euler(-a * .7f, 0, 0);
            if (armR) armR.localRotation = Quaternion.Euler(a * .7f, 0, 0);
            if (body) body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Cos(phase)) * .018f * amount, 0);
            if (skirt)
            {
                block ??= new MaterialPropertyBlock();
                skirt.GetPropertyBlock(block);
                block.SetVector(WalkId, new Vector4(phase, amount, hipY, hemY));
                block.SetVector(StrideId, new Vector4(legSwingDeg * Mathf.Deg2Rad, legLength, speed, 0));
                skirt.SetPropertyBlock(block);
                if (body) skirt.transform.localPosition = body.localPosition;
            }
        }
    }
}
