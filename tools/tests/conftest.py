"""Synthetic ICBHI-style fixtures.

Everything here is generated: tones plus noise, with subject ids in the 9xx range (real ICBHI
subjects are 101-226). No real recordings or clinical labels are copied or invented.
"""

import os
import sys
import zlib

import numpy as np
import pytest
import soundfile as sf

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def write_recording(folder, stem, sr, duration, cycles, clipped=False, annotation=True, extra_rows=()):
    """Write <stem>.wav (noise + tone) and <stem>.txt with the given (start, end, crackles, wheezes) rows."""
    rng = np.random.default_rng(zlib.crc32(stem.encode()))  # stable across runs, unlike hash()
    t = np.arange(int(duration * sr)) / sr
    y = 0.05 * rng.standard_normal(len(t)) + 0.1 * np.sin(2 * np.pi * 300 * t)
    if clipped:
        y = np.sign(np.sin(2 * np.pi * 200 * t))  # full-scale square wave: every sample clipped
    sf.write(os.path.join(folder, stem + ".wav"), y.astype(np.float32), sr, subtype="PCM_16")
    if annotation:
        rows = [f"{s:.3f}\t{e:.3f}\t{c}\t{w}" for s, e, c, w in cycles] + list(extra_rows)
        with open(os.path.join(folder, stem + ".txt"), "w") as f:
            f.write("\n".join(rows) + "\n")


def contiguous(start, n, length, crackles, wheezes):
    return [(start + i * length, start + (i + 1) * length, crackles, wheezes) for i in range(n)]


@pytest.fixture
def synthetic_dataset(tmp_path):
    src = tmp_path / "raw"
    src.mkdir()
    # Anterior left, preferred device: one window per label.
    write_recording(src, "901_1b1_Al_mc_AKGC417L", 8000, 20.0,
                    contiguous(0, 3, 2, 0, 0) + contiguous(6, 3, 2, 1, 0)
                    + contiguous(12, 2, 2, 0, 1) + contiguous(16, 2, 2, 1, 1))
    # Same position from a second subject on another device at 4 kHz (exercises resampling).
    write_recording(src, "902_1b1_Al_sc_Meditron", 4000, 12.0,
                    contiguous(0, 2, 3, 0, 0) + contiguous(6, 2, 3, 1, 0))
    # Posterior right, fully clipped: its window must be excluded and reported.
    write_recording(src, "903_1b1_Pr_sc_AKGC417L", 8000, 8.0, contiguous(0, 4, 2, 1, 0), clipped=True)
    # Valid rows plus malformed ones that must be reported, not guessed.
    write_recording(src, "904_1b1_Ar_sc_AKGC417L", 8000, 10.0, contiguous(0, 3, 2, 0, 0),
                    extra_rows=["7.0\tabc\t0\t0", "8.0\t7.5\t0\t0", "8.0\t9.0\t2\t0", "9.0\t12.0\t0\t0"])
    # Unknown location code and missing annotation.
    write_recording(src, "905_1b1_Xx_sc_AKGC417L", 8000, 6.0, contiguous(0, 2, 3, 0, 0))
    write_recording(src, "906_1b1_Ll_sc_AKGC417L", 8000, 6.0, [], annotation=False)
    return src
