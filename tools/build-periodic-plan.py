"""Build the BJX tasks for a local roster. Credentials stay in accounts.csv.

Pass the unpacked BJX directory, a JSON roster, and the output JSON path.
Each roster entry contains row, role, server and a list of weekly goals
(chivalry, cave or coin). Set daily to false for a weekly-only character.
Each goal carries its target character and server. The output has task
definitions and both phase orders.
"""

import argparse
import json
from copy import deepcopy
from pathlib import Path


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def periodic_action(operation, next_node=None, **params):
    node = {
        "recognition": "DirectHit",
        "action": "Custom",
        "custom_action": "BJX_PERIODIC",
        "custom_action_param": {"operation": operation, **params},
    }
    if next_node:
        node["next"] = [next_node]
    return node


def chivalry_description(project, base):
    order = read_json(project / "scripts/weekly-points/order.json")
    pipeline = read_json(project / "resource/pipeline/weekly_points.json")
    lines = ["本期已有侠行点刷满回执时跳过。待补时从秘境外开始。"]
    stage_nodes = [f"Weekly.{stage['id']}.Enter" for stage in order]
    advance = pipeline["Weekly.Advance"]
    if (base["entry"] != stage_nodes[0] or advance["next"] != stage_nodes + ["Weekly.Finish"]
            or [s["node"] for s in advance["custom_action_param"]["stages"]] != stage_nodes):
        raise ValueError("周刷选本节点与副本清单不一致")
    group = None
    for index, stage in enumerate(order, 1):
        prefix = f"Weekly.{stage['id']}."
        node = pipeline[prefix + "Enter"]
        heading = "协助补点" if stage.get("promptAt") else "自动路线"
        if group != heading:
            lines.extend(["", f"**{heading}**", ""])
            group = heading
        if stage.get("native"):
            line = stage["title"]
            entry, = node["next"]
        else:
            params = node["custom_action_param"]
            encounter = params["encounter"]
            actions = (item.get("custom_action_param", {}) for name, item in pipeline.items() if name.startswith(prefix))
            fights = sorted((a for a in actions if a.get("encounter_op") in ("DungeonBoss", "DungeonVictory")),
                            key=lambda a: a["encounter"]["cleared"])
            bosses = " → ".join(a["encounter"]["boss"] for a in fights)
            line = f"**{encounter['dungeon']}**　{bosses}（目标 {stage['to']}/{encounter['total']}）"
            first_progress = fights[0]["encounter"]["cleared"]
            if first_progress:
                line += f"　从 {first_progress}/{encounter['total']} 接续。"
            if stage.get("promptAt"):
                prompt = pipeline[prefix + stage["promptAt"]]["focus"]["Node.Action.Starting"]
                line += "　" + prompt
            if all(a["encounter_op"] == "DungeonVictory" for a in fights):
                line += "玩家开战，BJX 观察首领血量和通关进度。"
            entry, = pipeline[prefix + "Exit"]["next"]
        if entry != "Weekly.Advance":
            raise ValueError("周刷退本后须按剩余额度选择下一段")
        lines.append(f"{index}. {line}")
    lines.append("周剩 1 至 260 点时，优先比较尚未尝试且有实测耗时的自动单首领路线，预计收益最多计入剩余额度。")
    lines.extend(["", "本内进度已达到本段目标时跳过已完成的首领。退本后复查本周剩余额度，归零即结束并记完成。走完清单仍有额度时结束本轮，保留待补。"])
    return "\n".join(lines)


def cave_description(base):
    nodes = base["pipeline_override"]
    entry = nodes[base["entry"]]["custom_action_param"]["encounter"]
    actions = (n.get("custom_action_param", {}) for n in nodes.values())
    bosses = sorted((action["encounter"] for action in actions if action.get("encounter_op") == "DungeonBoss"),
                    key=lambda boss: boss["cleared"])
    total = entry["total"]
    intro = "本期已有全通回执时跳过。待补时按本内进度接续。"
    if entry.get("allow_zero_weekly"):
        intro += "侠行点剩余额度为零也可继续。"
    lines = [intro, "", f"**{entry['dungeon']} · 首领顺序（开战前进度）**", ""]
    for index, boss in enumerate(bosses, 1):
        lines.append(f"{index}. **{boss['boss']}**　{boss['cleared']}/{boss['total']}")
    lines.extend(["", f"{total}/{total} 后等待末段剧情，核实宝箱与拾取结果，确认同角色退本并复查额度后写全通回执。"])
    return "\n".join(lines)


