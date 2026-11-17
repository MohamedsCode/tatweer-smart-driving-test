using UnityEngine;

namespace DesertDrive.RoadRules
{
    // Lightweight pedestrian: procedural low-poly body with swinging limbs, no NavMesh, no colliders.
    public class PedestrianAgent : MonoBehaviour
    {
        public Transform legL, legR, armL, armR;
        public float stride = 7f;
        float phase;
        public void Animate(bool walking, float speed)
        {
            if (walking) phase += Time.deltaTime * stride * Mathf.Clamp(speed / 1.3f, .5f, 1.5f);
            float a = walking ? Mathf.Sin(phase) * 26f : Mathf.MoveTowardsAngle(legL ? legL.localEulerAngles.x : 0, 0, Time.deltaTime * 120);
            if (legL) legL.localRotation = Quaternion.Euler(walking ? a : 0, 0, 0);
            if (legR) legR.localRotation = Quaternion.Euler(walking ? -a : 0, 0, 0);
            if (armL) armL.localRotation = Quaternion.Euler(walking ? -a * .7f : 0, 0, 0);
            if (armR) armR.localRotation = Quaternion.Euler(walking ? a * .7f : 0, 0, 0);
        }
    }
}
