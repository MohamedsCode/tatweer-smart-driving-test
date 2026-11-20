#ifndef TATWEER_WIND_INCLUDED
#define TATWEER_WIND_INCLUDED
// Foliage wind for Quest (vertex shader only, a handful of sines - no textures).
//  WindSway:    whole-plant sway, growing with height above the ground (blob canopies, shrubs).
//  FoliageWind: WindSway + per-vertex motion weighted by vertex alpha (0 = rooted / trunk base, 1 = frond tip /
//               leaf-card edge): a springy bend along the wind with a slight lift, and a fast small leaf flutter
//               along the normal. Phases come from world position so neighbouring plants never move in lockstep;
//               slow gusts roll across the city.
static const float2 TATWEER_WIND_DIR = float2(.82, .57);

float WindGust(float3 wp, float t)
{
    return .55 + .45 * sin(t * .21 + wp.x * .011 + wp.z * .017) * sin(t * .13 + wp.x * .007 - wp.z * .009 + 1.3);
}

float3 WindSway(float3 positionOS, float amount)
{
    if (amount <= 0) return positionOS;
    float3 wp = TransformObjectToWorld(positionOS);
    float t = _Time.y;
    float gust = WindGust(wp, t);
    float s = (sin(t * 1.1 + wp.x * .19 + wp.z * .23) * .7 + sin(t * 2.3 + wp.x * .53 - wp.z * .41) * .15) * gust;
    float h = saturate((wp.y - 1.2) / 6.0);
    float3 offWS = float3(TATWEER_WIND_DIR.x * s, 0, TATWEER_WIND_DIR.y * s) * amount * h * h;
    return positionOS + TransformWorldToObjectDir(offWS, false);
}

float3 FoliageWind(float3 positionOS, float3 normalOS, float weight, float amount)
{
    if (amount <= 0) return positionOS;
    float3 wp = TransformObjectToWorld(positionOS);
    float t = _Time.y;
    float gust = WindGust(wp, t);
    float h = saturate((wp.y - 1.2) / 6.0);
    // 1) whole-plant sway (rooted at the ground)
    float sway = (sin(t * 1.1 + wp.x * .19 + wp.z * .23) * .7 + sin(t * 2.3 + wp.x * .53 - wp.z * .41) * .15) * gust;
    float3 off = float3(TATWEER_WIND_DIR.x, 0, TATWEER_WIND_DIR.y) * sway * amount * h * h;
    // 2) frond / branch bend: leans with the wind (bias + oscillation), tips lift a little as they bend
    float ph = dot(wp, float3(.37, .11, .29));
    float bend = (.35 + sin(t * 1.7 + ph) * .45 + sin(t * 3.3 + ph * 1.9) * .2) * gust;
    off += float3(TATWEER_WIND_DIR.x, .25 * abs(bend), TATWEER_WIND_DIR.y) * bend * amount * 2.4 * weight;
    // 3) leaf flutter: fast, small, along the surface normal
    float3 nWS = TransformObjectToWorldNormal(normalOS);
    off += nWS * sin(t * 9.0 + ph * 6.0) * cos(t * 6.1 + ph * 3.3) * .018 * weight * (.4 + gust);
    return positionOS + TransformWorldToObjectDir(off, false);
}
#endif
