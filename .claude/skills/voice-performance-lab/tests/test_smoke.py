"""Minimal offline smoke test; run: python tests/test_smoke.py"""
from __future__ import annotations
import json
import subprocess
import sys
import tempfile
from pathlib import Path
import numpy as np
import soundfile as sf

ROOT = Path(__file__).resolve().parents[1]
SCRIPT = ROOT / "scripts" / "analyze_voice.py"

with tempfile.TemporaryDirectory() as temp:
    temp_path = Path(temp)
    sr = 22050
    t = np.arange(int(sr * 4), dtype=np.float64) / sr
    f0 = np.where(t < 1.3, 130.0, np.where(t < 2.6, 180.0, 145.0))
    phase = 2 * np.pi * np.cumsum(f0) / sr
    envelope = np.where(t < 1.3, 0.12, np.where(t < 2.6, 0.20, 0.10))
    audio = envelope * (np.sin(phase) + 0.25 * np.sin(2 * phase))
    audio[(t > 1.25) & (t < 1.35)] = 0
    sample = temp_path / "synthetic.wav"
    report = temp_path / "report.json"
    plot = temp_path / "report.png"
    sf.write(sample, audio, sr)
    proc = subprocess.run([sys.executable, str(SCRIPT), str(sample), "--output", str(report), "--plot", str(plot)], capture_output=True, text=True)
    assert proc.returncode == 0, proc.stderr
    data = json.loads(report.read_text(encoding="utf-8"))
    assert data["source"]["duration_sec"] == 4.0
    assert 130 <= data["prosody"]["f0_hz"]["median"] <= 180
    assert data["voice_quality"]["hnr_db_mean"] is not None
    assert len(data["segments"]) == 2
    assert plot.exists()
print("PASS: acoustic analyzer smoke test")
