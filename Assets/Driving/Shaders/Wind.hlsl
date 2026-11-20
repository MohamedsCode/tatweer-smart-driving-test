#ifndef TATWEER_WIND_INCLUDED
#define TATWEER_WIND_INCLUDED
// Gentle foliage sway (object-space offset). Amplitude grows with height above the ground so palm crowns and
// tree canopies move a few centimetres while shrubs barely stir; trunks live in the solid mesh and stay still.
float3 WindSway(float3 positionOS, float amount)
{
    if (amount <= 0) return positionOS;
    float3 wp = TransformObjectToWorld(positionOS);
    float t = _Time.y;
    float gust = .65 + .35 * sin(t * .21 + wp.x * .011 + wp.z * .017);   // slow gusts rolling across the city (~30 s)
    float s = (sin(t * 1.1 + wp.x * .19 + wp.z * .23) * .7 + sin(t * 2.3 + wp.x * .53 - wp.z * .41) * .15) * gust;
    float h = saturate((wp.y - 1.2) / 6.0);
    float3 offWS = float3(s, 0, s * .6) * amount * h * h;
    return positionOS + TransformWorldToObjectDir(offWS, false);
}
#endif
