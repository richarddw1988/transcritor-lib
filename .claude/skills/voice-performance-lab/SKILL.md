---
name: voice-performance-lab
description: Analyze speech recordings and generated voices for perceived vocal presentation, acoustic voice quality, prosody, emotion, naturalness, vocal strain, and TTS/dubbing performance. Use when audio sounds flat, robotic, emotionless, mismatched to a character, or when the user wants a voice characterized, compared, calibrated, or corrected. Produces local acoustic measurements and actionable per-segment voice-direction/TTS adjustments. Does not diagnose health conditions or infer a speaker's actual identity, sex, gender, or exact age from audio.
---

# Voice Performance Lab

A local-first workflow for evaluating **how a voice sounds**, not merely what the transcript says. Treat every result as evidence with uncertainty. Never claim that acoustic features prove a person's identity, age, gender, medical condition, or inner emotional state.

## Core operating principle

Separate these evidence channels and do not let one substitute for another:

1. **Acoustic evidence:** measurable pitch contour, intensity, rhythm, pauses, voicing, harmonicity/noise, spectral shape, clipping and recording quality.
2. **Auditory/perceptual evidence:** what an audio-capable listener actually hears: emotion, vocal texture, character impression, strain, naturalness and expressive intent. If the current model/tool cannot directly listen to the audio, say so. A spectrogram is not a substitute for listening.
3. **Linguistic/context evidence:** transcript, punctuation, scene context and requested emotion. Inspect this only after the acoustic-only pass to reduce semantic bias.
4. **Synthesis controls:** engine-specific controls, SSML or natural-language acting instructions. Do not assume every TTS engine supports pitch, style, emotion, speed or inline directions.

Never tell the user that the file was “heard” if only its transcript, metadata, waveform or spectrogram was inspected.

## When to activate

Use this skill for requests involving:
- audio/video speech analysis, speaker voice qualities or vocal characterization;
- perceived feminine-/masculine-coded, youthful-/mature-sounding, childlike or older-sounding voice presentation;
- emotion, prosody, expressiveness, monotony, robotic delivery or dubbing quality;
- vocal strain, hoarseness, breathiness, crying, fatigue-like delivery or audible distress;
- comparison of TTS voices, voice models, voice conversion, dubbing takes or reference performances;
- actionable instructions to improve a generated voice.

## Workflow

### 1. Establish the material and the target

- Resolve the exact audio/video file path. Do not search unrelated folders or inspect unrelated recordings.
- Determine whether the user wants characterization, quality assurance, emotion recognition, voice correction, A/B comparison or all of these.
- For long films or recordings, select the requested timestamp/scene or ask the user for the passage. Do not silently analyze only the opening of a long file.
- Preserve the original file. Never overwrite it.
- Keep audio local by default. Do not upload recordings to cloud models or third-party sites unless the user explicitly authorizes that route.

### 2. Run objective acoustic analysis

Resolve the script path relative to this skill folder (not the project working directory), and run it with the Python environment containing the requirements. Use the bundled script first:

```bash
python scripts/analyze_voice.py "PATH_TO_AUDIO" --output "voice-report.json" --plot "voice-report.png"
```

For a segment, specify seconds or `HH:MM:SS`:

```bash
python scripts/analyze_voice.py "PATH_TO_AUDIO" --start 00:02:14 --end 00:02:31 --output "segment-report.json" --plot "segment-report.png"
```

For a recording longer than five minutes, select a segment or explicitly use `--full`. For compressed formats or video, FFmpeg is required. Supported formats depend on FFmpeg/SoundFile availability; WAV is the safest interchange format.

Read the JSON report and inspect the generated plot when available. Segment/activity timestamps are absolute relative to the original media file; the plot time axis is relative to the selected passage. Check:
- F0 median, p10–p90 range, semitone variability and voiced-frame ratio;
- intensity distribution and dynamic range;
- possible pauses and energy-activity regions (these are not guaranteed speech/VAD labels);
- jitter, shimmer and HNR when Praat can estimate them reliably;
- spectral centroid, rolloff, flatness and zero-crossing rate as limited timbral/noisiness descriptors;
- clipping, peak level and sample-rate/channel information.

