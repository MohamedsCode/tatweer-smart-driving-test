using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tatweer
{
    // Soft cloud shadows drifting over the city: the sun (main directional light) carries a tileable cloud cookie
    // (same noise as the sky's clouds) whose offset moves with the wind. URP applies main-light cookies in every lit
    // shader (roads, Jetta, city / architecture / foliage shaders), so the whole world shares one consistent shadow
    // pattern for the cost of one texture read per pixel. Uses scaled time: clouds stop while the game is paused.
    [RequireComponent(typeof(Light))]
    public class CloudShadows : MonoBehaviour
    {
        public Vector2 windMetresPerSecond = new Vector2(4.2f, 1.7f);
        public float cookieSize = 900f;
        UniversalAdditionalLightData data;
        Vector2 offset;

        void OnEnable()
        {
            var l = GetComponent<Light>();
            data = l.GetUniversalAdditionalLightData();
            if (data) data.lightCookieSize = new Vector2(cookieSize, cookieSize);
        }

        void Update()
        {
            if (!data) return;
            offset += windMetresPerSecond * Time.deltaTime;
            if (offset.x > cookieSize) offset.x -= cookieSize;
            if (offset.y > cookieSize) offset.y -= cookieSize;
            data.lightCookieOffset = offset;
        }

        public Vector2 Offset => offset;                     // tests
    }
}
