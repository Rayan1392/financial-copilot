"""Exercise AC-09 scoring on a small synthetic example. Never use as a holdout."""
from datetime import date, timedelta
from hashlib import sha256
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

exe = Path(__file__).parent / "bin/Release/net10.0/ChartStructureValidation.dll"


def day(i):
    return (date(2024, 1, 1) + timedelta(days=i)).isoformat()


def bar(i):
    price = 250 + 3 * abs(i % 12 - 6)
    return dict(date=day(i), open=price, high=price+1, low=price-1, close=price,
                facts="None", defects="None")


def expected(kind, end, upper=249):
    return dict(kind=kind, resistance=False, start=day(18), end=day(end),
                confirmed=day(end+3), bottomStart=249, topStart=upper,
                bottomEnd=249, topEnd=upper)


def score(labels, calibration=None, digest=None):
    data = dict(engine="c3-daily-1", analyst="synthetic self-test",
                calibration=calibration or [], windows=[dict(insCode=1, regime="range",
                revision="synthetic", bars=[bar(i) for i in range(46)], labels=labels)])
    with TemporaryDirectory() as directory:
        path = Path(directory) / "fixture.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        proc = subprocess.run(["dotnet", str(exe), str(path),
                               digest or sha256(path.read_bytes()).hexdigest()],
                              text=True, capture_output=True)
        if calibration or digest:
            assert proc.returncode != 0 and not proc.stdout, proc.stdout
            return
        assert proc.returncode == 1, proc.stderr
        result = json.loads(proc.stdout)
        assert not result["pass"] and not result["balanced"]
        return result


if __name__ == "__main__":
    labels = [expected("Zone", 30), expected("Line", 42), expected("Channel", 42, 269)]
    report = score(labels)
    for family in ("Zone", "Line", "Channel"):
        assert report["counts"][family]["tp"] == 1, report
    assert report["counts"]["Zone"]["fp"] >= 1
    assert report["premature"] == 0
    assert score([expected("Channel", 42, 275)])["counts"]["Channel"]["fn"] == 1
    assert score([dict(labels[1], resistance=True)])["counts"]["Line"]["fn"] == 1
    assert score([labels[1], dict(labels[1], start=day(19))])["counts"]["Line"]["fn"] == 1
    assert score([dict(labels[0], confirmed=day(35))])["premature"] > 0
    score(labels, calibration=[1])
    score(labels, digest="wrong")
    print("PASS: synthetic scorer checks")