Do not assign a fixed “male/female/child/adult” class from F0 thresholds. Pitch ranges overlap substantially and vary with person, language, style, health, microphone and performance. Prefer a within-speaker baseline and describe the observable range.

### 3. Perform an acoustic-only interpretation before reading the transcript

If direct audio perception is available, listen to the recording without looking at the transcript or the requested emotion first. Record only what is audible:
- perceived vocal presentation (e.g. masculine-coded, feminine-coded, androgynous, youthful-sounding, mature-sounding), with confidence and caveats;
- vocal register, resonance, texture, breathiness, roughness, nasality, projection and articulation;
- emotional delivery and its changes over time;
- pacing, phrase-final intonation, emphasis, pauses, breath placement and energy variation;
- naturalness versus read-aloud/robotic quality;
- signs of strain, crying, breathlessness or apparent fatigue, without diagnosing their cause.

If an audio model is unavailable, do not fake this step. Provide the measurable acoustic report and label the perceptual assessment “not directly evaluated”. If local Qwen2.5-Omni is available, use it only as a second-opinion listener through an integration that actually passes audio; follow `references/local-judge-protocol.md` and do not assume an Ollama text endpoint is receiving the waveform.

### 4. Analyze emotion by segment, not only globally

Use short, semantically complete units (usually one sentence or 2–8 seconds). Track a timeline rather than assigning one emotion to an entire long file.

For each segment, distinguish:
- **emotion:** what feeling is communicated;
- **arousal/energy:** low, medium or high activation;
- **valence:** negative, neutral or positive tone;
- **delivery:** whisper, restrained, conversational, projected, shouted, crying, breathless, etc.;
- **vocal texture:** smooth, airy, rough, trembling, pressed, nasal, resonant, etc.;
- **confidence:** high / medium / low, with the supporting evidence.

Allow mixed, subtle, changing or ambiguous emotions. “Neutral” is a valid answer. A model prediction is a hypothesis, not ground truth. Emotion classifiers trained on acted English datasets may fail on spontaneous speech, Portuguese, regional accents, children, mixed emotions and synthetic voices.

### 5. Evaluate for flatness / robotic delivery

Do not equate “more pitch variation” with “better acting”. Compare the take to the same voice's baseline and the intended scene.

Inspect at least these independent dimensions:
1. **Pitch contour:** narrow or repetitive F0 movement; missing rises in questions; identical phrase endings; no meaningful contrast between clauses.
2. **Intensity dynamics:** uniform loudness; no softening, projection or emphasis where meaning calls for it.
3. **Timing:** mechanically even syllables; no thought groups; pauses too short, too long or absent; unnatural phrase-final timing.
4. **Emphasis:** key words receive no stress; every syllable carries equal weight; stress lands on the wrong word.
5. **Voice quality:** constant texture despite changing emotional intent; excessive breathiness/roughness; compressed or synthetic artifacts.
6. **Articulation:** over-pronounced syllables, swallowed endings, unnatural consonants, vowel errors or language/accent mismatch.
7. **Character continuity:** identity drifts across segments, or each scene uses the same emotional setting despite different circumstances.

Classify the failure as one or more of:
- prosody too flat;
- emotional intent missing;
- emotion present but exaggerated;
- rhythm/pause mismatch;
- emphasis misplaced;
- voice quality/character mismatch;
- pronunciation/articulation issue;
- audio post-processing or recording artifact;
- insufficient evidence.

### 6. Make the correction plan minimal and testable

Change one or two variables per iteration. Preserve the words, speaker identity and other successful qualities unless the user asks otherwise.

