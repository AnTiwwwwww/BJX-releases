"""Replay the dungeon loot reader without a game controller or notification sender.

--frames accepts the original 1920x1080 九老洞/洛阳之战 capture directory.
--fixture-dir supplies the private minimap crop for the icon replay.
The reader's synthetic click, cancellation and receipt cases run in every mode.
"""
import argparse
import json
import os
from pathlib import Path
import runpy
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
CAPTURES = [
    "cen-loot-list", "cen-claimed-items", "luoyang-two-loot", "luoyang-two-claimed",
    "zhong-team-loot-items", "jiulao-team-loot-menu", "luoyang-one-loot-rows",
    "luoyang-one-claimed", "zhong-loot-claimed", "wei-loot-item-actions",
    "luo-final-parked", "luo-twins-orbit-active",
]
ACTIONS = [
    "002115-luo-two-gold-890a8-after", "002119-luo-two-iron-27332-after",
    "002123-luo-two-jewelry-23edf-after", "002123-luo-two-jewelry-23edf-before",
    "002101-luo-two-loot-open-951c8-before", "001251-luo-one-open-team-loot-c0081-before",
    "233949-open-team-loot-8cec3-before", "234734-cen-open-team-loot-a8ae5-before",
]


def replay_words(directory, output):
    from PIL import Image

    offline = runpy.run_path(str(ROOT / "tools/test-signin-vision.py"))["OfflineOcr"]
    ocr = offline(output)
    frames = []
    files = [directory / (name + ".png") for name in CAPTURES]
    files.extend(directory / "field-captures" / (name + ".png") for name in ACTIONS)
    try:
        for file in files:
            with Image.open(file) as source:
                image = source.convert("RGB")
                assert image.size == (1920, 1080), file
                whole = ocr.read(image)
                roi = ocr.read(image, [1210, 0, 710, 1030]) if any(w["text"] == "掉落列表" for w in whole) else []
                frames.append({"image": str(file), "whole": whole, "roi": roi})
    finally:
        ocr.close()
    manifest = output / "loot-replay.json"
    manifest.write_text(json.dumps(frames, ensure_ascii=False), encoding="utf-8")
    return manifest


def main():
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("--frames", type=Path)
    args.add_argument("--fixture-dir", type=Path)
    args.add_argument("--output-dir", type=Path)
    options = args.parse_args()
    (ROOT / "build").mkdir(exist_ok=True)
    output = options.output_dir or Path(tempfile.mkdtemp(prefix="loot-replay-", dir=ROOT / "build"))
    output = output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    fixture_dir = options.fixture_dir or ROOT / "tests/fixtures/dungeon"
    minimap_crop = fixture_dir / "minimap-team-loot.png"
    if options.fixture_dir or fixture_dir.is_dir():
        if not minimap_crop.is_file():
            raise FileNotFoundError(minimap_crop)
        crop_path = str(minimap_crop.resolve())
    else:
        crop_path = ""
        print("SKIP 小地图掉落图标实机回放：未提供私有样本。")
    helper = output / "loot-tests.exe"
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    sources = [ROOT / "tools" / (name + ".cs") for name in
               ("bjx-accounts", "bjx-login-flow", "bjx-dungeon-loot", "test-dungeon-loot")]
    subprocess.run([str(csc), "/nologo", "/nowarn:0649", "/target:exe", "/codepage:65001",
                    "/reference:System.Drawing.dll", "/reference:System.Web.Extensions.dll",
                    "/out:" + str(helper), *map(str, sources)], check=True)
    manifest = str(replay_words(options.frames.resolve(), output)) if options.frames else ""
    run = [str(helper), str(output / "reports"), manifest, crop_path]
    subprocess.run(run, check=True)
    print(output)


if __name__ == "__main__":
    main()
