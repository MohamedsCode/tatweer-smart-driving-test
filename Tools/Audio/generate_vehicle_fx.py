"""Offline synthesis of short vehicle sound effects (no third-party recordings, no licences).

Writes mono OGG Vorbis clips to <out> (Assets/Driving/Resources/Audio/Vehicle):
  indicator_tick / indicator_tock  relay click pair for the turn signal (alternating, like a real flasher relay)
  door_close                       heavy SUV door: latch click, body thump, short cabin resonance
  kerb_thump                       tyre hitting / riding up a kerb: low rubber thud with a short scrub
  kerb_scrub                       light tyre scrub against a kerb
Usage: <python with numpy+soundfile> generate_vehicle_fx.py <output folder>
"""
import os, sys
import numpy as np
import soundfile as sf

SR = 44100
rng = np.random.default_rng(11)


def t(sec): return np.arange(int(sec * SR)) / SR


def lowpass(x, cutoff, passes=2):
    a = np.exp(-2 * np.pi * cutoff / SR)
    for _ in range(passes):
        y = np.empty_like(x); acc = 0.0
        for i in range(len(x)):
            acc = (1 - a) * x[i] + a * acc; y[i] = acc
        x = y
    return x


def highpass(x, cutoff): return x - lowpass(x, cutoff)


def env(n, attack, decay):
    tt = np.arange(n) / SR
    return np.minimum(1, tt / max(attack, 1e-4)) * np.exp(-tt / decay)


def pad(x, sec): return np.concatenate([np.zeros(int(sec * SR)), x])


def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out


def norm(x, peak): return x / (np.max(np.abs(x)) + 1e-9) * peak


def fade_out(x, sec=.01):
    n = int(sec * SR); x = x.copy(); x[-n:] *= np.linspace(1, 0, n); return x


def relay(click_hz, body_hz):
    n = int(.06 * SR)
    noise = highpass(rng.standard_normal(n), 1500) * env(n, .0003, .004)
    ring = np.sin(2 * np.pi * click_hz * t(.06)) * env(n, .0002, .006) * .5
    body = np.sin(2 * np.pi * body_hz * t(.06)) * env(n, .001, .012) * .35
    return fade_out(norm(noise + ring + body, .5))


def door_close():
    latch_n = int(.05 * SR)
    latch = highpass(rng.standard_normal(latch_n), 2000) * env(latch_n, .0002, .005)
    latch2 = pad(highpass(rng.standard_normal(latch_n), 2500) * env(latch_n, .0002, .004) * .6, .018)
    n = int(.6 * SR); tt = t(.6)
    thump = (np.sin(2 * np.pi * 62 * tt) + .6 * np.sin(2 * np.pi * 95 * tt)) * env(n, .002, .07)
    thud_noise = lowpass(rng.standard_normal(n), 300) * env(n, .001, .05) * 3
    cabin = np.sin(2 * np.pi * 140 * tt) * env(n, .004, .12) * .15
    seal = lowpass(highpass(rng.standard_normal(n), 400), 2500) * env(n, .001, .03) * .3
    x = mix(pad(latch * .5, .004), pad(latch2 * .5, .004), thump, thud_noise, cabin, seal)
    return fade_out(norm(x, .85), .05)


def kerb_thump():
    n = int(.45 * SR); tt = t(.45)
    thud = (np.sin(2 * np.pi * 48 * tt) + .5 * np.sin(2 * np.pi * 75 * tt)) * env(n, .003, .06)
    rubber = lowpass(rng.standard_normal(n), 220) * env(n, .002, .05) * 3
    scrub = lowpass(highpass(rng.standard_normal(n), 300), 1800) * env(n, .01, .09) * .35
    rattle = highpass(rng.standard_normal(n), 2500) * env(n, .001, .015) * .12
    return fade_out(norm(mix(thud, rubber, scrub, rattle), .85), .04)


def kerb_scrub():
    n = int(.35 * SR)
    x = lowpass(highpass(rng.standard_normal(n), 250), 1600)
    am = 1 + .5 * np.sin(2 * np.pi * 23 * t(.35))
    return fade_out(norm(x * am * env(n, .02, .12), .6), .05)


def main(out):
    os.makedirs(out, exist_ok=True)
    clips = {
        'indicator_tick': relay(3200, 900),
        'indicator_tock': relay(2600, 700),
        'door_close': door_close(),
        'kerb_thump': kerb_thump(),
        'kerb_scrub': kerb_scrub(),
    }
    for name, x in clips.items():
        path = os.path.join(out, name + '.ogg')
        with sf.SoundFile(path, 'w', SR, 1, format='OGG', subtype='VORBIS') as f:
            for i in range(0, len(x), 4096): f.write(x[i:i + 4096].astype(np.float32))
        print(name, f'{len(x) / SR:.2f}s')


if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else 'Assets/Driving/Resources/Audio/Vehicle')
