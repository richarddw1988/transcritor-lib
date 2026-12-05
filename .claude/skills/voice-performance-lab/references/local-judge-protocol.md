# Local Audio Judge Protocol — Avoid Semantic Bias

Use this protocol whenever an LLM/audio model is used to judge voice performance. It is especially important when the transcript itself contains an emotional word (for example, a line saying “I am happy” delivered in a flat voice).

## Two-pass blind evaluation

### Pass A — sound only

Give the evaluator only the audio segment. Do not provide the transcript, scene, character, intended emotion, file name, candidate number or synthesis prompt.

Ask it to report:
- whether speech is present and intelligible;
- perceived delivery (conversational, read, whispered, projected, shouted, crying, breathless, restrained, etc.);
- emotion communicated by the **sound**, with alternatives if ambiguous;
- arousal/energy and valence as separate dimensions;
- pitch contour, intensity dynamics, rhythm, pauses and emphasis;
- voice texture and audible strain cues;
- timestamps and specific acoustic/perceptual evidence;
- confidence and what cannot be determined.

Required constraint: “Do not infer emotion from the words. If you cannot distinguish the emotion from the audio alone, say unclear/neutral.”

### Pass B — intent congruence

Only after Pass A is saved, reveal:
- transcript;
- scene/context in one or two sentences;
- intended emotion and intensity;
- character / voice profile;
- any relevant reference take.

Ask whether the actual sound communicates the intended beat. Require a mismatch explanation: e.g. “expected grief, audible delivery is neutral/steady; no breath interruption, reduced intensity or grief-shaped phrase ending is perceptible.”

### Pass C — controlled correction

Ask for the smallest set of changes that could address the mismatch. Keep text and base voice fixed. Request:
- phrase-level contour and emphasis;
- pause locations and approximate timing;
- energy/dynamics changes;
- pace changes;
- optional texture/register changes only when relevant and supported by the engine.

Do not ask the model to produce a generic “more emotional” instruction. Force it to say what should change in the sound and where.

## A/B candidate judging

- Replace file names with randomized IDs.
- Keep text, voice identity, playback loudness and sentence boundaries matched.
- Ask which candidate communicates the requested emotion more clearly and which sounds more natural.
- Score the two questions separately; a louder or more exaggerated take is not automatically better.
- Include “neither” and “cannot tell” as valid outcomes.
- Repeat pairwise comparisons if possible; do not trust one model's single absolute score.

## Example evaluator prompt

```text
You are evaluating vocal performance, not text sentiment.

Listen to the supplied audio only. Do not guess the speaker's identity, exact age, sex, gender or health. Do not use words or presumed scene context to infer emotion. Describe only what the sound communicates.

Return:
1. Delivery style.
2. Emotion communicated (or unclear), with confidence.
3. Energy/arousal and valence separately.
4. Pitch movement, loudness dynamics, pace, pauses, emphasis and voice texture.
5. Whether the voice sounds like natural conversation, acted dialogue or reading.
6. Any audible signs of vocal effort, strain, crying or breathlessness, without diagnosing their cause.
7. Timestamps and evidence for each judgment.

If the evidence is weak or the audio does not allow a conclusion, say so. Do not reward the recording for merely containing emotional words.
```

## Calibration rule

A local LLM's label is not ground truth. Before using it as an automated judge, compare its decisions against a small human-annotated set containing neutral and emotionally varied speech in the target language, including the actual TTS voices. Track disagreements and error types. If it keeps matching transcript sentiment rather than vocal delivery, remove it from the judge role and retain it only as a descriptive assistant.


## Optional local Qwen2.5-Omni listener

If Qwen2.5-Omni is already available locally, it can be used as a second-opinion audio listener through an integration that really passes the waveform/audio payload to the model. The official Qwen implementation documents local audio input through its Transformers processor and `qwen_omni_utils`; this is not the same as sending only a Whisper transcript. Verify the current serving layer before assuming an Ollama-compatible endpoint accepts audio.

Suggested sequence:

1. Pass only the audio segment and the sound-only prompt above. Do not provide expected emotion or transcript.
2. Save its response.
3. Run the bundled Praat/Parselmouth analysis.
4. Only then reveal the transcript, scene and target emotion for the congruence pass.
5. Compare Qwen's description with acoustic measurements and, for calibration, human judgments.

Do not use Qwen2.5-Omni as the sole judge or let it self-score its own generated audio. If it repeatedly derives emotion from words, asks for more semantic context, or fails to describe audible changes in pitch, loudness, pace and pauses, remove it from the scoring path. Keep it as a descriptive assistant only.

Official implementation references:
- https://github.com/QwenLM/Qwen2.5-Omni
- https://huggingface.co/Qwen/Qwen2.5-Omni-7B