def build_plan(project, roster):
    if not roster or len({a["row"] for a in roster}) != len(roster):
        raise ValueError("角色名单不能为空，账号表行号必须唯一")
    if len({(a["server"], a["role"]) for a in roster}) != len(roster):
        raise ValueError("同区服的同一角色只能配置一次")
    if any(not isinstance(a.get("daily", True), bool) for a in roster):
        raise ValueError("daily 必须为 true 或 false")
    group = [{"server": a["server"], "role": a["role"]} for a in roster if a.get("daily", True)]
    tasks = {}
    interface = read_json(project / "interface.json")
    for src in [interface, *(read_json(project / p) for p in interface.get("import", []) if (project / p).is_file())]:
        for t in src.get("task", []):
            tasks.setdefault(t["name"], t)
    bases = {"chivalry": "每周刷侠行点", "cave": "BJXMarket.yizhiku-complete", "coin": "单人吃鸡刷币"}
    labels = {"chivalry": "刷侠义", "cave": "一之窟全通", "coin": "刷吃鸡代币"}
    result = {"task": [], "daily": [], "weekly": []}
    descriptions = {}
    for actor in roster:
        row, role, goals = actor["row"], actor["role"], actor["weekly"]
        if not isinstance(row, int) or not 1 <= row <= 10000 or not role.strip() or not actor["server"].strip():
            raise ValueError("请填写有效的行号、区服和角色")
        if len(set(goals)) != len(goals) or any(g not in bases for g in goals):
            raise ValueError("周常目标无效或重复")
        daily = ["daily"] if actor.get("daily", True) else []
        for phase, kinds in (("daily", daily), ("weekly", goals)):
            if not kinds:
                continue
            scope = {"row": row, "role": role, "server": actor["server"]}
            if phase == "weekly" and group:
                scope["daily_group"] = group
            names = []
            def add(step, label, base, entry, overrides):
                name = f"BJXPlan.{phase}.{row}.{step}"
                task = {"name": name, "entry": name, "label": label + " · " + role, "default_check": False}
                if step in descriptions:
                    task["description"] = descriptions[step]
                task["pipeline_override"] = {**deepcopy(base.get("pipeline_override", {})), **overrides, name: entry}
                if base.get("option"):
                    task["option"] = base["option"]
                result["task"].append(task)
                names.append(name)

            for kind in kinds:
                if kind == "daily":
                    done = "BJXPlan.DailyDone"
                    add(kind, "签到与茶饼", tasks["喝茶饼"], periodic_action("begin", "签到", kind=kind, **scope),
                        {"签到": {"next": ["喝茶饼"]}, "茶饼返回主界面": {"next": [done]},
                         done: periodic_action("day-done")})
                else:
                    base = tasks[bases[kind]]
                    if kind not in descriptions:
                        if kind == "chivalry" and base["entry"].startswith("Weekly."):
                            descriptions[kind] = chivalry_description(project, base)
                        elif kind == "cave" and base["entry"] in base.get("pipeline_override", {}):
                            descriptions[kind] = cave_description(base)
                    overrides = {}
                    if kind == "coin":
                        done = "BJXPlan.CoinZero"
                        overrides = {"本周已满": {"next": [done], "on_error": [done]},
                                     done: periodic_action("coin-zero", "关闭绝境")}
                    add(kind, labels[kind], base, periodic_action("begin", base["entry"], kind=kind, **scope), overrides)
            result[phase].append({"row": row, "role": role, "tasks": names})
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("roster", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.write_text(json.dumps(build_plan(args.project, read_json(args.roster)), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
