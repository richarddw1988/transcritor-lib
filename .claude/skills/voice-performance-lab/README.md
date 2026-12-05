# Voice Performance Lab — Claude Code Skill

A local-first skill for analyzing speech and generated voices, detecting emotionless/robotic delivery, comparing takes, and creating actionable corrections for dubbing and TTS.

## What's included

- `SKILL.md`: agent workflow and safety boundaries.
- `scripts/analyze_voice.py`: local acoustic analysis using Praat via Parselmouth.
- `references/analysis-rubric.md`: evidence, scoring and report format.
- `references/tts-correction-playbook.md`: voice-acting directions and correction experiments.
- `references/models-and-datasets.md`: optional SER models and Brazilian Portuguese datasets.
- `references/local-judge-protocol.md`: two-pass acoustic-first judge protocol to prevent transcript bias, including an optional local Qwen2.5-Omni path.
- `requirements.txt`: Python dependencies.

## Install on Windows (Claude Code)

1. Copy the `voice-performance-lab` folder into your project at `.claude/skills/voice-performance-lab/`, or install it globally at `%USERPROFILE%\.claude\skills\voice-performance-lab\`.
2. Open a terminal in that folder and install the Python dependencies in an isolated environment:

```powershell
py -3 -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install --upgrade pip
pip install -r requirements.txt
```

3. Install FFmpeg and add it to `PATH` if you need MP3, M4A, MP4, WEBM or other compressed/video containers. WAV is the simplest format. Confirm with `ffmpeg -version`.
4. Restart Claude Code so the skill is discovered.

The skill instructions are portable; the bundled analyzer uses the Python environment where its dependencies are installed. When invoking the script, use that environment's Python executable.

## Usage

Analyze a short speech clip:

```powershell
python .claude/skills/voice-performance-lab/scripts/analyze_voice.py "D:\audio\take.wav" --output "D:\audio\take-report.json" --plot "D:\audio\take-plot.png"
```

Analyze a specific portion of a film/recording (timestamps can be `HH:MM:SS`):

```powershell
python .claude/skills/voice-performance-lab/scripts/analyze_voice.py "D:\video\scene.mp4" --start 00:34:10 --end 00:34:26 --output "D:\audio\scene-report.json" --plot "D:\audio\scene-plot.png"
```

For recordings longer than five minutes, use a focused passage or explicitly pass `--full` to analyze the entire recording.

Tune the pitch range when the voice is outside the default 70–500 Hz range:

```powershell
python scripts/analyze_voice.py "D:\audio\clip.wav" --pitch-floor 50 --pitch-ceiling 700 --output report.json
```

## Privacy and limitations

- The default analyzer is local and does not upload audio or call paid APIs.
- The script extracts acoustic features; it is not an emotion classifier, speaker identifier, health test or age/gender detector.
- Perceived voice presentation and emotion require an actual auditory/perceptual evaluation. Do not claim to have listened if only JSON, waveform or spectrogram data was inspected.
- Pitch, jitter, shimmer, HNR and spectral descriptors are affected by phonetic content, accent, microphone, room, noise, compression and voice settings. Prefer same-speaker baselines and matched A/B takes.
- For Portuguese, do not treat an English-trained emotion model as a ground-truth judge. Relevant PT-BR resources include CORAA-SER, VERBO, emoUERJ and EMOVOX-BR; each has different labels, size and recording style. Any optional model must be disclosed with its training language, data and limitations.

## References consulted

- Praat Voice tutorial: https://praat.org/manual/Voice
- Praat pitch analysis guidance: https://praat.org/manual/pitch_analysis_by_raw_cross-correlation.html
- Parselmouth API: https://parselmouth.readthedocs.io/en/stable/api_reference.html
- openSMILE acoustic feature documentation: https://audeering.github.io/opensmile/about.html
- Speech emotion recognition review (adults/children): https://link.springer.com/article/10.1007/s10772-025-10229-6
- Speech emotion recognition data-scarcity review: https://doi.org/10.1016/j.icte.2024.11.003
- CORAA-SER: https://github.com/rmarcacini/ser-coraa-pt-br
- EMOVOX-BR (2026): https://doi.org/10.1590/2317-1782/e20250111pt
