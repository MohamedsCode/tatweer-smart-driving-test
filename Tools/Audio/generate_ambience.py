"""Offline synthesis of the simulator's ambience and vehicle sounds (no third-party recordings, no licences).

Writes mono OGG Vorbis clips to Assets/Driving/Resources/Audio/Ambience:
  city_bed    40 s seamless loop  - distant traffic wash with slow swells and faint far-off pass-bys
  wind        30 s seamless loop  - soft gusting air
  bird_1..4   short calls         - small warbles / chirps (played rarely, spatially)
  engine      seamless loop       - V8 idle harmonics; pitch follows RPM at runtime
  road        8 s seamless loop   - tyre / road roar; volume follows speed at runtime
Usage: <python with numpy+soundfile> generate_ambience.py <output folder>
"""
import os, sys
import numpy as np
import soundfile as sf

SR = 22050
rng = np.random.default_rng(7)


def lowpass(x, cutoff):
    # one-pole low-pass (run twice for a gentle 12 dB/oct slope)
    a = np.exp(-2 * np.pi * cutoff / SR)
    for _ in range(2):
        y = np.empty_like(x); acc = 0.0
        for i in range(len(x)):
            acc = (1 - a) * x[i] + a * acc; y[i] = acc
        x = y
    return x


def highpass(x, cutoff): return x - lowpass(x, cutoff)


def loop_fade(x, seconds=2.0):
    # make a seamless loop: crossfade the tail into the head
    n = int(seconds * SR)
    head, tail = x[:n].copy(), x[-n:].copy()
    w = np.linspace(0, 1, n)
    x = x[:-n].copy()
    x[:n] = head * w + tail * (1 - w)
    return x


def smooth_noise(n, rate_hz):
    # slowly varying random envelope (0..1)
    k = max(2, int(n / SR * rate_hz) + 2)
    pts = rng.random(k)
    env = np.interp(np.linspace(0, k - 1, n), np.arange(k), pts)
    return env


def norm(x, peak=.5):
    return (x / (np.max(np.abs(x)) + 1e-9) * peak).astype(np.float32)


def city_bed(sec=42):
    n = sec * SR
    brown = np.cumsum(rng.normal(0, 1, n)); brown -= lowpass(brown, 8)   # remove drift
    hum = lowpass(brown, 260) * (0.65 + 0.35 * smooth_noise(n, .15))
    t = np.arange(n) / SR
    # faint distant pass-bys: band-limited noise swells, 6-9 s apart
    passes = np.zeros(n)
    for c in np.arange(3, sec - 3, rng.uniform(6, 9)):
        w = np.exp(-((t - c) / rng.uniform(1.2, 2.2)) ** 2)
        passes += w * rng.uniform(.3, .6)
    swish = highpass(lowpass(rng.normal(0, 1, n), 900), 180) * passes
    x = norm(hum, .8) + norm(swish, .25)
    return norm(loop_fade(x), .45)


def wind(sec=32):
    n = sec * SR
    w = highpass(lowpass(rng.normal(0, 1, n), 1100), 160)
    gust = 0.35 + 0.65 * smooth_noise(n, .25) ** 2
    return norm(loop_fade(w * gust), .4)


def bird(kind):
    # small FM chirps / warbles with natural envelopes
    calls = []
    for i in range([3, 2, 4, 1][kind]):
        d = rng.uniform(.08, .22)
        tt = np.arange(int(d * SR)) / SR
        f0 = rng.uniform(2600, 4200)
        sweep = f0 * (1 + [.35, -.25, .5, .2][kind] * tt / d)
        trill = 1 + .05 * np.sin(2 * np.pi * rng.uniform(25, 45) * tt)
        phase = 2 * np.pi * np.cumsum(sweep * trill) / SR
        env = np.sin(np.pi * tt / d) ** 1.5
        calls.append(np.sin(phase) * env * rng.uniform(.6, 1))
        calls.append(np.zeros(int(rng.uniform(.05, .14) * SR)))
    x = np.concatenate([np.zeros(int(.02 * SR))] + calls)
    return norm(x, .5)


def engine(sec=4.0):
    # idle firing frequency ~46 Hz (V8 at ~700 rpm) with a soft harmonic stack and slight unsteadiness
    n = int(sec * SR); t = np.arange(n) / SR
    f = 46.0
    wob = 1 + .004 * np.sin(2 * np.pi * 1.3 * t)
    phase = 2 * np.pi * f * np.cumsum(wob) / SR
    x = sum((1 / (k ** 1.1)) * np.sin(k * phase + rng.uniform(0, 6.28)) for k in range(1, 9))
    x += .15 * lowpass(rng.normal(0, 1, n), 400)
    x = lowpass(x, 900)
    # seamless: integer number of cycles via crossfade
    return norm(loop_fade(x, .5), .5)


def road(sec=9):
    n = sec * SR
    r = highpass(lowpass(rng.normal(0, 1, n), 700), 60)
    r *= 0.85 + 0.15 * smooth_noise(n, 2)
    return norm(loop_fade(r), .5)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "out_ambience"
    os.makedirs(out, exist_ok=True)
    clips = {"city_bed": city_bed(), "wind": wind(), "engine": engine(), "road": road()}
    for k in range(4): clips[f"bird_{k + 1}"] = bird(k)
    for name, data in clips.items():
        # libsndfile's Vorbis encoder can crash on large single writes: stream in small blocks
        with sf.SoundFile(os.path.join(out, name + ".ogg"), "w", SR, 1, format="OGG", subtype="VORBIS") as f:
            for i in range(0, len(data), 4096): f.write(data[i:i + 4096])
        print(f"{name:10s} {len(data) / SR:5.1f} s")


if __name__ == "__main__":
    main()
