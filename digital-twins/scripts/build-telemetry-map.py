import argparse
import glob
import json
import os
import pathlib
import re
import shutil
import subprocess


PLACEHOLDER = re.compile(r"\{i(?::[^{}]*)?\}")


def split_pattern(pattern):
    """Split an idPattern such as tempSensor{i:03d} into (prefix, suffix)."""
    parts = PLACEHOLDER.split(pattern)
    if len(parts) != 2:
        raise ValueError(f"idPattern '{pattern}' must contain {{i}} exactly once")
    return parts[0], parts[1]


def can_clash(a, b):
    """True if one sensor id could match both patterns.

    The index is a run of digits, so two patterns overlap when their prefixes
    and suffixes are equal, or differ only by extra digits next to the index.
    """
    def only_digits(extra):
        return re.fullmatch(r"[0-9]*", extra) is not None

    (pre_a, suf_a), (pre_b, suf_b) = split_pattern(a), split_pattern(b)
    pre_s, pre_l = sorted((pre_a, pre_b), key=len)
    suf_s, suf_l = sorted((suf_a, suf_b), key=len)
    return (pre_l.startswith(pre_s) and only_digits(pre_l[len(pre_s):])
            and suf_l.endswith(suf_s) and only_digits(suf_l[:len(suf_l) - len(suf_s)]))


def check_patterns(sensors):
    """Stop the build if a sensor id could belong to two declared sensors."""
    for n, (domain_a, a) in enumerate(sensors):
        split_pattern(a)
        for domain_b, b in sensors[n + 1:]:
            if can_clash(a, b):
                raise ValueError(
                    f"idPattern '{a}' ({domain_a}) clashes with '{b}' ({domain_b})")


def build(manifest_dir):
    rules = []
    sensors = []
    for path in sorted(glob.glob(os.path.join(manifest_dir, "*.json"))):
        manifest = json.load(open(path, encoding="utf-8"))
        for sensor in manifest["sensors"]:
            sensors.append((manifest["domain"], sensor["idPattern"]))
            for rule in sensor.get("telemetry", []):
                rules.append({
                    "sensor": sensor["idPattern"],
                    "fields": rule["fields"],
                    "patch": rule["patch"],
                })
    check_patterns(sensors)
    # longest field list first, so if one sensor has several rules, a two-field
    # rule is matched before a one-field rule that is a subset of it
    rules.sort(key=lambda r: -len(r["fields"]))
    return {"rules": rules}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--manifests", default="../manifests")
    ap.add_argument("--out", default="build/telemetry-map.json")
    ap.add_argument("--set-app-setting", action="store_true")
    ap.add_argument("--function-app")
    ap.add_argument("--resource-group")
    args = ap.parse_args()

    doc = build(args.manifests)
    out = pathlib.Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(doc, indent=2), encoding="utf-8")
    print(f"wrote {out} with {len(doc['rules'])} rules")
    for r in doc["rules"]:
        print("  ", r["sensor"], r["fields"], "->", list(r["patch"]))

    if args.set_app_setting:
        # passed as a file, because Windows can strip the quotes from inline JSON
        settings = out.with_name("app-settings.json")
        settings.write_text(json.dumps(
            {"TELEMETRY_MAP": json.dumps(doc, separators=(",", ":"))}), encoding="utf-8")
        try:
            subprocess.run([
                shutil.which("az") or "az", "functionapp", "config", "appsettings", "set",
                "-n", args.function_app, "-g", args.resource_group,
                "--settings", f"@{settings}", "-o", "none",
            ], check=True)
        finally:
            settings.unlink()
        print("app setting TELEMETRY_MAP updated")


if __name__ == "__main__":
    main()