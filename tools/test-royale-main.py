"""Replay main-HUD recognition through the real Maa pipeline, without an Agent.

The default fixture is a local, cropped top-HUD strip without character/chat
data. --image optionally replays a private 1920x1080 capture. No window is bound
and all controller callbacks are inert. Recognition-only tests cannot exercise
the batch OCR path, so these cases run the actual next-list dispatch.
"""
import argparse
import ctypes as c
import importlib.util
import json
from pathlib import Path
import uuid


ROOT = Path(__file__).resolve().parents[1]


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class NoAgentReplay:
    def __init__(self, replay, vision, output, provider):
        self.ocr = vision.OfflineOcr(output)
        value = c.c_int32(provider)
        assert self.ocr.lib.MaaResourceSetOption(self.ocr.resource, 2, c.byref(value), c.sizeof(value))
        # Reuse the existing inert-controller replay without running its Agent-
        # spawning constructor. Only DoNothing/OCR dispatch is exercised here.
        self.runner = object.__new__(replay.Runtime)
        self.runner.resource = self.ocr.resource
        ptr, i32, i64, u64, text = c.c_void_p, c.c_int32, c.c_int64, c.c_uint64, c.c_char_p
        self.runner.callback_type = c.CFUNCTYPE(None, ptr, text, text, ptr)
        signatures = {
            "MaaCustomControllerCreate": (ptr, ptr, ptr), "MaaImageBufferSetEncoded": (c.c_bool, ptr, ptr, u64),
            "MaaStringBufferSet": (c.c_bool, ptr, text), "MaaControllerDestroy": (None, ptr),
            "MaaControllerPostConnection": (i64, ptr), "MaaControllerWait": (i32, ptr, i64),
            "MaaControllerSetOption": (c.c_bool, ptr, i32, ptr, u64), "MaaTaskerCreate": (ptr,),
            "MaaTaskerDestroy": (None, ptr), "MaaTaskerBindResource": (c.c_bool, ptr, ptr),
            "MaaTaskerBindController": (c.c_bool, ptr, ptr),
            "MaaTaskerAddContextSink": (i64, ptr, self.runner.callback_type, ptr),
            "MaaTaskerPostTask": (i64, ptr, text, text), "MaaTaskerStatus": (i32, ptr, i64),
            "MaaTaskerPostStop": (i64, ptr), "MaaTaskerWait": (i32, ptr, i64),
        }
        for name, signature in signatures.items():
            function = getattr(self.ocr.lib, name)
            function.restype, function.argtypes = signature[0], list(signature[1:])
            setattr(self.runner, name, function)

    def run(self, image, entry, success, fallback, patches=None, transitions=None):
        override = {"单人吃鸡刷币": {"action": "DoNothing"}, **(patches or {})}
        return self.runner.replay(image, entry, [success, fallback], override, transitions, time_limit=5)

    def close(self):
        self.ocr.close()


def main():
    from PIL import Image

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--image", type=Path, help="Optional private full-size client capture")
    options = parser.parse_args()
    output = ROOT / "debug/royale-main-replay" / uuid.uuid4().hex
    output.mkdir(parents=True)
    if options.image:
        image = options.image.resolve()
        with Image.open(image) as original:
            assert original.size == (1920, 1080), "Use an unchanged 1920x1080 client capture"
    else:
        fixture = ROOT / "tests/fixtures/royale/main-menu-batch-ocr.png"
        if not fixture.is_file():
            parser.error("Missing local main-menu-batch-ocr.png; see tests/fixtures/royale/README.md. Public source exports omit game images.")
        image = output / "main.png"
        with Image.open(fixture) as crop:
            assert crop.size == (260, 130), "Expected the unscaled crop [1240,0,260,130]"
            canvas = Image.new("RGB", (1920, 1080))
            canvas.paste(crop.convert("RGB"), (1240, 0))
            canvas.save(image)
    blank = output / "blank.png"
    Image.new("RGB", (1920, 1080)).save(blank)
    replay = load("royale_replay", ROOT / "tools/test-royale-replay.py")
    vision = load("signin_ocr", ROOT / "tools/test-signin-vision.py")
    results = []
    contexts = [
        ("startup", "吃鸡判断主界面", "吃鸡主界面花萼楼", "主界面打开绝境", "吃鸡检查绝境面板"),
        ("after-exit", "退出后检查主界面", "退出后主界面花萼楼", "退出后看到主界面", "退出后等待主城"),
    ]
    try:
        for provider in (1, 2):
            runtime = NoAgentReplay(replay, vision, output, provider)
            try:
                for label, entry, first, success, fallback in contexts:
                    for variant in ("both-labels", "no-flower", "no-journal", "changed-after-flower"):
                        patches, transitions = {}, None
                        if variant == "no-flower":
                            patches[first] = {"expected": "^BJX_TEST_ABSENT_FLOWER$"}
                        elif variant == "no-journal":
                            patches[success] = {"expected": "^BJX_TEST_ABSENT_JOURNAL$"}
                        elif variant == "changed-after-flower":
                            transitions = {first: [blank]}
                        trace = runtime.run(image, entry, success, fallback, patches, transitions)
                        expected = success if variant == "both-labels" else fallback
                        assert trace[-1] == expected, f"{label}/{variant}/provider{provider}: {trace}"
                        if expected == success:
                            assert first in trace and trace.index(first) < trace.index(success), "Journal bypassed the flower gate"
                        assert not any(node in trace for node in ("打开绝境", "点个人匹配", "再来一局")), "Diagnostic reached a game action"
                        results.append(dict(provider=provider, context=label, variant=variant, trace=trace))
                        print(f"PASS: {label}/{variant}/provider{provider}", flush=True)
            finally:
                runtime.close()
        replay.assert_round_lock()
    finally:
        (output / "results.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"PASS: {len(results)} native batch-path cases; no Agent, game window or input; output={output}")


if __name__ == "__main__":
    main()
