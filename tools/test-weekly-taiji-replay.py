"""Replay the December 5 window captures through the production dungeon readers, offline."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import runpy
import subprocess
import tempfile

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
CASES = {
    "otter-06-xing-loot-start": "loot", "otter-06-xing-loot-picked": "loot",
    "otter-04-drops": "loot", "otter-09-drops": "loot",
    "otter-taiji-track": "map", "otter-taiji-map-pre": "map",
    "otter-taiji-map": "map", "otter-taiji-first": "map", "otter-taiji-walk": "map",
    "otter-taiji-near": "map", "otter-taiji-boss": "map",
    "otter-hou-at-liang": "hou", "otter-hou-liang3": "hou", "otter-hou-start3": "hou",
    "otter-hou-mid3": "hou", "otter-hou-mid": "hou", "otter-hou-target2": "hou",
    "otter-hou-target3": "hou", "otter-hou-command3": "hou", "otter-hou-midfight-cleared": "hou",
    "five-kang-infight": "menu", "five-kang-endcheck": "menu", "five-kang-world": "menu",
}


def main():
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("frames", type=Path)
    args.add_argument("--output", type=Path)
    options = args.parse_args()
    (ROOT / "build").mkdir(exist_ok=True)
    work = (options.output or Path(tempfile.mkdtemp(dir=ROOT / "build"))).resolve()
    work.mkdir(parents=True, exist_ok=True)
    ocr = runpy.run_path(str(ROOT / "tools/test-signin-vision.py"))["OfflineOcr"](work)
    manifest = []
    try:
        for name, kind in CASES.items():
            source = options.frames / (name + ".png")
            digest = hashlib.sha256(source.read_bytes()).hexdigest()
            with Image.open(source) as outer:
                if outer.size != (1936, 1107):
                    raise ValueError(f"{name}: unexpected window size {outer.size}")
                native = outer.crop((8, 31, 1928, 1111)).convert("RGB")
            path = work / (name + ".png")
            native.save(path)
            whole = ocr.read(native)
            if name == "otter-taiji-track":
                crop = native.crop((1565, 795, 1656, 886)).resize((182, 182), Image.Resampling.BICUBIC)
                for word in ocr.read(crop):
                    x, y, w, h = word["box"]
                    whole.append(dict(word, box=[1565+x//2, 795+y//2, w//2, h//2]))
            panel = ocr.read(native, [1210, 0, 710, 1030]) if kind == "loot" else []
            # Repeat the bounded HUD reads used when a label is missed in whole-screen OCR.
            regions = [[73, 157, 264, 60], [155, 40, 183, 45], [138, 7, 230, 42],
                       [1623, 58, 68, 37], [1700, 154, 168, 32], [675, 2, 415, 49],
                       [755, 39, 300, 39], [1781, 530, 98, 36], [1648, 529, 108, 38]]
            if kind == "hou":
                regions += [[1680, 148, 190, 39], [1240, 370, 85, 66], [1344, 370, 162, 66], [665, 285, 630, 265],
                            [700, 2, 340, 59]]
            if kind == "menu":
                regions += [[1800, 174, 110, 79], [1815, 8, 100, 77]]
            for region in regions if kind != "loot" else []:
                x, y, w, h = region
                for word in ocr.read(native, region):
                    if word["score"] < .70:
                        continue
                    if region == [1680, 148, 190, 39]:
                        if word["text"] == "甘露殿前" and not any(t["text"] == word["text"] and t["box"][0] >= 1705
                                and t["box"][1]+t["box"][3] <= 185 for t in whole):
                            whole.append(word)
                        continue
                    if region == [138, 7, 230, 42] and any(re.fullmatch(r"[\u3400-\u9fff]{2,8}", t["text"])
                            and abs(t["box"][0]+t["box"][2]/2-247) <= 23 and 7 <= t["box"][1]
                            and t["box"][1]+t["box"][3] <= 55 for t in whole):
                        continue
                    if region == [155, 40, 183, 45] and not all(part.isdecimal() for part in word["text"].split("/")):
                        continue
                    if region == [700, 2, 340, 59] and not (word["text"].startswith("梁天火") and word["text"].endswith("尺")):
                        continue
                    if region == [665, 285, 630, 265] and word["text"] != "侯青":
                        continue
                    if not any(t["text"].replace(" ", "") == word["text"].replace(" ", "") and x-12 <= t["box"][0] < x+w
                               and y-8 <= t["box"][1] < y+h for t in whole):
                        whole.append(word)
            if kind == "hou":
                for x, y, w, h in [(1648, 529, 108, 38), (1780, 529, 95, 38)]:
                    zoom = native.crop((x, y, x+w, y+h)).resize((2*w, 2*h), Image.Resampling.BICUBIC)
                    whole = [t for t in whole if not (x <= t["box"][0] and t["box"][0]+t["box"][2] <= x+w
                                                      and y <= t["box"][1] and t["box"][1]+t["box"][3] <= y+h)]
                    for word in ocr.read(zoom):
                        a, b, width, height = word["box"]
                        whole.append(dict(word, box=[x+a//2, y+b//2, width//2, height//2]))
            manifest.append(dict(name=name, kind=kind, sha256=digest, image=str(path), whole=whole, panel=panel))
    finally:
        ocr.close()
    manifest_path = work / "replay.json"
    manifest_path.write_text(json.dumps(manifest, ensure_ascii=False), encoding="utf-8")
    run_tests(work, manifest_path)


def run_tests(work, manifest):
    sources = ("accounts", "login-flow", "ten-solo", "ten-solo-raid", "ten-solo-roster", "ten-solo-shortcuts",
               "ten-solo-boss", "dungeon-card", "dungeon-encounter", "dungeon-position", "dungeon-sushi",
               "dungeon-session", "dungeon-loot")
    csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    exe = work / "taiji-replay.exe"
    subprocess.run([str(csc), "/nologo", "/nowarn:0649", "/codepage:65001", "/reference:System.Drawing.dll",
                    "/reference:System.Web.Extensions.dll", "/out:" + str(exe),
                    *[str(ROOT / "tools" / ("bjx-" + s + ".cs")) for s in sources],
                    str(ROOT / "tools/test-weekly-taiji-replay.cs")], check=True)
    subprocess.run([str(exe), str(manifest), str(ROOT / "resource/pipeline/weekly_points.json")], check=True)


if __name__ == "__main__":
    main()
