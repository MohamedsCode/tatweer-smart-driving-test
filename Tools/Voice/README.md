# Instructor voice

The simulator ships **only prerecorded audio**: 33 mono OGG Vorbis clips in `Assets/Driving/Resources/Voice`
(705 KB on disk, 95.6 s of speech). No text-to-speech runs on the Quest 2 and nothing is downloaded at runtime.

## Voice and engine

| Item | Choice | Licence | Commercial use |
|---|---|---|---|
| Voice model | **Piper `en_GB-cori-high`** (UK English, female, "high" quality, 22.05 kHz) from `rhasspy/piper-voices` | Repository licence **MIT** | Yes |
| Training data | LibriVox recordings read by Cori Samuel; model trained from scratch by Bryce Beattie | **Public domain** (LibriVox) | Yes, no attribution required |
| TTS engine | `piper-tts` 1.8.0 (OHF-Voice/piper1-gpl) | GPL-3.0-or-later | Used only as a development tool on the PC. It is **not** included in the app; the GPL does not apply to the generated audio. |
| Intelligibility check | faster-whisper `small.en` (development only) | MIT | Not shipped |

Sources: model card `en/en_GB/cori/high/MODEL_CARD` and repository card (`license: mit`) at
https://huggingface.co/rhasspy/piper-voices ; LibriVox recordings are public domain (https://librivox.org).

Voices rejected for licensing: `en_US-hfc_female` (CC BY-NC-SA, non-commercial), `en_US-lessac` (restricted Blizzard 2013
licence), `en_US-amy` / `en_GB-jenny_dioco` (dataset terms not clearly commercial). Other commercially usable
alternatives: `en_US-ljspeech-high`, `en_US-kristin-medium` (public domain), `en_US-kathleen-medium` (CC0 data,
CC BY base model).

## Processing

- Synthesis: length scale 1.22 (calm instructor pace, about 2.7 words/s), noise 0.6, noise-w 0.6.
- Per clip: leading/trailing silence trimmed (60 ms / 150 ms kept), loudness normalised to -19 dBFS RMS,
  peaks capped at -1.5 dBFS, 8 ms fades, mono, 22.05 kHz, written as OGG Vorbis.
- Unity import: force mono, Vorbis quality 0.5, preserve sample rate, decompress on load (same override for Android).
- Verification: every clip transcribed with Whisper `small.en`; all 33 match their script word-for-word
  (a few clips were re-synthesised until they did). `Rules/stop_good` says "Good stop. You can continue when it's safe."
  (the popup reads "Good. You can continue when safe."), because the shorter phrase was not reliably clear.

## Regenerating

```
py -3.12 -m venv venv
venv/Scripts/python -m pip install piper-tts soundfile numpy
# download en_GB-cori-high.onnx and .onnx.json from rhasspy/piper-voices (en/en_GB/cori/high/)
venv/Scripts/python Tools/Voice/generate_voice.py --model en_GB-cori-high.onnx --out ../tts_work/out
```
Then run the Unity job `qa-voice-install` (copies the clips, sets import settings, verifies all ids load).
The clip ids and texts are listed in `generate_voice.py`.

The original Windows SAPI placeholder recordings (52 WAV files, 8.1 MB) are backed up outside the project at
`C:\UnityProjects\VRRR_backups\voice_sapi_original_2026-11-18`.
