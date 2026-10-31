"""Split the curated clips into study groups, keeping each subject in one group.

Reads clips_manifest.json and writes study_split.json next to it, with three groups:
training, test_a and test_b. Pre-test and post-test each use one test group; participants are
counterbalanced by swapping them (docs/study-protocol.md). The search is seeded, so the same
manifest and seed give the same split.

Usage (from the repo root):
  tools/.venv/bin/python tools/build_split.py --processed data/processed
"""

import argparse
import json
import os
import random
import sys
from collections import Counter

from icbhi import LABELS

SCHEMA_VERSION = 1
GROUPS = ("training", "test_a", "test_b")
DEFAULT_SEED = 2026
DEFAULT_TRIALS = 50000
DEFAULT_MIN_TEST = 3  # 12 questions over 4 labels; training must teach every label too


def group_counts(clips, subjects):
    counts = Counter(c["label"] for c in clips if c["subject_id"] in subjects)
    return {label: counts[label] for label in LABELS}


def group_positions(clips, subjects):
    return sorted({c["position"] for c in clips if c["subject_id"] in subjects})


def score(clips, groups):
    """Larger is better: all positions everywhere, the thinnest label anywhere, a fuller training
    group, then test groups of equal strength."""
    counts = {g: group_counts(clips, groups[g]) for g in GROUPS}
    positions = {c["position"] for c in clips}
    covered = sum(len(group_positions(clips, groups[g])) == len(positions) for g in GROUPS)
    tests = [min(counts[g].values()) for g in ("test_a", "test_b")]
    training = min(counts["training"].values())
    return covered, min(tests + [training]), training, -abs(tests[0] - tests[1])


def build_split(manifest, seed=DEFAULT_SEED, trials=DEFAULT_TRIALS):
    """Return the split as a dict. Subjects are assigned whole, never divided between groups."""
    clips = manifest["clips"]
    subjects = sorted({c["subject_id"] for c in clips})
    rng = random.Random(seed)
    best, best_score = None, None
    for _ in range(trials):
        groups = {g: set() for g in GROUPS}
        for subject in subjects:
            groups[rng.choice(GROUPS)].add(subject)
        s = score(clips, groups)
        if best_score is None or s > best_score:
            best, best_score = groups, s
    return {
        "schema_version": SCHEMA_VERSION,
        "seed": seed,
        "groups": {
            g: {
                "subjects": sorted(best[g]),
                "label_counts": group_counts(clips, best[g]),
                "positions": group_positions(clips, best[g]),
            }
            for g in GROUPS
        },
    }


def check_split(manifest, split, min_test=DEFAULT_MIN_TEST):
    """Return a list of problems; empty when the split is usable."""
    problems = []
    seen = {}
    for group, data in split["groups"].items():
        for subject in data["subjects"]:
            if subject in seen:
                problems.append(f"subject {subject} is in both {seen[subject]} and {group}")
            seen[subject] = group
    for subject in sorted({c["subject_id"] for c in manifest["clips"]}):
        if subject not in seen:
            problems.append(f"subject {subject} is in no group")
    for group, data in split["groups"].items():
        for label, count in data["label_counts"].items():
            if count < min_test:
                problems.append(f"{group} has only {count} '{label}' clips, needs {min_test}")
    return problems


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n", maxsplit=1)[0])
    parser.add_argument("--processed", default="data/processed")
    parser.add_argument("--seed", type=int, default=DEFAULT_SEED)
    parser.add_argument("--trials", type=int, default=DEFAULT_TRIALS)
    parser.add_argument("--min-test", type=int, default=DEFAULT_MIN_TEST,
                        help="clips each group needs per label")
    args = parser.parse_args(argv)

    path = os.path.join(args.processed, "clips_manifest.json")
    if not os.path.exists(path):
        print(f"Manifest not found: {path}. Run build_manifest.py first.", file=sys.stderr)
        return 1
    with open(path, encoding="utf-8") as f:
        manifest = json.load(f)

    split = build_split(manifest, args.seed, args.trials)
    problems = check_split(manifest, split, args.min_test)
    if problems:
        print("Split not written:", file=sys.stderr)
        for problem in problems:
            print(f"  {problem}", file=sys.stderr)
        return 1

    out = os.path.join(args.processed, "study_split.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump(split, f, indent=2, sort_keys=True)
        f.write("\n")
    for group, data in split["groups"].items():
        print(f"{group}: {len(data['subjects'])} subjects, {sum(data['label_counts'].values())} clips, "
              f"{data['label_counts']}, {len(data['positions'])} positions")
    print(f"Wrote {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
