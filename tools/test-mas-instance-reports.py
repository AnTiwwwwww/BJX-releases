"""Run with the MAS backend Python. Replace the transport with an in-memory recipient."""

import asyncio
import json
import sys
import tempfile
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock, patch

sys.path.insert(0, str(Path(sys.argv[1]).resolve()))
from app.task.MaaFW.tools.embedded import instance_reports as adapter
from app.task.MaaFW.tools.embedded.runner_task import MaaFWPluginAutoProxyTask
from app.models.notification.channel import ChannelTarget, DeliveryChannel, DispatchResult, NotifyTarget
from app.core.notify.formats.maafw.ledger import MaaFWNotificationLedger


async def run(root):
    project = Path(__file__).resolve().parents[1]
    ledger = MaaFWNotificationLedger(root / "claims.db")
    def runner(folder):
        instance = adapter.InstanceReports(folder, None, None)
        instance.ledger = ledger
        return instance
    def covered(reports):
        task = SimpleNamespace(instance_reports=reports, missing_task_names=[], _run_record=SimpleNamespace(current=None))
        return MaaFWPluginAutoProxyTask.instance_report_covers_result(task)
    def line(key, state, title="云雪河 · 一之窟", body="用时 5分20秒\n掉落：金 ×10、装备（数量待核）"):
        return "[Agent:bjx-royale-clock] MAS_INSTANCE_REPORT " + json.dumps(
            dict(v=1, id=key, state=state, title=title, text=body), ensure_ascii=False)
    pairs = tuple((DeliveryChannel(key, None), ChannelTarget(id=key, label=key))
                  for key in (adapter.CHANNEL, "email"))
    both = NotifyTarget(channels=pairs)
    assert [p[0].key for p in adapter.select_channels([both], instance=False)[0].channels] == ["email"]
    delivered = AsyncMock(return_value=DispatchResult(attempted=1, succeeded=("QQ",)))
    with (patch.object(adapter.Notify, "statistic_targets", return_value=[both]),
          patch.object(adapter.Notify, "global_target", return_value=both),
          patch.object(adapter.Notify, "prepare_task_report", return_value=SimpleNamespace(should_send=lambda **kw: False)),
          patch.object(adapter.Notify, "dispatch", delivered)):
        a = runner(project)
        key, other = "1"*32, "2"*32
        for _ in range(15):
            a.observe(line(key, "open"), "一之窟")
        a.observe("世界[12:15:40] "+line(key, "finished"))
        a.observe(line(key, "wrong"))
        await asyncio.sleep(0)
        assert delivered.await_count == 0
        a.observe(line(key, "finished"), "一之窟")
        a.observe(line(key, "finished"))
        await a.finish()
        assert delivered.await_count == 1 and a.tasks == {"一之窟"}
        message, targets = delivered.await_args.args
        assert message.title.endswith("结束") and "掉落" in message.text and not message.images
        assert all(p[0].key == adapter.CHANNEL for t in targets for p in t.channels)
        b = runner(project)
        b.observe(line(key, "finished"))
        b.observe(line(other, "open", title="五包橘子 · 一之窟"))
        await b.finish()
        await b.finish()
        assert delivered.await_count == 2
        assert covered(b)
        assert delivered.await_args.args[0].title == "五包橘子 · 一之窟 · 中止"
        retry = runner(project)
        retry.observe(line("3"*32, "open"))
        retry.observe(line("3"*32, "stopped"))
        retry.observe(line("4"*32, "open"))
        retry.observe(line("4"*32, "finished"))
        await retry.finish()
        assert delivered.await_count == 3 and delivered.await_args.args[0].title.endswith("结束")
        c = runner(root)
        c.observe(line("3"*32, "finished"))
        await c.finish()
        assert delivered.await_count == 3
        failure_key = "5"*32
        delivered.return_value = DispatchResult(attempted=1, failed=("QQ",))
        failed = runner(project)
        failed.observe(line(failure_key, "finished"))
        await failed.finish()
        assert not covered(failed) and ledger.status("maafw:instance:qq:" + failure_key) == "failed"
        delivered.return_value = DispatchResult(attempted=1, succeeded=("QQ",))
        retried = runner(project)
        retried.observe(line(failure_key, "finished"))
        await retried.finish()
        assert covered(retried) and delivered.await_count == 5
        already_sent = runner(project)
        already_sent.observe(line(failure_key, "finished"))
        await already_sent.finish()
        assert covered(already_sent) and delivered.await_count == 5
    print("PASS progress, restart, duplicate finish, disabled project and QQ failure fallback")


with tempfile.TemporaryDirectory() as folder:
    asyncio.run(run(Path(folder)))
