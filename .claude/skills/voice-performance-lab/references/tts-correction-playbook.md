# TTS Correction Playbook

This guide is engine-neutral. Translate directions into controls the selected synthesizer actually supports. Never invent parameter names or assume that an engine obeys SSML or inline stage directions.

## Acting direction template

```text
Voice identity: preserve the same speaker, accent, vocal age impression and timbre.
Scene intention: [what the character wants / feels in this moment].
Emotion: [primary emotion], [subtle secondary emotion], intensity [subtle / medium / strong].
Voice quality: [warm / bright / airy / firm / breathy / restrained / rough], without caricature.
Prosody: [pitch contour and phrase ending]; emphasize [specific words].
Pacing: [slow / conversational / brisk], with natural thought-group timing.
Pauses: [where and why to pause]; do not add pauses mechanically after every sentence.
Dynamics: [intimate / soft / projected / rising / falling], with contrast between clauses.
Articulation: natural [language/accent], clear but not over-enunciated.
Do not: read monotonously, exaggerate every word, change the text, or alter speaker identity.
```

## Voice acting beats by intent

Use the cues as a starting point, not a fixed formula. An actor can express the same emotion with different registers, loudness and timing.

| Intended beat | Prosody/delivery directions | Common failure to avoid |
|---|---|---|
| Calm reassurance | steady but not flat; warm resonance; gentle falling endings; moderate pace; soft emphasis on reassurance words | whispering everything or removing all pitch movement |
| Curiosity | light forward energy; selective rising contour; small pause before the unknown; stress the key question word | making every syllable rise |
| Surprise | brief onset change; clear pitch/energy contrast on the reveal; pause after the event | permanently high pitch or shouting |
| Joy / excitement | livelier pitch contour; brighter tone; quicker but articulated rhythm; varied intensity | same high energy on every line; cartoonish overshoot |
| Sadness / grief | reduced but not absent energy; slower thought groups; softer onset; breath/voice instability only when appropriate; falling or unresolved endings | uniformly low pitch, slow speech and constant whisper |
| Anger / frustration | firmer onset; focused stress; controlled increase in intensity; tighter pauses; sharper articulation | simply raising volume or shouting every line |
| Fear / anxiety | variable breath support; shorter phrases; quicker or interrupted rhythm; hesitant starts; tension shown selectively | fake trembling on every word |
| Tenderness / affection | close/intimate projection; softer consonant attack; warm resonance; relaxed pace; subtle emphasis | excessive breathiness or infantilized speech |
| Sarcasm | contrast between literal words and vocal intent; strategic stress; controlled timing; sometimes exaggerated flatness on one phrase | relying on a sarcastic sentence text while sounding neutral |
| Fatigue-like performance | reduced projection; slower transitions; longer recovery pauses; less stable phrase endings when the scene calls for it | equating fatigue with a medical diagnosis |
| Crying performance | interrupted breath/phonation; uneven phrase lengths; selective vocal breaks; emotional intensity may rise and fall | adding generic sob sounds to every sentence |
| Whisper / secrecy | low projection and breathier delivery; retain articulation and phrase contrast | reducing pitch/volume so much that words become unintelligible |
| Authority / confidence | stable breath support; decisive phrase endings; controlled stress; clear tempo | monotonous “announcer voice” |
| Pain / strain acting | restrained output, short phrases, controlled breaks or effort cues as appropriate to the scene | presenting an acting choice as proof of actual illness or pain |

## Symptom-to-adjustment map for emotionless TTS

| What the listener hears | Likely controllable weakness | First experiment |
|---|---|---|
| Every sentence has the same melody | Missing phrase-level intonation | Add a distinct contour to each clause; specify rising/falling intent only where meaningful |
| Questions sound like statements | No question contour / wrong final stress | Add a modest rise on the information-seeking phrase; avoid raising every question word |
| Important words are not highlighted | No lexical stress | Mark 1–2 key words per sentence; keep other words relaxed |
| It sounds like reading | No thought groups or conversational timing | Break into meaning units; add pauses at changes of thought, not at every punctuation mark |
| Emotion appears only in the wording | Text semantics drive the prompt; delivery unchanged | Instruct how the emotion changes pitch, intensity, pace, breath and phrase endings; evaluate the audio without transcript first |
| Every line sounds equally sad/angry/happy | Global style over-applied | Use segment-level emotion directions and neutral transitions between emotional beats |
| Loudness is constant | Dynamics flattened / compression | Preserve wider micro-dynamics at generation; review post-processing/normalization |
| Voice becomes cartoonish after “more emotion” | Style intensity too high / too many controls changed | Reduce intensity; retain one primary emotion and change only one variable at a time |
| Voice changes identity between segments | Inconsistent prompts, voice seed or style pressure | Lock voice identity, seed/reference and base voice settings; vary acting directions only |
| Breathiness/roughness sounds artificial | Texture control overused or postprocessing artifact | Restore baseline texture; use timing and stress before changing timbre |
| Speech is fast and rushed | Rate too high or pauses omitted | Slow slightly and insert thought-group pauses; do not stretch all audio uniformly if it distorts timbre |
| The sentence is correct but emotionally wrong | Wrong scene intention / beat interpretation | Rewrite the acting intention, not the spoken sentence; render the same words again |

## A/B iteration protocol

1. Keep the exact same text and base voice.
2. Render A: current settings.
3. Render B: change only phrase contour and stress.
4. Compare blinded at matched playback loudness.
5. Keep B only if emotional legibility improves without harming naturalness, intelligibility or character continuity.
6. Then test pauses/timing, followed by dynamics, speed and only lastly texture/register.
7. Save the winning settings with the sample and a short explanation. Do not overwrite the baseline.

## Example direction: neutral script, emotional delivery

Text:

> “Você voltou. Eu achei que nunca mais fosse te ver.”

Direction:

```text
Preserve the exact words and the same speaker identity. First sentence: restrained surprise, a small rise on “voltou” and a short pause after it. Second sentence: relief mixed with sadness; soften the onset, slow slightly, give “nunca mais” the emotional weight, then let the phrase fall gently. Keep the delivery intimate and conversational, not theatrical. Do not make every word breathy or stretch the entire line.
```

## Engine adaptation notes

- If the engine supports SSML `<break>`, `<prosody>`, or `<emphasis>`, use only supported tags and validate the rendered result. SSML support varies by vendor and voice.
- If the engine accepts natural-language instructions, use concise directions with one dominant emotional intention per segment.
- If the engine supports per-chunk style or emotion tags, apply them to semantically coherent sentence/phrase chunks and preserve speaker identity across calls.
- If the engine supports reference audio, provide a reference with the desired acting quality and ensure the user has rights to use it.
- If the engine exposes pitch/rate/style parameters, make small relative changes and compare against the same voice baseline. Do not assume parameter scales are comparable across engines.
- If no expressive controls exist, a different model/voice may be necessary. Post-hoc pitch shifting cannot reliably create convincing acting.
