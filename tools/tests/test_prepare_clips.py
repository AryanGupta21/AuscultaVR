import csv
import json

import pytest
import soundfile as sf

import prepare_clips
from icbhi import Cycle
from prepare_clips import build_windows


def cyc(s, e, label="crackle"):
    c, w = {"normal": (0, 0), "crackle": (1, 0), "wheeze": (0, 1), "both": (1, 1)}[label]
    return Cycle(s, e, c, w)


def test_windows_stop_at_target_and_drop_short_leftover():
    cycles = [cyc(0, 2), cyc(2, 4), cyc(4, 6), cyc(6, 8)]
    windows, too_long = build_windows(cycles, min_dur=3, target_dur=6, max_dur=10)
    assert windows == [cycles[:3]] and too_long == []


def test_windows_split_on_label_change():
    cycles = [cyc(0, 2, "normal"), cyc(2, 4, "normal"), cyc(4, 5, "wheeze"), cyc(5, 9, "normal")]
    windows, _ = build_windows(cycles, min_dur=3, target_dur=6, max_dur=10)
    assert windows == [cycles[:2], [cycles[3]]]


def test_windows_split_on_gap():
    windows, _ = build_windows([cyc(0, 2), cyc(5, 7)], min_dur=3, target_dur=6, max_dur=10)
    assert windows == []


def test_windows_report_overlong_cycle():
    long = cyc(0, 12)
    windows, too_long = build_windows([long], min_dur=3, target_dur=6, max_dur=10)
    assert windows == [] and too_long == [long]


def run(src, out, *extra):
    prepare_clips.main(["--src", str(src), "--out", str(out), "--per-cell", "1", *extra])
    with open(out / "selection.json") as f:
        selection = json.load(f)
    with open(out / "exclusions.csv") as f:
        exclusions = list(csv.DictReader(f))
    return selection, exclusions


def test_pipeline_selects_expected_clips(synthetic_dataset, tmp_path):
    selection, _ = run(synthetic_dataset, tmp_path / "out", "--max-per-subject", "10")
    got = sorted((c["position"], c["label"], c["subject_id"]) for c in selection["clips"])
    # anterior-left: AKG (901) preferred for normal and crackle; 901 is the only source of wheeze/both.
    assert got == [("anterior-left", "both", "901"), ("anterior-left", "crackle", "901"),
                   ("anterior-left", "normal", "901"), ("anterior-left", "wheeze", "901"),
                   ("anterior-right", "normal", "904")]


def test_subject_cap_spreads_selection(synthetic_dataset, tmp_path):
    selection, _ = run(synthetic_dataset, tmp_path / "out", "--max-per-subject", "3")
    per_subject = {}
    for c in selection["clips"]:
        per_subject[c["subject_id"]] = per_subject.get(c["subject_id"], 0) + 1
    assert per_subject["901"] == 3 and per_subject["902"] == 1


def test_pipeline_reports_every_exclusion(synthetic_dataset, tmp_path):
    _, exclusions = run(synthetic_dataset, tmp_path / "out")
    reasons = [(e["level"], e["recording"], e["reason"]) for e in exclusions]
    text = "\n".join(" ".join(r) for r in reasons)
    assert "905_1b1_Xx_sc_AKGC417L unknown chest location" in text
    assert "906_1b1_Ll_sc_AKGC417L missing annotation file" in text
    assert any(level == "window" and rec == "903_1b1_Pr_sc_AKGC417L" and "clipped" in why for level, rec, why in reasons)
    bad_rows = [r for r in reasons if r[1] == "904_1b1_Ar_sc_AKGC417L" and r[0] == "annotation"]
    assert len(bad_rows) == 4  # non-numeric, end<start, invalid flag, past audio end


def test_processed_wav_integrity(synthetic_dataset, tmp_path):
    out = tmp_path / "out"
    selection, _ = run(synthetic_dataset, out)
    for clip in selection["clips"]:
        info = sf.info(out / "clips" / clip["file"])
        assert (info.channels, info.samplerate, info.subtype) == (1, 16000, "PCM_16")
        window = clip["source"]["end_s"] - clip["source"]["start_s"]
        assert abs(info.frames / info.samplerate - window) < 0.01
        y, _ = sf.read(out / "clips" / clip["file"])
        assert abs(y).max() <= 10 ** (-1 / 20) + 1e-3  # peak ceiling
        assert clip["processing"]["band_pass_hz"] is None  # off by default
        for word in ("normal", "crackle", "wheeze", "both"):
            assert word not in clip["id"]


def test_resampling_is_recorded(synthetic_dataset, tmp_path):
    selection, _ = run(synthetic_dataset, tmp_path / "out", "--prefer-device", "Meditron")
    meditron = [c for c in selection["clips"] if c["source"]["device"] == "Meditron"]
    assert meditron and all(c["processing"]["resampled_from"] == 4000 for c in meditron)


def test_stale_clips_are_removed(synthetic_dataset, tmp_path):
    out = tmp_path / "out"
    (out / "clips").mkdir(parents=True)
    (out / "clips" / "old-clip.wav").write_bytes(b"x")
    run(synthetic_dataset, out)
    assert not (out / "clips" / "old-clip.wav").exists()


def test_missing_source_folder_explains(tmp_path):
    with pytest.raises(SystemExit) as e:
        prepare_clips.main(["--src", str(tmp_path / "nope"), "--out", str(tmp_path / "out")])
    assert "source folder not found" in str(e.value) and "ICBHI_final_database.zip" in str(e.value)


def test_empty_source_folder_explains(tmp_path):
    (tmp_path / "raw").mkdir()
    with pytest.raises(SystemExit) as e:
        prepare_clips.main(["--src", str(tmp_path / "raw"), "--out", str(tmp_path / "out")])
    assert "no .wav files" in str(e.value)
