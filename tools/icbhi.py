"""ICBHI 2017 parsing and the project's canonical label / position mappings.

Single source for everything the tools assume about the dataset. The conventions used here are
the ones documented on the official challenge page and in the dataset's own
`filename_format.txt`:

  file name  = <patient>_<recording index>_<chest location>_<acquisition mode>_<equipment>
  annotation = one row per respiratory cycle: start (s), end (s), crackles (0/1), wheezes (0/1)
"""

import re
from dataclasses import dataclass

LABELS = ("normal", "crackle", "wheeze", "both")

# ICBHI chest-location code -> (canonical position id, human-readable name).
POSITIONS = {
    "Tc": ("trachea", "Trachea"),
    "Al": ("anterior-left", "Anterior chest, left"),
    "Ar": ("anterior-right", "Anterior chest, right"),
    "Pl": ("posterior-left", "Posterior chest, left"),
    "Pr": ("posterior-right", "Posterior chest, right"),
    "Ll": ("lateral-left", "Lateral chest, left"),
    "Lr": ("lateral-right", "Lateral chest, right"),
}
POSITION_IDS = tuple(pid for pid, _ in POSITIONS.values())

ACQUISITION_MODES = ("sc", "mc")
DEVICES = ("AKGC417L", "LittC2SE", "Litt3200", "Meditron")

_NAME_RE = re.compile(r"^(\d+)_([0-9A-Za-z]+)_([A-Za-z]{2})_([a-z]{2})_([A-Za-z0-9]+)$")


@dataclass(frozen=True)
class RecordingName:
    stem: str
    subject_id: str
    recording_index: str
    location: str
    acquisition_mode: str
    device: str

    @property
    def position(self):
        return POSITIONS[self.location][0]


@dataclass(frozen=True)
class Cycle:
    start_s: float
    end_s: float
    crackles: int
    wheezes: int

    @property
    def label(self):
        return label_from_flags(self.crackles, self.wheezes)


def label_from_flags(crackles, wheezes):
    """Map the two ICBHI presence flags to a canonical label. Raises ValueError on anything but 0/1."""
    if crackles not in (0, 1) or wheezes not in (0, 1):
        raise ValueError(f"flags must be 0 or 1, got crackles={crackles!r} wheezes={wheezes!r}")
    return LABELS[crackles + 2 * wheezes]


def parse_filename(stem):
    """Parse a recording stem. Raises ValueError if it does not follow the documented convention."""
    m = _NAME_RE.match(stem)
    if not m:
        raise ValueError(f"file name does not match <patient>_<index>_<location>_<mode>_<device>: {stem}")
    subject, index, loc, mode, device = m.groups()
    if loc not in POSITIONS:
        raise ValueError(f"unknown chest location code {loc!r} in {stem}")
    if mode not in ACQUISITION_MODES:
        raise ValueError(f"unknown acquisition mode {mode!r} in {stem}")
    if device not in DEVICES:
        raise ValueError(f"unknown recording device {device!r} in {stem}")
    return RecordingName(stem, subject, index, loc, mode, device)


def read_annotation(path, audio_duration_s=None):
    """Read one annotation file.

    Returns (cycles, issues): valid cycles sorted by start time, and a list of human-readable
    problems for rows that were rejected. Rows are never repaired or guessed.
    """
    cycles, issues = [], []
    with open(path) as f:
        for n, line in enumerate(f, 1):
            parts = line.split()
            if not parts:
                continue
            if len(parts) != 4:
                issues.append(f"row {n}: expected 4 columns, got {len(parts)}")
                continue
            try:
                start, end = float(parts[0]), float(parts[1])
                crackles, wheezes = int(parts[2]), int(parts[3])
                label_from_flags(crackles, wheezes)
            except ValueError as e:
                issues.append(f"row {n}: {e}")
                continue
            if start < 0 or end <= start:
                issues.append(f"row {n}: invalid boundaries start={start} end={end}")
                continue
            if audio_duration_s is not None and end > audio_duration_s + 1e-3:
                issues.append(f"row {n}: end {end} s is past the audio length {audio_duration_s:.3f} s")
                continue
            cycles.append(Cycle(start, end, crackles, wheezes))
    cycles.sort(key=lambda c: c.start_s)
    for a, b in zip(cycles, cycles[1:]):
        if b.start_s < a.end_s - 1e-3:
            issues.append(f"cycles overlap: {a.start_s}-{a.end_s} and {b.start_s}-{b.end_s}")
    return cycles, issues


def read_split(path):
    """Read the official train/test split: recording stem -> 'train' | 'test'."""
    split = {}
    with open(path) as f:
        for line in f:
            parts = line.split()
            if len(parts) == 2:
                split[parts[0]] = parts[1]
    return split


def read_diagnosis(path):
    """Read the official per-subject diagnosis file: subject id -> diagnosis."""
    diagnosis = {}
    with open(path) as f:
        for line in f:
            parts = line.split()
            if len(parts) == 2:
                diagnosis[parts[0]] = parts[1]
    return diagnosis
