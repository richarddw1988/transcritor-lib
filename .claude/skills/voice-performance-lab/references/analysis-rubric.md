# Analysis Rubric — Voice Performance Lab

## Report structure

### 1. Executive finding
One or two sentences describing the strongest issue. Example: “The voice is intelligible but emotionally under-acted: pitch movement and intensity remain unusually similar between statements and questions, while phrase endings have almost no intent-specific contour.”

### 2. Evidence quality
Record:
- file and selected time range;
- language and accent only when actually known or reliably heard;
- whether the analyst had direct audio perception or only acoustic plots/transcript;
- recording quality (noise, compression, clipping, reverb, channel imbalance);
- whether a same-speaker reference exists;
- confidence: high / medium / low.

### 3. Perceived voice profile
Describe only audible/perceptual presentation:
- perceived presentation: masculine-coded / feminine-coded / androgynous / unclear (only if requested);
- age-like vocal impression: youthful-sounding / adult-sounding / mature-sounding / unclear (never exact age);
- register: low / mid / high, supported by measured F0 and listening;
- texture: smooth, airy, breathy, rough, raspy, pressed, hoarse-sounding, nasal, bright, dark, resonant, thin, full;
- articulation: crisp, soft, clipped, slurred-sounding, over-enunciated, reduced;
- projection: intimate, conversational, projected, weak, forceful;
- stability: steady, trembling, breaking, wavering.

Avoid piling up adjectives. Pick the 2–4 descriptors that distinguish the voice.

### 4. Acoustic measurements

| Metric | What it describes | What it does not prove |
|---|---|---|
| F0 median / p10 / p90 | Vocal-fold vibration frequency in voiced frames | Sex, gender, exact age, emotion or identity |
| F0 span in semitones | Pitch movement range | Expressiveness by itself; a large range may be theatrical or unstable |
| F0 standard deviation in semitones | Pitch variability | Whether the contour is appropriate to the words |
| Voiced-frame ratio | Share of frames with estimated periodic voicing | Health or vocal quality by itself |
| Intensity range / standard deviation | Variation in measured intensity | Perceived loudness without considering microphone gain and distance |
| Jitter | Cycle-to-cycle period perturbation estimate | Diagnosis; highly sensitive to recording quality and tracking settings |
| Shimmer | Cycle-to-cycle amplitude perturbation estimate | Diagnosis; requires suitable voiced material and clean recording |
| HNR | Harmonic-to-noise relationship estimate | A specific disease or a definitive “healthy/unhealthy” voice |
| Spectral centroid / rolloff | Broad spectral brightness distribution | Timbre identity; vowels, consonants and EQ strongly affect it |
| Spectral flatness | Noise-like versus tonal spectral balance | Whether someone is sick, tired or emotional |
| Zero-crossing rate | Rapid sign changes in waveform | A direct measure of roughness or emotional intensity |

Use the same language, microphone, distance, gain, room and processing for comparisons whenever possible. Do not compare raw absolute intensity across unrelated recordings.

### 5. Segment-level delivery and emotion timeline

Use a table like this:

| Time | Audible delivery | Emotion communicated | Energy | Main defect | Confidence |
|---|---|---|---|---|---|
| 00:00–00:03 | even, no stress, short pauses | neutral / unclear | low | flat emphasis | medium |
| 00:03–00:06 | pitch rises, intensity increases | curiosity / surprise | medium-high | none obvious | medium |

If the system cannot directly listen, populate only measurable fields and label auditory judgments “not evaluated”.

### 6. Naturalness / expression scorecard

Score each dimension separately, with evidence. This is a repeatable QA rubric, not a validated psychological scale.

| Score | Meaning |
|---:|---|
| 0 | Absent or clearly defective |
| 1 | Weak; noticeable issue |
| 2 | Mixed; works in places, inconsistent elsewhere |
| 3 | Good; generally appropriate with small issues |
| 4 | Strong; convincing and well controlled |

Score:
- emotional legibility;
- phrase-level intonation;
- meaningful emphasis;
- timing and pauses;
- intensity dynamics;
- vocal texture consistency / suitability;
- pronunciation and articulation;
- naturalness (not merely “clean audio”);
- character / scene fit;
- continuity between takes.

Never average these automatically into one headline score. For a TTS benchmark, show the dimension-level profile and explain the two most important weaknesses.

### 7. Flatness diagnosis

A monotone/robotic label must be supported by more than low pitch variance. Look for at least two independent signals:
- small F0 movement **and** repeated phrase endings;
- flat intensity **and** absent word stress;
- uniform syllable timing **and** missing thought-group pauses;
- identical vocal texture across emotionally different lines;
- repetitive cadence across multiple takes.

Check for confounds before blaming the model:
- text normalized without punctuation or paragraph boundaries;
- one long synthesis chunk instead of phrase/scene chunks;
- default neutral voice/style setting;
- style instructions conflict with each other;
- too many emotional directions in one prompt;
- aggressive loudness normalization or compression;
- pitch/time processing after synthesis;
- poor source audio, noise reduction artifacts or codec damage.

### 8. Correction plan

For every issue write:

- **Observed:** exactly what happens and when.
- **Evidence:** measurable feature, listened cue or comparison.
- **Impact:** why the listener perceives the line as flat, unnatural or mismatched.
- **Change:** one or two controls to test.
- **Keep fixed:** what should not change (identity, pronunciation, words, accent, etc.).
- **Expected trade-off:** what could become worse if overdone.
- **Confidence:** high / medium / low.

### 9. Retest

Render at least two candidates with only one or two changes between them. Compare against the original and, if available, a reference performance. Record which change helped and which should be reverted.
