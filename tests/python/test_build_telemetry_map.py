"""Run from the repository root: python -m unittest discover tests/python"""
import importlib.util
import json
import pathlib
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location(
    "build_telemetry_map", ROOT / "digital-twins/scripts/build-telemetry-map.py")
btm = importlib.util.module_from_spec(spec)
spec.loader.exec_module(btm)


def manifest(domain, id_pattern, field):
    return {"domain": domain, "sensors": [{
        "model": "S;1", "idPattern": id_pattern,
        "telemetry": [{"fields": [field], "patch": {"value": field}}]}]}


def build(*manifests):
    with tempfile.TemporaryDirectory() as d:
        for m in manifests:
            (pathlib.Path(d) / f"{m['domain']}.json").write_text(json.dumps(m))
        return btm.build(d)


class BuildTelemetryMap(unittest.TestCase):
    def test_real_manifests_build(self):
        rules = btm.build(ROOT / "digital-twins/manifests")["rules"]
        self.assertTrue(rules)
        self.assertTrue(all(r["sensor"] for r in rules))

    def test_two_domains_may_share_a_field_name(self):
        rules = build(manifest("a", "tempSensor{i}", "temperature"),
                      manifest("b", "bodyTempSensor{i:03d}", "temperature"))["rules"]
        self.assertEqual(len(rules), 2)

    def test_clashing_id_patterns_stop_the_build(self):
        for a, b in [("sensor{i}", "sensor{i}"),
                     ("sensor{i}", "sensor{i:03d}"),
                     ("sensor{i}", "sensor1{i}"),      # sensor12 fits both
                     ("s{i}x", "s2{i}x")]:
            with self.subTest(a=a, b=b), self.assertRaises(ValueError):
                build(manifest("a", a, "x"), manifest("b", b, "y"))

    def test_pattern_needs_exactly_one_index(self):
        for bad in ("sensor", "s{i}-{i}"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                build(manifest("a", bad, "x"))


if __name__ == "__main__":
    unittest.main()
