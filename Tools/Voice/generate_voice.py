"""Development-time instructor voice generation (never shipped; the app only contains the resulting audio).

Engine : Piper TTS (piper-tts 1.8.0, GPL-3.0) run offline on the development PC.
Voice  : en_GB-cori-high (rhasspy/piper-voices, MIT; trained from scratch on public-domain LibriVox recordings).

Usage:
  <venv>/Scripts/python generate_voice.py --model <path>/en_GB-cori-high.onnx --out <project>/Assets/Driving/Resources/Voice

Every clip id below is loaded by name at runtime:
  Voice/<id>               DrivingSimulator.Say
  Voice/Instructions/<id>  InstructionManager.Play (route intro, steps, feedback, results)
  Voice/Rules/<id>         InstructorWarningManager.Warn
Texts match the on-screen popup text (speed warnings omit the number, which the popup shows).
"""
import argparse, os, subprocess, sys, tempfile
import numpy as np
import soundfile as sf

CLIPS = {
    # session
    "welcome": "Welcome to the Tatweer Smart Driving Test. Select Start Driving when you are ready.",
    # instructions (InstructionRoute + InstructionManager)
    "Instructions/intro": "Welcome. I will give you five driving instructions. Complete at least four to pass.",
    "Instructions/instr1": "Drive to the central junction, and turn right.",
    "Instructions/instr2": "Continue straight. Stop at the red light at the next junction, then go when it turns green.",
    "Instructions/instr3": "Pedestrian crossing ahead. Give way to anyone crossing.",
    "Instructions/instr4": "At the end of this road, stop completely at the stop sign, then turn left.",
    "Instructions/instr5": "Pull over, and stop at the marked destination on the right.",
    "Instructions/instr_success": "Well done.",
    "Instructions/instr_fail": "That instruction was not completed correctly.",
    "Instructions/instr_reroute": "Let's get you back on the route.",
    "Instructions/results_pass": "Drive complete. Congratulations, you passed.",
    "Instructions/results_fail": "Drive complete. You did not pass this time. Review the feedback, and try again.",
    # road-rule warnings (InstructorWarningManager ids)
    "Rules/collision": "Collision! Slow down, and keep a safe distance.",
    "Rules/lane_indicate": "Remember to indicate before changing lanes.",
    "Rules/lane_side": "Keep to the correct side of the road.",
    "Rules/lane_solid": "Do not cross the solid line.",
    "Rules/lane_stay": "Please stay within your lane.",
    "Rules/ped_ahead": "Pedestrian crossing ahead.",
    "Rules/ped_contact": "Stop. You made contact with a pedestrian. The drive is paused.",
    "Rules/ped_failyield": "You failed to yield at the crossing.",
    "Rules/ped_giveway": "Please give way to the pedestrian.",
    "Rules/ped_slow": "Slow down, and watch for pedestrians.",
    "Rules/speed_l1": "You are exceeding the speed limit. Please slow down.",
    "Rules/speed_l2": "Reduce your speed to the posted limit.",
    "Rules/stop_ahead": "Stop sign ahead.",
    "Rules/stop_complete": "Please come to a complete stop.",
    "Rules/stop_good": "Good stop. You can continue when it's safe.",   # clearer than the popup text "Good. You can continue when safe."
    "Rules/stop_violation": "You did not stop at the stop sign.",
    "Rules/tl_ahead": "Traffic light ahead. Prepare to stop.",
    "Rules/tl_amber": "The light was amber, and you could have stopped safely.",
    "Rules/tl_red_stop": "Stop at the red light.",
    "Rules/tl_red_violation": "You crossed a red light.",
    "Rules/tl_wait_green": "Wait for the green signal.",
}

TARGET_RMS_DB = -19.0   # consistent loudness across clips
PEAK_CAP_DB = -1.5
HEAD_S, TAIL_S = 0.06, 0.15


def db(x): return 20 * np.log10(max(x, 1e-9))


def process(wav_in, ogg_out):
    a, sr = sf.read(wav_in, dtype="float32")
    if a.ndim > 1: a = a.mean(axis=1)
    env = np.abs(a)
    thr = 10 ** (-45 / 20)
    idx = np.where(env > thr)[0]
    a = a[max(0, idx[0] - int(HEAD_S * sr)): min(len(a), idx[-1] + int(TAIL_S * sr))]
    rms = np.sqrt(np.mean(a ** 2))
    gain = 10 ** ((TARGET_RMS_DB - db(rms)) / 20)
    peak = np.max(np.abs(a)) * gain
    if peak > 10 ** (PEAK_CAP_DB / 20): gain *= 10 ** (PEAK_CAP_DB / 20) / peak
    a = (a * gain).astype(np.float32)
    fade = int(0.008 * sr); a[:fade] *= np.linspace(0, 1, fade); a[-fade:] *= np.linspace(1, 0, fade)
    os.makedirs(os.path.dirname(ogg_out), exist_ok=True)
    sf.write(ogg_out, a, sr, format="OGG", subtype="VORBIS")
    return len(a) / sr, db(np.sqrt(np.mean(a ** 2))), db(np.max(np.abs(a)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--length-scale", default="1.22")   # calm, clear instructor pacing (~2.6 words/s)
    ap.add_argument("--noise-scale", default="0.6")
    ap.add_argument("--noise-w", default="0.6")
    args = ap.parse_args()
    tmp = tempfile.mkdtemp()
    for cid, text in CLIPS.items():
        raw = os.path.join(tmp, cid.replace("/", "_") + ".wav")
        subprocess.run([sys.executable, "-m", "piper", "-m", args.model, "-f", raw,
                        "--length-scale", args.length_scale, "--noise-scale", args.noise_scale, "--noise-w-scale", args.noise_w],
                       input=text.encode("utf-8"), check=True, capture_output=True)
        dur, rms, peak = process(raw, os.path.join(args.out, cid + ".ogg"))
        print(f"{cid:28s} {dur:5.2f}s  rms {rms:6.1f} dBFS  peak {peak:5.1f} dBFS  | {text}")


if __name__ == "__main__":
    main()
