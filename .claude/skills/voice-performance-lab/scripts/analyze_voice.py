#!/usr/bin/env python3
"""Local acoustic feature report for speech / TTS evaluation.

This script measures signal properties; it does not identify a speaker or diagnose
emotion, age, sex, gender, illness, or psychological state.
"""
from __future__ import annotations

import argparse
import io
import json
import math
import shutil
import subprocess
import sys
from pathlib import Path
from typing import Any

import numpy as np

try:
    import soundfile as sf
except ImportError as exc:  # pragma: no cover - friendly runtime error
    raise SystemExit("Missing dependency: soundfile. Install requirements.txt") from exc

try:
    import parselmouth
    from parselmouth.praat import call as praat_call
except ImportError as exc:  # pragma: no cover
    raise SystemExit("Missing dependency: praat-parselmouth. Install requirements.txt") from exc


EPS = 1e-12


def parse_time(value: str | None) -> float | None:
    if value is None:
        return None
    value = value.strip()
    if not value:
        return None
    if ":" in value:
        parts = value.split(":")
        if len(parts) not in (2, 3):
            raise argparse.ArgumentTypeError(f"Invalid time: {value}")
        try:
            nums = [float(p) for p in parts]
        except ValueError as exc:
            raise argparse.ArgumentTypeError(f"Invalid time: {value}") from exc
        if len(nums) == 2:
            return nums[0] * 60 + nums[1]
        return nums[0] * 3600 + nums[1] * 60 + nums[2]
    try:
        return float(value)
    except ValueError as exc:
        raise argparse.ArgumentTypeError(f"Invalid time: {value}") from exc


def decode_audio(path: Path, start: float | None, end: float | None, allow_long: bool = False) -> tuple[np.ndarray, int, int]:
    """Return mono float32 samples, sample rate, original channel count."""
    if not path.exists() or not path.is_file():
        raise FileNotFoundError(f"Audio file not found: {path}")

    # SoundFile supports WAV/FLAC/OGG and some other formats. Seek before reading
    # so selecting a short passage from a large WAV does not load the whole file.
    try:
        with sf.SoundFile(str(path)) as f:
            sr = int(f.samplerate)
            channels = int(f.channels)
            total_frames = len(f)
            total_duration = total_frames / sr
            start_frame = int(max(0.0, start or 0.0) * sr)
            end_frame = int(end * sr) if end is not None else total_frames
            requested_duration = max(0.0, min(end_frame, total_frames) - start_frame) / sr
            if requested_duration > 300 and not allow_long:
                raise ValueError(
                    f"Selected passage is {requested_duration:.1f}s (> 5 min). Select a shorter passage with --start/--end, "
                    "or explicitly pass --full to analyze the complete recording."
                )
            if start_frame >= total_frames:
                raise ValueError("--start is beyond the end of the recording")
            if end_frame <= start_frame:
                raise ValueError("--end must be greater than --start")
            end_frame = min(end_frame, total_frames)
            f.seek(start_frame)
            raw = f.read(end_frame - start_frame, dtype="float32", always_2d=True)
    except (RuntimeError, sf.LibsndfileError):
        # FFmpeg fallback handles MP3/M4A/MP4/WEBM and other compressed formats.
        ffmpeg = shutil.which("ffmpeg")
        if not ffmpeg:
            raise RuntimeError(
                f"SoundFile could not decode {path.suffix}. Install FFmpeg and add it to PATH, "
                "or convert the selected passage to WAV."
            )
        if not allow_long:
            ffprobe = shutil.which("ffprobe")
            if ffprobe:
                probe = subprocess.run(
                    [ffprobe, "-v", "error", "-show_entries", "format=duration", "-of", "default=noprint_wrappers=1:nokey=1", str(path)],
                    capture_output=True, text=True, check=False,
                )
                try:
                    probed_duration = float(probe.stdout.strip())
                except ValueError:
                    probed_duration = 0.0
                selected_duration = max(0.0, min(end, probed_duration) - (start or 0.0)) if end is not None else max(0.0, probed_duration - (start or 0.0))
                if selected_duration > 300:
                    raise ValueError(
                        f"Selected passage is {selected_duration:.1f}s (> 5 min). Select a shorter passage with --start/--end, "
                        "or explicitly pass --full to analyze the complete recording."
                    )
        cmd = [ffmpeg, "-nostdin", "-v", "error"]
        if start is not None:
            cmd += ["-ss", str(start)]
        cmd += ["-i", str(path), "-map", "0:a:0", "-vn"]
        if end is not None:
            duration = end - (start or 0.0)
            cmd += ["-t", str(duration)]
        cmd += ["-ac", "1", "-ar", "22050", "-f", "wav", "pipe:1"]
        proc = subprocess.run(cmd, capture_output=True, check=False)
        if proc.returncode != 0:
            message = proc.stderr.decode("utf-8", errors="replace")[-1500:]
            raise RuntimeError(f"FFmpeg decoding failed: {message}")
        raw, sr = sf.read(io.BytesIO(proc.stdout), dtype="float32", always_2d=True)
        channels = 1

    if raw.size == 0:
        raise ValueError("Selected audio segment is empty")
    mono = np.mean(raw, axis=1, dtype=np.float64).astype(np.float32)
    mono = mono - float(np.mean(mono))  # remove DC offset; do not peak-normalize
    return mono, int(sr), channels


