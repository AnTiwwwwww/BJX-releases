"""Replay the JJC pipeline against private 1920x1080 client captures.

Use --frames with main.png, menu.png, competition.png, arena.png, cross.png,
queued.png, started.png, follow_ready.png, follow_target.png, follow_card.png,
follow_menu.png, mvp.png, and results.png. Add main-ocr-prefix.png, mvp-live.png,
and match-confirm.png to exercise the captured regression screens. The inert
controller records clicks without opening the game.
"""

import argparse
import importlib.util
import json
import os
from pathlib import Path
import uuid

from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parents[1]
ENTRY = "JJC 2对2匹配"
SUBMIT = "JJC 提交匹配"
QUEUED = "JJC 确认已排队"
CONFIRM_ENTRY = "JJC 确认进入比赛"
PREPARING = "JJC 确认准备中"
STARTED = "JJC 确认比赛开始"
PICK = "JJC 选择第一个目标"
CARD = "JJC 打开目标名片"
MORE = "JJC 名片更多"
FOLLOW = "JJC 跟随目标"
FOLLOW_SKIPPED = "JJC 跟随未确认"
NEXT = "JJC 结算下一步"
LEAVE = "JJC 离开名剑大会"
RETURNED = "JJC 确认返回主界面"
LIMIT = "JJC 确认本周额度已用完"
LIMIT_RETURNED = "JJC 额度用完后确认主界面"
ROUNDS_DONE = "JJC 已打满所选局数"
NAVIGATION = {
    "JJC 打开菜单": "menu",
    "JJC 打开竞技": "competition",
    "JJC 打开名剑大会": "arena",
    "JJC 选择2对2": "cross",
}
NAVIGATION_TARGETS = [
    (1847, 62, 1917, 96),
    (1344, 539, 1483, 670),
    (375, 276, 650, 875),
    (227, 986, 496, 1079),
]
MATCH_TARGETS = {
    "跨服匹配": (1633, 794, 1872, 865),
    "组队匹配": (1381, 794, 1621, 865),
}
CONFIRM_TARGET = (1160, 773, 1423, 844)
FOLLOW_TARGETS = {
    PICK: (793, 849, 862, 924),
    CARD: (731, 29, 800, 90),
    MORE: (1066, 122, 1121, 183),
    FOLLOW: (693, 630, 895, 682),
}
NEXT_TARGET = (1607, 972, 1869, 1043)
LEAVE_TARGET = (1608, 973, 1874, 1043)
SETTLEMENT_TARGETS = [NEXT_TARGET, LEAVE_TARGET]


def variant(source, target, cover, replacement=None):
    with Image.open(source) as original:
        frame = original.convert("RGB")
    ImageDraw.Draw(frame).rectangle(cover, fill=(55, 91, 106))
    if replacement:
        crop, location = replacement
        with Image.open(source) as original:
            frame.paste(original.crop(crop).convert("RGB"), location)
    frame.save(target)
    return target


