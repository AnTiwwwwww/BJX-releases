import json
import runpy
import tempfile
import unittest
from pathlib import Path


build_plan = runpy.run_path(str(Path(__file__).with_name("build-periodic-plan.py")))["build_plan"]


class PeriodicPlanTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.project = Path(folder.name)
        bases = ["喝茶饼", "每周刷侠行点", "BJXMarket.yizhiku-complete", "单人吃鸡刷币"]
        tasks = [{"name": name, "entry": name} for name in bases]
        (self.project / "interface.json").write_text(json.dumps({"task": tasks}), encoding="utf-8")
        self.roster = [
            {"row": row, "role": f"角色{row}", "server": "测试服", "weekly": ["cave" if row == 6 else "coin"]}
            for row in range(1, 8)
        ]

    def weekly_entries(self, plan):
        return [t["pipeline_override"][t["entry"]]["custom_action_param"]
                for t in plan["task"] if t["name"].startswith("BJXPlan.weekly.")]

    def test_empty_and_manual_weekly_goals_leave_only_active_tasks(self):
        for actor, goals in zip(self.roster, [[], ["chivalry"], ["chivalry"], ["chivalry"], ["chivalry"], ["cave"], []]):
            actor["weekly"] = goals
            actor["daily"] = actor["row"] <= 5
        plan = build_plan(self.project, self.roster)
        self.assertEqual([a["row"] for a in plan["daily"]], [1, 2, 3, 4, 5])
        self.assertEqual([a["row"] for a in plan["weekly"]], [2, 3, 4, 5, 6])
        self.assertEqual(plan["weekly"][3]["tasks"], ["BJXPlan.weekly.5.chivalry"])
        self.assertTrue(all("coin" not in entry["kind"] for entry in self.weekly_entries(plan)))

    def test_weekly_only_excluded_from_every_daily_gate(self):
        original = build_plan(self.project, self.roster)
        self.assertEqual([r["row"] for r in original["daily"]], list(range(1, 8)))
        for actor in self.roster[5:]:
            actor["daily"] = False
        plan = build_plan(self.project, self.roster)
        self.assertEqual([r["row"] for r in plan["daily"]], list(range(1, 6)))
        self.assertEqual(original["weekly"], plan["weekly"])
        self.assertFalse(any(t["name"].startswith(("BJXPlan.daily.6.", "BJXPlan.daily.7.")) for t in plan["task"]))
        group = [{"role": a["role"], "server": a["server"]} for a in self.roster[:5]]
        for entry in self.weekly_entries(plan):
            self.assertEqual(entry["daily_group"], group)

    def test_all_weekly_only_needs_no_daily_receipt(self):
        for actor in self.roster:
            actor["daily"] = False
        plan = build_plan(self.project, self.roster)
        self.assertEqual(plan["daily"], [])
        self.assertEqual(len(plan["weekly"]), 7)
        self.assertTrue(all("daily_group" not in e for e in self.weekly_entries(plan)))

    def test_each_goal_checks_its_own_character_and_keeps_its_task_id(self):
        self.roster[0]["weekly"] = ["cave", "coin"]
        self.roster[1].update(role=self.roster[0]["role"], server="另一区服", weekly=[])
        plan = build_plan(self.project, self.roster[:2])
        self.assertEqual(plan["weekly"][0]["tasks"], ["BJXPlan.weekly.1.cave", "BJXPlan.weekly.1.coin"])
        self.assertEqual([a["tasks"] for a in plan["daily"]], [["BJXPlan.daily.1.daily"], ["BJXPlan.daily.2.daily"]])
        self.assertEqual(len(plan["task"]), 4)
        for task in plan["task"]:
            _, phase, row, kind = task["name"].split(".")
            actor = self.roster[int(row) - 1]
            entry = task["pipeline_override"][task["entry"]]
            self.assertEqual(entry["custom_action"], "BJX_PERIODIC")
            params = entry["custom_action_param"]
            self.assertEqual(params["operation"], "begin")
            self.assertEqual(params["kind"], kind)
            self.assertEqual((params["row"], params["role"], params["server"]),
                             (actor["row"], actor["role"], actor["server"]))
            self.assertEqual("daily_group" in params, phase == "weekly")

    def test_combined_cards_preserve_options_and_completion_nodes(self):
        catalog = json.loads((self.project / "interface.json").read_text(encoding="utf-8"))
        tea, _, _, coin = catalog["task"]
        tea["option"] = ["喝茶饼选项", "饮茶侠客优先顺序"]
        coin["pipeline_override"] = {"吃鸡配置": {"custom_action_param": {"rounds": 3}}}
        (self.project / "interface.json").write_text(json.dumps(catalog), encoding="utf-8")
        plan = build_plan(self.project, self.roster[:1])
        daily, weekly = plan["task"]
        self.assertEqual(daily["option"], tea["option"])
        nodes = daily["pipeline_override"]
        self.assertEqual(nodes[daily["entry"]]["next"], ["签到"])
        self.assertEqual(nodes["签到"]["next"], ["喝茶饼"])
        done, = nodes["茶饼返回主界面"]["next"]
        self.assertEqual(nodes[done]["custom_action_param"]["operation"], "day-done")
        nodes = weekly["pipeline_override"]
        self.assertEqual(nodes[weekly["entry"]]["next"], [coin["entry"]])
        self.assertEqual(nodes["吃鸡配置"], coin["pipeline_override"]["吃鸡配置"])
        done, = nodes["本周已满"]["next"]
        self.assertEqual(nodes[done]["custom_action_param"]["operation"], "coin-zero")
        self.assertEqual(nodes[done]["next"], ["关闭绝境"])

    def test_weekly_cards_describe_the_shipped_routes_in_play_order(self):
        project = Path(__file__).resolve().parents[1]
        self.roster[0].update(daily=False, weekly=["chivalry", "cave"])
        chivalry, cave = build_plan(project, self.roster[:1])["task"]
        text = chivalry["description"]
        automatic, assisted = text.split("**协助补点**")
        self.assertEqual(len([s for s in automatic.splitlines() if ". " in s]), 11)
        self.assertEqual(len([s for s in assisted.splitlines() if ". " in s]), 4)
        self.assertIn("**太极宫**　马英俊 → 许灵素 → 侯青（目标 3/6）", automatic)
        self.assertIn("**九老洞**　魏华 → 钟不归 → 岑伤（目标 3/6）", automatic)
        self.assertIn("**敖龙岛**　铁黎 → 陈徽 → 藤原武裔", automatic)
        self.assertIn("**阆风悬城**　笑妆娘（目标 3/7）　从 2/7 接续。", automatic)
        self.assertIn("雷域大泽 · 巨型尖吻凤", automatic)
        self.assertIn("**一之窟**　骆耀阳 → 韦柔丝 → 宋泉（目标 6/9）", automatic)
        self.assertIn("在汐月滩召满九位侠客", assisted)
        self.assertIn("**白帝江关**　罗芬", assisted)
        self.assertEqual(assisted.count("玩家开战，BJX 观察首领血量和通关进度"), 1)
        self.assertIn("归零即结束", text)
        bosses = [s for s in cave["description"].splitlines() if ". " in s]
        self.assertEqual(bosses, [
            "1. **骆耀阳**　0/9", "2. **韦柔丝**　3/9", "3. **宋泉**　5/9",
            "4. **伍靖远**　6/9", "5. **苏什**　7/9", "6. **芭德**　8/9",
        ])
        self.assertIn("9/9 后等待末段剧情", cave["description"])
        self.assertIn("侠行点剩余额度为零也可继续", cave["description"])

    def test_validate_weekly_only_identities_and_daily_flag(self):
        self.roster[-1].update(daily=False, role=self.roster[0]["role"])
        with self.assertRaisesRegex(ValueError, "角色只能配置一次"):
            build_plan(self.project, self.roster)
        self.roster[-1].update(role="角色7", daily="false")
        with self.assertRaisesRegex(ValueError, "daily"):
            build_plan(self.project, self.roster)


if __name__ == "__main__":
    unittest.main()
