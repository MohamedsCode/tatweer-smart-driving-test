using UnityEngine;

namespace Tatweer
{
    // Marks a renderer built by an editor merge step (draw-call reduction) and remembers the renderers it replaced,
    // so the merge can be undone / re-run exactly. No runtime behaviour.
    public class MergedMesh : MonoBehaviour
    {
        public Renderer[] sources = new Renderer[0];
    }
}
