import pytest

from icbhi import Cycle, label_from_flags, parse_filename, read_annotation


@pytest.mark.parametrize("flags,label", [((0, 0), "normal"), ((1, 0), "crackle"), ((0, 1), "wheeze"), ((1, 1), "both")])
def test_label_mapping(flags, label):
    assert label_from_flags(*flags) == label


@pytest.mark.parametrize("flags", [(2, 0), (0, -1), (1, 2)])
def test_label_mapping_rejects_invalid_flags(flags):
    with pytest.raises(ValueError):
        label_from_flags(*flags)


def test_parse_filename():
    rec = parse_filename("101_1b1_Al_sc_Meditron")
    assert (rec.subject_id, rec.recording_index, rec.location, rec.acquisition_mode, rec.device) == \
        ("101", "1b1", "Al", "sc", "Meditron")
    assert rec.position == "anterior-left"


@pytest.mark.parametrize("stem", [
    "101_1b1_Al_sc",                 # too few parts
    "101_1b1_Xx_sc_Meditron",        # unknown location
    "101_1b1_Al_zz_Meditron",        # unknown acquisition mode
    "101_1b1_Al_sc_PhoneMic",        # unknown device
    "abc_1b1_Al_sc_Meditron",        # non-numeric subject
])
def test_parse_filename_rejects(stem):
    with pytest.raises(ValueError):
        parse_filename(stem)


def write(tmp_path, text):
    p = tmp_path / "a.txt"
    p.write_text(text)
    return p


def test_read_annotation_sorts_and_parses(tmp_path):
    cycles, issues = read_annotation(write(tmp_path, "2.5\t5.0\t1\t0\n0.0\t2.5\t0\t0\n"))
    assert cycles == [Cycle(0.0, 2.5, 0, 0), Cycle(2.5, 5.0, 1, 0)]
    assert [c.label for c in cycles] == ["normal", "crackle"]
    assert issues == []


@pytest.mark.parametrize("row,fragment", [
    ("1.0\t2.0\t0\n", "expected 4 columns"),
    ("1.0\tabc\t0\t0\n", "could not convert"),
    ("1.0\t2.0\t2\t0\n", "flags must be 0 or 1"),
    ("2.0\t1.0\t0\t0\n", "invalid boundaries"),
    ("-1.0\t1.0\t0\t0\n", "invalid boundaries"),
    ("1.0\t9.0\t0\t0\n", "past the audio length"),
])
def test_read_annotation_rejects_bad_rows(tmp_path, row, fragment):
    cycles, issues = read_annotation(write(tmp_path, row), audio_duration_s=5.0)
    assert cycles == []
    assert len(issues) == 1 and fragment in issues[0]


def test_read_annotation_reports_overlap(tmp_path):
    cycles, issues = read_annotation(write(tmp_path, "0.0\t2.0\t0\t0\n1.5\t3.0\t0\t0\n"))
    assert len(cycles) == 2
    assert any("overlap" in i for i in issues)