Use this order:
1. Clarify the intended acting beat per sentence.
2. Adjust phrase-level intonation and stress.
3. Adjust pause placement and timing.
4. Adjust intensity dynamics and projection.
5. Adjust speaking rate.
6. Adjust voice texture/resonance only when the engine supports it.
7. Adjust pitch/register last; do not use a global pitch shift as a substitute for acting.

Write engine-neutral directions first. Then translate them into the actual TTS engine's supported parameters, SSML or inline syntax. Do not invent unsupported parameters. If the engine exposes only a global style prompt, use concise consistent directions and split the text into smaller emotional units only when this does not damage continuity.

Use `references/tts-correction-playbook.md` for templates and mappings. For optional local SER models and dataset calibration, read `references/models-and-datasets.md`. When using an LLM/audio model as a judge, follow `references/local-judge-protocol.md` to prevent transcript sentiment from biasing the acoustic assessment.

### 7. Compare candidate takes fairly

For A/B/C comparisons:
- use the same text, language, intended character, emotion and approximate context;
- use the same output sample rate and format;
- loudness-match copies for listening comparison, while retaining original loudness metrics;
- compare equivalent sentence boundaries and remove leading/trailing silence consistently;
- hide filenames/model names during subjective ranking when practical;
- score each dimension independently; do not reduce the result to one opaque score;
- prefer pairwise judgments (“A is more emotionally legible than B”) over pretending a decimal score is objective.

Use a reference take from the same intended speaker/character whenever possible. If no reference exists, say that voice identity and delivery fit are judged against the written brief only.

### 8. Return an actionable report

Use the report structure in `references/analysis-rubric.md`. Every issue must include:
- timestamp or segment;
- observed evidence;
- why it harms the target performance;
- a minimal suggested adjustment;
- expected trade-off or risk;
- confidence.

End with a copy-ready TTS/voice-actor direction for the next take. If there is not enough evidence to prescribe a change, say what additional clip or reference would resolve it.

## Safe interpretation boundaries

### Voice presentation, not personal identity

When specifically requested, describe only **perceived vocal presentation** such as “masculine-coded timbre”, “feminine-coded timbre”, “androgynous presentation”, “youthful-sounding” or “mature-sounding”. These are perceptual descriptions of the recording, not claims about the speaker's sex, gender identity, exact age or identity. Use low confidence where cues conflict. Do not infer a person's identity from voice.

For a childlike/boyish/girlish voice, describe audible stylistic qualities (e.g. light, youthful-sounding, high-register, bright resonance) rather than asserting that the speaker is biologically a boy or girl. Do not estimate an exact age.

### Health and suffering

Do not diagnose illness, disability, mental health, pain, intoxication or a medical condition from a voice. You may report directly audible features such as hoarseness, weak projection, strained phonation, breathiness, crying, trembling or apparent breathlessness. Phrase these as “audible signs consistent with…” and mention plausible non-medical confounds (acting, fatigue, microphone, room, compression, allergies/cold, language and speaking style). Recommend professional assessment only when the user asks for health guidance or the recording raises a clear concern; never infer a diagnosis.

### Emotion

Do not state an inner emotional state as fact. Say “the delivery sounds sad/angry/hesitant” rather than “the person is sad/angry/afraid”. Do not treat lexical sentiment as proof of vocal emotion.

## Resource and privacy rules

- Prefer the bundled Python script for objective DSP, using the machine's local environment.
- Do not run installation commands or download model weights without user approval.
- Optional ML-based emotion recognition must be clearly labeled with model name, language/training limitations, license and confidence. Do not use an English-only classifier as a ground-truth judge of Portuguese audio. For PT-BR, prefer relevant resources such as CORAA-SER, VERBO, emoUERJ and EMOVOX-BR for calibration, respecting each dataset’s label scope and license. Read `references/models-and-datasets.md` before recommending or installing a model.
- Never use a model's demographic guess as a verified speaker attribute. Apply the sound-only / intent-congruence two-pass protocol from `references/local-judge-protocol.md`; do not expose transcript or target emotion in the first audio-only evaluation.
- Do not expose unrelated local file paths or audio contents in reports.