def match_status(source, target, text):
    with Image.open(source) as original:
        frame = original.convert("RGB")
    draw = ImageDraw.Draw(frame)
    draw.rectangle((1517, 9, 1616, 43), fill=(57, 77, 82))
    font = ImageFont.truetype(str(Path(os.environ["WINDIR"]) / "Fonts/msyh.ttc"), 21)
    draw.text((1572, 25), text, font=font, fill=(213, 232, 236), anchor="mm")
    frame.save(target)
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--frames", type=Path, default=ROOT / "debug/jjc")
    args = parser.parse_args()
    frames = {}
    optional_frames = ("main-ocr-prefix", "mvp-live", "match-confirm")
    for name in ("main", "menu", "competition", "arena", "cross", "queued", "started",
                 "follow_ready", "follow_target", "follow_card", "follow_menu", "mvp", "results",
                 *optional_frames):
        path = args.frames / (name + ".png")
        if not path.is_file():
            if name in optional_frames:
                continue
            parser.error(f"Missing private frame {path}")
        with Image.open(path) as frame:
            assert frame.size == (1920, 1080), f"Incorrect client size: {path}"
        frames[name] = path

    interface = json.loads((ROOT / "interface.json").read_text(encoding="utf-8-sig"))
    task = next(task for task in interface["task"] if task["entry"] == ENTRY)
    modes_option, rounds_option = (interface["option"][name] for name in task["option"])
    modes = {case["name"]: case.get("pipeline_override", {}) for case in modes_option["cases"]}
    rounds = {case["name"]: case.get("pipeline_override", {}) for case in rounds_option["cases"]}
    assert modes_option["default_case"] == "跨服匹配" and modes.keys() == MATCH_TARGETS.keys()
    assert rounds_option["default_case"] == "打到上限" and set(rounds) == {"打到上限", "打1局", "打2局", "打3局"}
    assert task["default_check"] is False
    pipeline = json.loads((ROOT / "resource/pipeline/jjc_queue.json").read_text(encoding="utf-8-sig"))
    assert pipeline[SUBMIT]["timeout"] == 60_000
    assert pipeline[LIMIT]["action"] == "ClickKey" and pipeline[LIMIT]["key"] == 27
    assert pipeline[LIMIT]["next"] == [LIMIT_RETURNED] and "next" not in pipeline[LIMIT_RETURNED]
    for node in (QUEUED, PREPARING, FOLLOW_SKIPPED):
        assert pipeline[node]["timeout"] == -1 and pipeline[node]["action"] == "DoNothing"
    for node in (SUBMIT, CONFIRM_ENTRY, *FOLLOW_TARGETS, NEXT, LEAVE):
        assert "max_hit" not in pipeline[node], f"{node}: 每局动作不能共用累计次数限制"
    for node in (CONFIRM_ENTRY, FOLLOW, NEXT, LEAVE):
        assert pipeline[node]["timeout"] == -1

    output = ROOT / "debug/jjc-replay" / uuid.uuid4().hex
    output.mkdir(parents=True)
    cross, queued, started = frames["cross"], frames["queued"], frames["started"]
    zero = variant(cross, output / "zero.png", (769, 682, 875, 729),
                   ((828, 686, 848, 729), (774, 686)))
    no_amount = variant(cross, output / "unknown-amount.png", (769, 682, 875, 729))
    no_label = variant(cross, output / "unknown-label.png", (478, 681, 767, 727))
    no_2v2 = variant(cross, output / "unknown-mode.png", (573, 6, 809, 117))
    no_team = variant(cross, output / "no-team.png", (1390, 800, 1612, 860))
    cancel_only = variant(queued, output / "cancel-only.png", (1430, 735, 1845, 800))
    estimate_only = variant(queued, output / "estimate-only.png", (1460, 886, 1789, 946))
    preparing = match_status(started, output / "preparing.png", "准备中")
    no_match_timer = variant(started, output / "no-match-timer.png", (1546, 8, 1615, 40))
    no_scoreboard = variant(started, output / "no-scoreboard.png", (1300, 2, 1512, 52))
    wrong_seconds = match_status(started, output / "wrong-seconds.png", "4:60")
    expired_timer = match_status(started, output / "expired.png", "0:00")
    no_mvp_title = variant(frames["mvp"], output / "no-mvp-title.png", (866, 207, 1055, 263))
    no_results_header = variant(frames["results"], output / "no-results-header.png", (159, 232, 245, 284))
    no_home_menu = variant(frames["main"], output / "no-home-menu.png", (1847, 62, 1916, 95))
    no_first_target = variant(started, output / "no-first-target.png", (794, 918, 868, 947))
    no_follow = variant(frames["follow_menu"], output / "no-follow.png", (752, 637, 835, 677))
    loading = output / "loading.png"
    Image.new("RGB", (1920, 1080)).save(loading)

    spec = importlib.util.spec_from_file_location("main_replay", ROOT / "tools/test-royale-main.py")
    main_replay = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(main_replay)
    replay = main_replay.load("royale_replay", ROOT / "tools/test-royale-replay.py")
    vision = main_replay.load("signin_ocr", ROOT / "tools/test-signin-vision.py")
    native = main_replay.NoAgentReplay(replay, vision, output, provider=1)

    navigation = {node: frames[name] for node, name in NAVIGATION.items()}
    observed_frames = {**navigation, QUEUED: preparing, PREPARING: started,
                       STARTED: frames["mvp"], NEXT: frames["results"], LEAVE: frames["main"],
                       LIMIT: frames["main"]}
    follow_frames = {QUEUED: frames["follow_ready"], PREPARING: frames["follow_target"],
                     STARTED: frames["follow_target"], PICK: frames["follow_target"], CARD: frames["follow_card"],
                     MORE: frames["follow_menu"], FOLLOW: frames["mvp"]}
    tab = "JJC 选择2对2"
    open_arena = "JJC 打开名剑大会"
    passed = 3000
    failed = 4000
    results = []

    def run(label, status, targets, mode="跨服匹配", initial="main", terminal=None,
            limit="打1局", repeat=1, **changes):
        transitions = {node: path if isinstance(path, list) else [path] * repeat
                       for node, path in {**observed_frames, **changes}.items()}
        timed_nodes = (ENTRY, *NAVIGATION, SUBMIT, QUEUED, CONFIRM_ENTRY, PREPARING, STARTED, *FOLLOW_TARGETS,
                       FOLLOW_SKIPPED, NEXT, LEAVE, LIMIT)
        patches = {node: {"timeout": 1000} for node in timed_nodes}
        patches.update({**modes[mode], **rounds[limit]})
        clicks = []
        trace = native.runner.replay(frames[initial], ENTRY, [], patches, transitions,
                                     time_limit=14 * repeat, task_entry=ENTRY, expected_status=status, clicks=clicks)
        assert len(clicks) == len(targets), (label, clicks, trace)
        for (x, y), (left, top, right, bottom) in zip(clicks, targets):
            assert left <= x <= right and top <= y <= bottom, (label, clicks)
        if terminal == RETURNED:
            assert trace[-2:] == [RETURNED, ROUNDS_DONE], (label, trace)
        elif terminal == LIMIT_RETURNED:
            assert trace[-2:] == [LIMIT, LIMIT_RETURNED], (label, trace)
        elif terminal:
            assert trace[-1] == terminal, (label, trace)
        by_action = {SUBMIT: MATCH_TARGETS[mode], CONFIRM_ENTRY: CONFIRM_TARGET,
                     **FOLLOW_TARGETS, NEXT: NEXT_TARGET, LEAVE: LEAVE_TARGET}
        for node, target in by_action.items():
            assert trace.count(node) == targets.count(target), (label, trace)
        results.append({"case": label, "status": status, "trace": trace, "clicks": clicks})
        print(f"PASS: {label}", flush=True)

    try:
        for mode, target in MATCH_TARGETS.items():
            run(mode, passed, [*NAVIGATION_TARGETS, target, *SETTLEMENT_TARGETS],
                mode=mode, terminal=RETURNED, **{SUBMIT: queued})
        submitted = [*NAVIGATION_TARGETS, MATCH_TARGETS["跨服匹配"]]
        full_round = [*submitted, *SETTLEMENT_TARGETS]
        for label, frame in (("取消匹配单独出现", cancel_only), ("预计排队单独出现", estimate_only)):
            run(label, passed, full_round, terminal=RETURNED, **{SUBMIT: frame})
        run("进入名剑大会时已在排队", passed, [*NAVIGATION_TARGETS[:3], *SETTLEMENT_TARGETS],
            terminal=RETURNED, **{open_arena: queued})
        run("点击2对2后已在排队", passed, [*NAVIGATION_TARGETS, *SETTLEMENT_TARGETS],
            terminal=RETURNED, **{tab: queued})
        run("提交后直接看到准备中", passed, full_round, terminal=RETURNED, **{SUBMIT: preparing})
        run("提交后直接看到比赛倒计时", passed, full_round, terminal=RETURNED, **{SUBMIT: started})
        if "match-confirm" in frames:
            dialog = frames["match-confirm"]
            confirmed_round = [*submitted, CONFIRM_TARGET, *SETTLEMENT_TARGETS]
            run("提交后立即匹配成功，从确认进入到结算离场", passed, confirmed_round,
                terminal=RETURNED, **{SUBMIT: dialog, CONFIRM_ENTRY: preparing})
            run("排队后匹配成功，漏过开赛也能结算离场", passed, confirmed_round, terminal=RETURNED,
                **{SUBMIT: queued, QUEUED: dialog, CONFIRM_ENTRY: frames.get("mvp-live", frames["mvp"])})
            run("确认进入后仍在排队，继续观察", passed, confirmed_round, terminal=RETURNED,
                **{SUBMIT: dialog, CONFIRM_ENTRY: queued})
            run("匹配成功弹窗停留时只点击一次确认进入", failed, [*submitted, CONFIRM_TARGET],
                terminal=CONFIRM_ENTRY, **{SUBMIT: dialog, CONFIRM_ENTRY: dialog})
            for label, area in (("缺少匹配成功标题", (761, 413, 1159, 481)),
                                ("缺少确认进入按钮文字", (1185, 778, 1406, 837))):
                incomplete = variant(dialog, output / (label + ".png"), area)
                run(label, failed, submitted, terminal=SUBMIT, **{SUBMIT: incomplete})
        for prior, state in ((QUEUED, "排队"), (PREPARING, "准备")):
            run(f"{state}后未确认开赛，直接处理全场最佳", passed, full_round, terminal=RETURNED,
                **{SUBMIT: queued, prior: frames.get("mvp-live", frames["mvp"])})
            run(f"{state}后未确认开赛，直接处理结算表", passed, [*submitted, LEAVE_TARGET],
                terminal=RETURNED, **{SUBMIT: queued, prior: frames["results"]})
        if "main-ocr-prefix" in frames:
            run("主界面花萼楼 OCR 多出前缀", passed, full_round, initial="main-ocr-prefix",
                terminal=RETURNED, **{SUBMIT: queued})
        run("排队时继续等待", failed, submitted, terminal=QUEUED, **{SUBMIT: queued, QUEUED: queued})
        for label, frame in (("准备中继续等待", preparing), ("只有右上角时钟", no_match_timer),
                             ("没有比分条", no_scoreboard), ("秒数格式无效", wrong_seconds),
                             ("倒计时为零", expired_timer)):
            run(label, failed, submitted, terminal=PREPARING, **{SUBMIT: queued, PREPARING: frame})
        run("名剑币额度归零，关闭面板后确认主界面", passed, NAVIGATION_TARGETS, terminal=LIMIT_RETURNED, **{tab: zero})
        run("额度归零后面板未关闭，等待超时且不报告完成", failed, NAVIGATION_TARGETS,
            terminal=LIMIT, **{tab: zero, LIMIT: zero})
        run("起点为展开的菜单", failed, [], initial="menu")
        for label, frame in (("名剑币数字缺失", no_amount), ("名剑币标签缺失", no_label), ("无法确认2对2", no_2v2)):
            run(label, failed, NAVIGATION_TARGETS, **{tab: frame})
        run("只见跨服按钮时组队选项不提交", failed, NAVIGATION_TARGETS, mode="组队匹配", **{tab: no_team})
        run("提交后未确认排队或入场", failed, submitted)
        run("比赛开始后直接出现结算页", passed, [*submitted, LEAVE_TARGET], terminal=RETURNED,
            **{SUBMIT: queued, STARTED: frames["results"]})
        for label, frame in (("场内缺少目标图标", no_first_target), ("结算前意外看到主界面", frames["main"]),
                             ("缺少全场最佳标题", no_mvp_title), ("缺少结算列标题", no_results_header)):
            run(label, failed, submitted, terminal=FOLLOW_SKIPPED, **{SUBMIT: queued, STARTED: frame})
        run("停留在全场最佳页时下一步仅点一次", failed, [*submitted, NEXT_TARGET], terminal=NEXT,
            **{SUBMIT: queued, NEXT: frames["mvp"]})
        run("全场最佳页之后已回到主界面", passed, [*submitted, NEXT_TARGET], terminal=RETURNED,
            **{SUBMIT: queued, NEXT: frames["main"]})
        run("离开后黑屏加载时尚未完成", failed, full_round, terminal=LEAVE, **{SUBMIT: queued, LEAVE: loading})
        run("离开后只有一个主界面标记", failed, full_round, terminal=LEAVE, **{SUBMIT: queued, LEAVE: no_home_menu})
        run("准备中有第一个图标时继续等待", failed, submitted, terminal=PREPARING,
            **{SUBMIT: queued, QUEUED: frames["follow_ready"], PREPARING: frames["follow_ready"]})
        run("跟随菜单缺少跟随时继续结算", passed,
            [*submitted, FOLLOW_TARGETS[PICK], FOLLOW_TARGETS[CARD], FOLLOW_TARGETS[MORE], *SETTLEMENT_TARGETS],
            terminal=RETURNED, **{**follow_frames, SUBMIT: queued, MORE: no_follow, FOLLOW_SKIPPED: frames["mvp"]})
        run("选择目标后直接出现结算页", passed, [*submitted, FOLLOW_TARGETS[PICK], LEAVE_TARGET],
            terminal=RETURNED, **{**follow_frames, SUBMIT: queued, PICK: frames["results"]})
        group_round = [*NAVIGATION_TARGETS, MATCH_TARGETS["组队匹配"], *FOLLOW_TARGETS.values(), *SETTLEMENT_TARGETS]
        run("固定两局，每局组队并跟随", passed, group_round * 2, mode="组队匹配", limit="打2局", repeat=2,
            terminal=RETURNED, **{**follow_frames, SUBMIT: queued})
        run("固定三局", passed, full_round * 3, limit="打3局", repeat=3, terminal=RETURNED, **{SUBMIT: queued})
        run("打到上限时逐局检查额度", passed, [*full_round, *full_round, *NAVIGATION_TARGETS],
            limit=rounds_option["default_case"], repeat=3, terminal=LIMIT_RETURNED, **{SUBMIT: queued, tab: [cross, cross, zero]})
        run("固定局数遇到额度归零提前结束", passed, [*full_round, *NAVIGATION_TARGETS], limit="打3局", repeat=2,
            terminal=LIMIT_RETURNED, **{SUBMIT: queued, tab: [cross, zero]})
    finally:
        native.close()
        (output / "results.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"PASS: {len(results)} native pipeline cases. Results: {output}")


if __name__ == "__main__":
    main()
