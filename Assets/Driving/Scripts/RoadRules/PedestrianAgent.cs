using UnityEngine;

namespace DesertDrive.RoadRules
{
    // Lightweight pedestrian: procedural low-poly body with swinging limbs, no NavMesh, no colliders.
    // Robed styles (kandura, abaya) have a separate skirt mesh animated on the GPU (DesertDrive/ClothSway)
    // and feet-only legs with a shorter stride, so the legs never cut through the cloth.
    public class PedestrianAgent : MonoBehaviour
    {
        public Transform legL, legR, armL, armR, body;
        public Renderer skirt;
        public float stride = 7f;
        public float legSwingDeg = 26f;
        public float hipY = .95f, hemY = .06f, legLength = .84f;
        float phase, amount;
        MaterialPropertyBlock block;
        static readonly int WalkId = Shader.PropertyToID("_Walk"), StrideId = Shader.PropertyToID("_Stride");

        public void Animate(bool walking, float speed)
        {
            float dt = Time.deltaTime;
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