def finite_stats(values: np.ndarray) -> dict[str, float | None]:
    arr = np.asarray(values, dtype=np.float64)
    arr = arr[np.isfinite(arr)]
    if arr.size == 0:
        return {"mean": None, "median": None, "min": None, "max": None, "std": None, "p10": None, "p90": None}
    return {
        "mean": float(np.mean(arr)),
        "median": float(np.median(arr)),
        "min": float(np.min(arr)),
        "max": float(np.max(arr)),
        "std": float(np.std(arr)),
        "p10": float(np.percentile(arr, 10)),
        "p90": float(np.percentile(arr, 90)),
    }


def frame_rms_db(audio: np.ndarray, sr: int, frame_s: float = 0.025, hop_s: float = 0.010) -> tuple[np.ndarray, np.ndarray]:
    frame = max(1, int(frame_s * sr))
    hop = max(1, int(hop_s * sr))
    if len(audio) < frame:
        padded = np.pad(audio, (0, frame - len(audio)))
        frames = padded.reshape(1, -1)
    else:
        shape = (1 + (len(audio) - frame) // hop, frame)
        strides = (audio.strides[0] * hop, audio.strides[0])
        frames = np.lib.stride_tricks.as_strided(audio, shape=shape, strides=strides)
    rms = np.sqrt(np.mean(np.square(frames, dtype=np.float64), axis=1))
    db = 20.0 * np.log10(rms + EPS)
    times = (np.arange(len(db)) * hop + frame / 2) / sr
    return times, db


def activity_regions(times: np.ndarray, db: np.ndarray, total_duration: float, time_offset: float = 0.0) -> tuple[list[dict[str, float]], float, float]:
    if len(db) == 0:
        return [], 0.0, -60.0
    p95 = float(np.percentile(db, 95))
    threshold = max(-55.0, p95 - 28.0)
    active = db > threshold
    if not np.any(active):
        return [], 0.0, threshold
    indices = np.flatnonzero(active)
    groups: list[list[int]] = [[int(indices[0])]]
    # Merge short gaps (<= 150 ms); this is an energy heuristic, not a VAD.
    for idx in indices[1:]:
        idx = int(idx)
        if idx - groups[-1][-1] <= 16:
            groups[-1].append(idx)
        else:
            groups.append([idx])
    hop = float(np.median(np.diff(times))) if len(times) > 1 else 0.01
    regions: list[dict[str, float]] = []
    active_seconds = 0.0
    for group in groups:
        start = max(0.0, float(times[group[0]] - 0.0125))
        end = min(total_duration, float(times[group[-1]] + 0.0125))
        if end > start:
            regions.append({"start_sec": round(time_offset + start, 3), "end_sec": round(time_offset + end, 3), "duration_sec": round(end-start, 3)})
            active_seconds += end - start
    return regions, min(1.0, active_seconds / max(total_duration, EPS)), threshold


def spectral_features(audio: np.ndarray, sr: int) -> dict[str, float | None]:
    """Coarse spectral descriptors; interpret as recording/phonetic cues, not identity."""
    frame = max(256, int(0.032 * sr))
    hop = max(1, int(0.080 * sr))  # sparse frames for speed on long clips
    if len(audio) < frame:
        return {"centroid_hz_median": None, "rolloff85_hz_median": None, "flatness_median": None, "zero_crossing_rate_median": None}
    shape = (1 + (len(audio) - frame) // hop, frame)
    strides = (audio.strides[0] * hop, audio.strides[0])
    frames = np.lib.stride_tricks.as_strided(audio, shape=shape, strides=strides).astype(np.float32, copy=False)
    window = np.hanning(frame).astype(np.float32)
    mag = np.abs(np.fft.rfft(frames * window[None, :], axis=1)) + EPS
    freqs = np.fft.rfftfreq(frame, 1.0 / sr)
    power = mag * mag
    totals = np.sum(power, axis=1) + EPS
    centroid = np.sum(mag * freqs[None, :], axis=1) / (np.sum(mag, axis=1) + EPS)
    cumulative = np.cumsum(power, axis=1)
    rolloff_idx = np.argmax(cumulative >= 0.85 * totals[:, None], axis=1)
    rolloff = freqs[rolloff_idx]
    flatness = np.exp(np.mean(np.log(mag), axis=1)) / (np.mean(mag, axis=1) + EPS)
    signs = np.signbit(frames)
    zcr = np.mean(signs[:, 1:] != signs[:, :-1], axis=1)
    return {
        "centroid_hz_median": float(np.median(centroid)),
        "rolloff85_hz_median": float(np.median(rolloff)),
        "flatness_median": float(np.median(flatness)),
        "zero_crossing_rate_median": float(np.median(zcr)),
    }


def praat_voice_quality(sound: "parselmouth.Sound", pitch_floor: float, pitch_ceiling: float) -> dict[str, Any]:
    result: dict[str, Any] = {"jitter_local": None, "shimmer_local": None, "hnr_db_mean": None, "notes": []}
    try:
        pp = praat_call(sound, "To PointProcess (periodic, cc)", pitch_floor, pitch_ceiling)
        result["jitter_local"] = float(praat_call(pp, "Get jitter (local)", 0, 0, 0.0001, 0.02, 1.3))
        result["shimmer_local"] = float(praat_call([sound, pp], "Get shimmer (local)", 0, 0, 0.0001, 0.02, 1.3, 1.6))
    except Exception as exc:  # short/noisy/unvoiced clips often cannot support these estimates
        result["notes"].append(f"Jitter/shimmer unavailable: {type(exc).__name__}")
    try:
        harmonicity = sound.to_harmonicity_cc(0.01, pitch_floor, 0.1, 1.0)
        values = np.asarray(harmonicity.values, dtype=np.float64).ravel()
        values = values[np.isfinite(values)]
        values = values[values > -100]
        result["hnr_db_mean"] = float(np.mean(values)) if values.size else None
    except Exception as exc:
        result["notes"].append(f"HNR unavailable: {type(exc).__name__}")
    result["notes"].append("Jitter/shimmer are sensitive to noise, pitch settings and phonation; they are not stand-alone health tests.")
    return result


def segment_metrics(
    pitch_times: np.ndarray,
    pitch_values: np.ndarray,
    intensity_times: np.ndarray,
    intensity_values: np.ndarray,
    segment_seconds: float,
    duration: float,
    time_offset: float = 0.0,
) -> list[dict[str, Any]]:
    segments = []
    start = 0.0
    while start < duration:
        end = min(duration, start + segment_seconds)
        mask = (pitch_times >= start) & (pitch_times < end) & (pitch_values > 0)
        f0 = pitch_values[mask]
        imask = (intensity_times >= start) & (intensity_times < end) & np.isfinite(intensity_values)
        inten = intensity_values[imask]
        if f0.size:
            p10, p50, p90 = np.percentile(f0, [10, 50, 90])
            semitone_span = 12.0 * math.log2(max(float(p90), EPS) / max(float(p10), EPS)) if p10 > 0 else None
            pitch_row = {
                "f0_median_hz": round(float(p50), 2),
                "f0_p10_hz": round(float(p10), 2),
                "f0_p90_hz": round(float(p90), 2),
                "f0_span_p10_p90_semitones": round(float(semitone_span), 2) if semitone_span is not None else None,
            }
        else:
            pitch_row = {"f0_median_hz": None, "f0_p10_hz": None, "f0_p90_hz": None, "f0_span_p10_p90_semitones": None}
        segments.append({
            "start_sec": round(time_offset + start, 3),
            "end_sec": round(time_offset + end, 3),
            "voiced_frames": int(f0.size),
            **pitch_row,
            "intensity_mean_db": round(float(np.mean(inten)), 2) if inten.size else None,
            "intensity_std_db": round(float(np.std(inten)), 2) if inten.size else None,
        })
        start = end
    return segments


def make_plot(audio: np.ndarray, sr: int, pitch_times: np.ndarray, pitch_values: np.ndarray,
              intensity_times: np.ndarray, intensity_values: np.ndarray, out_path: Path) -> None:
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        print("matplotlib not installed; skipping plot", file=sys.stderr)
        return
    duration = len(audio) / sr
    # Downsample waveform for a compact plot.
    max_points = 100_000
    stride = max(1, math.ceil(len(audio) / max_points))
    t = np.arange(0, len(audio), stride) / sr
    fig, axes = plt.subplots(3, 1, figsize=(13, 8), sharex=True)
    axes[0].plot(t, audio[::stride], linewidth=0.45)
    axes[0].set_ylabel("Amplitude")
    axes[0].set_title("Voice Performance Lab — acoustic overview")
    axes[1].plot(pitch_times, np.where(pitch_values > 0, pitch_values, np.nan), linewidth=0.8)
    axes[1].set_ylabel("F0 (Hz)")
    axes[2].plot(intensity_times, intensity_values, linewidth=0.8)
    axes[2].set_ylabel("Intensity (dB)")
    axes[2].set_xlabel("Time (s)")
    for ax in axes:
        ax.grid(True, alpha=0.25)
        ax.set_xlim(0, duration)
    fig.tight_layout()
    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=140)
    plt.close(fig)


def analyze(args: argparse.Namespace) -> dict[str, Any]:
    path = Path(args.audio).expanduser().resolve()
    if args.start is not None and args.start < 0:
        raise ValueError("--start cannot be negative")
    if args.end is not None and args.end <= (args.start or 0):
        raise ValueError("--end must be greater than --start")

    audio, sr, original_channels = decode_audio(path, args.start, args.end, allow_long=args.full)
    duration = len(audio) / sr
    if duration > 300 and not args.full:
        raise ValueError(
            f"Selected passage is {duration:.1f}s (> 5 min). Select a focused passage with --start/--end, "
            "or explicitly pass --full to analyze the complete recording."
        )
    if duration < 0.45:
        raise ValueError("The selected audio is too short for a reliable prosody report (minimum 0.45 s)")

    sound = parselmouth.Sound(audio.astype(np.float64), sampling_frequency=sr)
    pitch = sound.to_pitch_ac(
        time_step=0.01,
        pitch_floor=float(args.pitch_floor),
        pitch_ceiling=float(args.pitch_ceiling),
        voicing_threshold=0.45,
    )
    pitch_values = np.asarray(pitch.selected_array["frequency"], dtype=np.float64)
    pitch_times = np.asarray(pitch.xs(), dtype=np.float64)
    voiced = pitch_values > 0
    f0 = pitch_values[voiced]
    intensity = sound.to_intensity(minimum_pitch=float(args.pitch_floor), time_step=0.01, subtract_mean=False)
    intensity_values = np.asarray(intensity.values[0], dtype=np.float64)
    intensity_times = np.asarray(intensity.xs(), dtype=np.float64)
    valid_intensity = intensity_values[np.isfinite(intensity_values)]

    f0_stats = finite_stats(f0)
    if f0.size:
        log_f0 = np.log2(f0)
        f0_stats["std_semitones"] = float(np.std(log_f0) * 12.0)
        f0_stats["p10_p90_span_semitones"] = float(12.0 * np.log2(np.percentile(f0, 90) / np.percentile(f0, 10))) if np.percentile(f0, 10) > 0 else None
        f0_stats["coefficient_of_variation"] = float(np.std(f0) / np.mean(f0)) if np.mean(f0) > 0 else None
    else:
        f0_stats["std_semitones"] = None
        f0_stats["p10_p90_span_semitones"] = None
        f0_stats["coefficient_of_variation"] = None

    rms_times, rms_db = frame_rms_db(audio, sr)
    regions, activity_ratio, activity_threshold = activity_regions(rms_times, rms_db, duration, float(args.start or 0.0))
    peak = float(np.max(np.abs(audio)))
    clipping_count = int(np.count_nonzero(np.abs(audio) >= 0.999))
    clipping_pct = 100.0 * clipping_count / max(1, len(audio))
    rms = float(np.sqrt(np.mean(np.square(audio, dtype=np.float64))))
    rms_dbfs = 20.0 * math.log10(rms + EPS)
    peak_dbfs = 20.0 * math.log10(peak + EPS)

    segment_rows = segment_metrics(pitch_times, pitch_values, intensity_times, intensity_values, float(args.segment_seconds), duration, float(args.start or 0.0))
    report = {
        "schema_version": "1.0",
        "tool": "voice-performance-lab/analyze_voice.py",
        "source": {
            "file_name": path.name,
            "selected_start_sec": float(args.start or 0.0),
            "selected_end_sec": round(float((args.start or 0.0) + duration), 3),
            "duration_sec": round(duration, 3),
            "sample_rate_hz": sr,
            "original_channels": original_channels,
            "analysis_channels": 1,
        },
        "signal_quality": {
            "peak_dbfs": round(peak_dbfs, 2),
            "rms_dbfs": round(rms_dbfs, 2),
            "clipped_sample_percent": round(clipping_pct, 5),
            "possible_energy_activity_ratio": round(activity_ratio, 4),
            "energy_activity_threshold_dbfs": round(activity_threshold, 2),
            "possible_energy_activity_regions": regions,
            "warning": "Activity regions are amplitude-based heuristics, not verified speech/VAD segments.",
            "timebase": "absolute time in original source file",
        },
        "prosody": {
            "f0_hz": f0_stats,
            "voiced_frame_ratio": round(float(np.mean(voiced)), 4) if voiced.size else 0.0,
            "intensity_db": finite_stats(valid_intensity),
        },
        "voice_quality": praat_voice_quality(sound, float(args.pitch_floor), float(args.pitch_ceiling)),
        "spectral_descriptors": spectral_features(audio, sr),
        "segments": segment_rows,
        "segment_timebase": "absolute time in original source file",
        "interpretation_limits": [
            "These are acoustic measurements, not a determination of emotion, identity, sex, gender or age.",
            "Pitch and spectral descriptors vary with phonemes, language, accent, style, age, physiology, recording chain and microphone.",
            "Jitter, shimmer and HNR can be distorted by noise, compression, reverberation and unsuitable pitch settings; they are not medical diagnoses.",
            "Use within-speaker, same-language, same-recording-chain comparisons before making claims about expressiveness.",
        ],
    }

    if args.plot:
        plot_path = Path(args.plot).expanduser().resolve()
        make_plot(audio, sr, pitch_times, pitch_values, intensity_times, intensity_values, plot_path)
        report["plot"] = str(plot_path)
    return report


def main() -> int:
    parser = argparse.ArgumentParser(description="Local acoustic report for speech and TTS evaluation")
    parser.add_argument("audio", help="Path to an audio or video file")
    parser.add_argument("--start", type=parse_time, default=None, help="Segment start in seconds or HH:MM:SS")
    parser.add_argument("--end", type=parse_time, default=None, help="Segment end in seconds or HH:MM:SS")
    parser.add_argument("--output", default="voice-analysis.json", help="JSON report path")
    parser.add_argument("--plot", default=None, help="Optional waveform/F0/intensity PNG path")
    parser.add_argument("--segment-seconds", type=float, default=2.5, help="Per-segment prosody window (default: 2.5s)")
    parser.add_argument("--pitch-floor", type=float, default=70.0, help="Praat pitch floor in Hz; adjust for the voice")
    parser.add_argument("--pitch-ceiling", type=float, default=500.0, help="Praat pitch ceiling in Hz; can raise for high/childlike voices")
    parser.add_argument("--full", action="store_true", help="Explicitly allow analysis of recordings longer than five minutes")
    args = parser.parse_args()
    if args.segment_seconds <= 0:
        parser.error("--segment-seconds must be positive")
    if args.pitch_floor <= 0 or args.pitch_ceiling <= args.pitch_floor:
        parser.error("Pitch bounds must be positive and ceiling must exceed floor")
    try:
        report = analyze(args)
        output_path = Path(args.output).expanduser().resolve()
        output_path.parent.mkdir(parents=True, exist_ok=True)
        output_path.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        print(json.dumps({"status": "ok", "report": str(output_path), "duration_sec": report["source"]["duration_sec"], "voiced_frame_ratio": report["prosody"]["voiced_frame_ratio"], "plot": report.get("plot")}, ensure_ascii=False))
        return 0
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
