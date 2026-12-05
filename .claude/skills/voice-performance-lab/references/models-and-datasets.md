# Optional emotion-model and dataset guidance

The bundled analyzer is deliberately model-free: it extracts objective acoustic features locally. Add a speech-emotion-recognition (SER) model only when its training data and language match the target use case and it improves held-out human evaluation.

## Candidate models — use as secondary evidence only

### audEERING Wav2Vec2 MSP-Dim

Repository/model card: https://huggingface.co/audeering/wav2vec2-large-robust-12-ft-emotion-msp-dim

- Wav2Vec2-based dimensional emotion model.
- Predicts arousal, dominance and valence, approximately on a 0–1 scale.
- Fine-tuned on MSP-Podcast v1.7, an English speech corpus.
- Model card states research use only and lists `CC-BY-NC-SA-4.0`; do not assume commercial use is allowed.
- Can be run locally with Transformers/PyTorch after downloading model weights.

**Recommendation:** useful for an English research experiment or a second opinion, not a reliable ground-truth evaluator for Brazilian Portuguese. Do not deploy commercially without resolving the model license.

## Dataset caveats

- IEMOCAP, RAVDESS, CREMA-D and TESS are common research benchmarks, but many samples are acted, scripted or language-specific. Strong benchmark accuracy does not guarantee performance on spontaneous dialogue or TTS.
- Children’s speech needs separate evaluation: pitch, articulation and emotional expression vary developmentally, and child-specific annotated corpora are more limited.
- Cross-language transfer is not automatic. Portuguese, Brazilian regional accents, age groups, recording devices and synthetic voices require dedicated validation.

## A practical local calibration corpus

For a project that generates or judges voice performances, build a small consented reference set instead of trusting a generic emotion labeler:

1. Collect 5–10 second clips with the same target language and similar recording chain.
2. Include neutral conversational speech plus the project's actual target beats: joy, sadness, anger, fear, curiosity, tenderness, sarcasm, fatigue-like delivery, whispering and crying performance.
3. Keep the intended text/scene brief separately from the audio. First rate the audio with text hidden; reveal the brief only in the second pass.
4. Have at least two independent listeners annotate emotion communicated, arousal, delivery, naturalness and confidence. Resolve disagreements rather than averaging them blindly.
5. Split train/validation/test by speaker or voice identity, not random clips, to prevent voice leakage.
6. Compare acoustic features and SER model outputs to held-out human ratings. Report per-class precision/recall or correlation, confusion pairs and confidence calibration.
7. Maintain a separate test set of synthetic voices. A model can classify acting speech correctly and still fail on TTS artifacts or stylized character voices.

Never put a person's medical diagnosis, presumed gender identity or exact age into the training labels from voice alone. For vocal texture, label observable audible traits such as “breathy”, “pressed”, “hoarse-sounding” or “trembling”.

## Brazilian Portuguese resources — preferred for PT-BR work

These resources are more relevant to Brazilian Portuguese than English-only SER models. They are not interchangeable because they cover different recording styles and label schemes.

| Resource | Material / labels | Best use | Main limitation |
|---|---|---|---|
| [VERBO](https://github.com/jrtorresneto/VERBO-emotional-speech-dataset) | Acted PT-BR emotional speech; 12 actors and about 1,167 utterances; six basic emotions plus neutral | Initial experiments with acted/dubbed emotion classes | Small actor pool and acted delivery; check the repository's current access and license before use |
| [emoUERJ](https://zenodo.org/records/5427549) | About 377 acted clips; happiness, anger, sadness and neutral | Small controlled baseline | Few speakers and only four classes |
| [CORAA-SER](https://github.com/rmarcacini/ser-coraa-pt-br) | About 50 minutes of spontaneous informal PT-BR; neutral, non-neutral female, non-neutral male | Distinguishing neutral from emotionally/non-neutrally delivered spontaneous speech | Not a fine-grained six-emotion classifier; the non-neutral label is broad |
| [EMOVOX-BR](https://doi.org/10.1590/2317-1782/e20250111pt) | Brazilian actors; six basic emotions plus neutral; 39 perceptually validated audio samples selected from 1,638 recordings | High-quality reference examples and auditory-perceptual calibration | Only 39 final clips, so not enough by itself for a robust deep model |

**Recommended use for this project:** use EMOVOX-BR as a curated perceptual reference where access permits; use VERBO for acted emotion diversity; use CORAA-SER to test spontaneous/non-neutral delivery; and keep a separate, consented set of your actual synthetic voice outputs. Do not mix the labels into one classifier without mapping their schemas first.

## Model direction for a PT-BR evaluator

A practical local development path is:

1. Start with the bundled deterministic features: F0 contours, intensity/loudness, pause structure, speech rate (when transcript timing exists), jitter/shimmer/HNR, spectral measures.
2. Train/evaluate a shallow baseline on prosodic features with speaker-independent splits.
3. Compare with Wav2Vec2/XLS-R embeddings and a small classifier only if the baseline is insufficient and the datasets' terms allow it.
4. Use multi-task outputs where possible: broad emotion/neutrality, valence, arousal, and delivery style. These are separate targets.
5. Evaluate on unseen speakers and synthetic voices separately. Report class-wise F1, confusion matrix, calibration and uncertainty. Do not use random utterance splits that leak the same speaker into train and test.
6. Keep “voice presentation”, age-like vocal style and health/strain cues outside the emotion classifier. They require separate perception tasks and different safety limits.

Do not install or download datasets/models without explicit user approval. Verify data and model licenses before commercial use.
