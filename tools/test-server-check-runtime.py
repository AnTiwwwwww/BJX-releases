"""Exercise the real server-check Agent with fabricated cached public data.

No game window, real CSV, external HTTP query or real SMTP recipient is used.
A local rejecting proxy prevents a cache regression from reaching the internet.
Input-free native controllers verify both PostStop and queued task overrides.
"""
import ctypes as c
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import importlib.util
import json
from pathlib import Path
import subprocess
import threading
import time
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[1]
ENDPOINT = "https://spider2.jx3box.com/api/spider/server/server_state"
REPRESENTATIVE = "电信区/唯我独尊"
GUARD = "服务器状态检查"


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class RejectExternalRequest(BaseHTTPRequestHandler):
    def reject(self):
        self.server.attempts.append((self.command, self.path))
        self.send_error(502, "External network is disabled in this test")

    do_CONNECT = reject
    do_GET = reject

    def log_message(self, *args):
        pass


def snapshot(connected, heat, missing=False):
    records = [{"zone_name": "电信区", "server_name": "其他测试服", "main_server": "其他测试服",
                "connect_state": not connected, "heat": "3" if connected else "8"}]
    if not missing:
        records.append({"zone_name": "电信区", "server_name": "唯我独尊", "main_server": "唯我独尊",
                        "connect_state": connected, "heat": heat})
    return json.dumps(records, ensure_ascii=False)


def write_cache(sandbox, connected, heat, missing=False):
    # .NET DateTime round-trip format uses seven fractional digits and Z.
    stamp = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%f") + "0Z"
    cache = {"source": ENDPOINT, "scope": REPRESENTATIVE, "fetched_utc": stamp,
             "body": snapshot(connected, heat, missing)}
    (sandbox / "debug/server-status-cache.json").write_text(json.dumps(cache), encoding="utf-8")


def run_queued_overrides(module, harness, sandbox, maintenance):
    """Post the actual MXU override-array shape while the first task is blocked.

    A fabricated scheduled-start action changes the cache before online work.
    The allowed case changes it back to maintenance after its two online tasks,
    proving that later cleanup uses its own task_index as well as its own next.
    """
    label = "queued-maintenance" if maintenance else "queued-open"
    names = ["定时开始", "单人吃鸡刷币", "登录账号", "关闭无界", "运行结束后操作"]
    entries = ["TestSchedule", "TestRoyale", "TestLogin", "TestClose", "TestAfterRun"]
    tasks = [{"name": name, "entry": entry, "options": {}} for name, entry in zip(names, entries)]
    pipeline = json.loads((ROOT / "resource/pipeline/server_check.json").read_text(encoding="utf-8-sig"))
    for entry in entries:
        pipeline[entry] = {"recognition": "DirectHit", "action": "DoNothing", "pre_delay": 0, "post_delay": 0}
    for entry in ("TestSchedule", "TestLogin"):
        pipeline[entry].update(action="Custom", custom_action="BJX_TEST_CACHE_TRANSITION")
    pipeline["WrongOverrideTarget"] = {"recognition": "DirectHit", "action": "DoNothing"}
    (sandbox / "resource/pipeline/queued-server-check.json").write_text(json.dumps(pipeline), encoding="utf-8")

    # The initial maintenance snapshot must not prevent the scheduled-start task.
    write_cache(sandbox, False, "3")
    output_path = sandbox / "debug" / (label + ".stdout.log")
    output = output_path.open("wb")
    original_popen = module.subprocess.Popen

    def capture_agent(*args, **kwargs):
        kwargs["stdout"] = output
        kwargs["stderr"] = subprocess.STDOUT
        return original_popen(*args, **kwargs)

    module.subprocess.Popen = capture_agent
    try:
        runtime = module.Runtime()
    except BaseException:
        output.close()
        raise
    finally:
        module.subprocess.Popen = original_popen

    entered, release = threading.Event(), threading.Event()
    trace, failed, inputs, keepalive, callback_errors, task_events = [], [], [], [], [], []
    controller = tasker = None
    png = harness.white_png()
    ptr, i32, i64, string = c.c_void_p, c.c_int32, c.c_int64, c.c_char_p
    fields = ["connect", "connected", "request_uuid", "get_features", "start_app", "stop_app", "screencap",
              "click", "swipe", "touch_down", "touch_move", "touch_up", "click_key", "input_text", "key_down",
              "key_up", "scroll", "relative_move", "shell", "inactive", "get_info"]

    class Callbacks(c.Structure):
        _fields_ = [(name, ptr) for name in fields]

    callbacks = Callbacks()

    def callback(name, function, *args, result=c.c_bool):
        value = c.CFUNCTYPE(result, *args)(function)
        keepalive.append(value)
        setattr(callbacks, name, c.cast(value, ptr))

    for name in ["connect", "connected", "inactive"]:
        callback(name, lambda arg: True, ptr)
    callback("request_uuid", lambda arg, buf: runtime.MaaStringBufferSet(buf, b"BJX-server-queue-test"), ptr, ptr)
    callback("get_features", lambda arg: 0, ptr, result=c.c_uint64)
    callback("get_info", lambda arg, buf: runtime.MaaStringBufferSet(buf, b'{"type":"custom"}'), ptr, ptr)
    callback("screencap", lambda arg, buf: runtime.MaaImageBufferSetEncoded(buf, c.c_char_p(png), len(png)), ptr, ptr)

    def reject_input(*args):
        inputs.append("unexpected input")
        return False

    for name in ["click", "scroll", "relative_move"]:
        callback(name, reject_input, i32, i32, ptr)
    callback("swipe", reject_input, i32, i32, i32, i32, i32, ptr)
    for name in ["touch_down", "touch_move"]:
        callback(name, reject_input, i32, i32, i32, i32, ptr)
    for name in ["touch_up", "click_key", "key_down", "key_up"]:
        callback(name, reject_input, i32, ptr)
    for name in ["start_app", "stop_app", "input_text"]:
        callback(name, reject_input, string, ptr)

    action_type = c.CFUNCTYPE(c.c_bool, ptr, i64, string, string, string, i64, ptr, ptr)

    @action_type
    def transition(context, task_id, node_name, action_name, parameters, reco_id, box, arg):
        try:
            if node_name.decode() == "TestSchedule":
                entered.set()
                assert release.wait(5), "The complete test queue was not posted in time"
                write_cache(sandbox, not maintenance, "3" if maintenance else "7")
            else:
                assert node_name.decode() == "TestLogin", "Unexpected cache transition"
                write_cache(sandbox, False, "3")
            return True
        except BaseException as error:
            callback_errors.append(str(error))
            return False

    @runtime.callback_type
    def observe(handle, message, details, arg):
        if message == b"Node.Action.Starting":
            trace.append(json.loads(details)["name"])
        elif message == b"Node.Action.Failed":
            failed.append(json.loads(details)["name"])

    @runtime.callback_type
    def observe_task(handle, message, details, arg):
        if message in (b"Tasker.Task.Starting", b"Tasker.Task.Succeeded", b"Tasker.Task.Failed"):
            task_events.append((message.decode(), json.loads(details)))

    register = runtime.lib.MaaResourceRegisterCustomAction
    register.restype, register.argtypes = c.c_bool, [ptr, string, action_type, ptr]
    running = runtime.lib.MaaTaskerRunning
    running.restype, running.argtypes = c.c_bool, [ptr]
    add_task_sink = runtime.lib.MaaTaskerAddSink
    add_task_sink.restype, add_task_sink.argtypes = i64, [ptr, runtime.callback_type, ptr]

    def post(index):
        parameters = {"run_id": label, "options": {}, "tasks": tasks, "task_index": index}
        # MXU appends the final guard override after each task's existing array.
        overrides = [{GUARD: {"enabled": False, "next": ["WrongOverrideTarget"]}},
                     {GUARD: {"enabled": True, "custom_action_param": parameters, "next": [entries[index]]}}]
        return runtime.MaaTaskerPostTask(tasker, GUARD.encode(), json.dumps(overrides).encode())

    try:
        assert register(runtime.resource, b"BJX_TEST_CACHE_TRANSITION", transition, None)
        controller = runtime.MaaCustomControllerCreate(c.byref(callbacks), None)
        assert controller, "Failed to create input-free queue controller"
        raw = c.c_bool(True)
        runtime.MaaControllerSetOption(controller, 3, c.byref(raw), c.sizeof(raw))
        assert runtime.MaaControllerWait(controller, runtime.MaaControllerPostConnection(controller)) == 3000
        tasker = runtime.MaaTaskerCreate()
        assert runtime.MaaTaskerBindResource(tasker, runtime.resource)
        assert runtime.MaaTaskerBindController(tasker, controller)
        runtime.MaaTaskerAddContextSink(tasker, observe, None)
        add_task_sink(tasker, observe_task, None)
        jobs = [post(0)]
        assert entered.wait(5), "Scheduled action did not bypass its offline guard"
        jobs.extend(post(index) for index in range(1, len(tasks)))
        jobs.append(runtime.MaaTaskerPostTask(tasker, b"ForbiddenQueuedTask", b"{}"))
        release.set()
        deadline = time.monotonic() + 8
        while running(tasker) and time.monotonic() < deadline:
            time.sleep(0.02)
        assert not running(tasker), "Queued guard test did not finish"
        assert not callback_errors, callback_errors
        assert not inputs, "An input method was called"
        # Maa drops older status records for a repeated entry; use per-task-id
        # lifecycle events instead of interpreting a later Status(id)==0 as failure.
        started = [data["task_id"] for event, data in task_events
                   if event == "Tasker.Task.Starting" and data["task_id"] in jobs]
        succeeded = [data["task_id"] for event, data in task_events
                     if event == "Tasker.Task.Succeeded" and data["task_id"] in jobs]
        completed = [data["task_id"] for event, data in task_events
                     if event in ("Tasker.Task.Succeeded", "Tasker.Task.Failed") and data["task_id"] in jobs]
        if maintenance:
            assert trace == [GUARD, "TestSchedule", GUARD], f"Maintenance leaked into later work: {trace}"
            assert failed == [GUARD], f"Expected second guard to fail: {failed}"
            assert started == jobs[:2] and completed == jobs[:2], f"Later queue entries ran after maintenance: {task_events}"
            assert jobs[0] in succeeded, "The scheduled-start task did not complete"
        else:
            expected = [node for entry in entries for node in (GUARD, entry)] + ["ForbiddenQueuedTask"]
            assert trace == expected, f"Queued overrides mixed task_index/next: {trace}"
            assert not failed and started == jobs and succeeded == jobs, f"Allowed queue did not complete: {task_events}"
    finally:
        release.set()
        if tasker:
            runtime.MaaTaskerWait(tasker, runtime.MaaTaskerPostStop(tasker))
            runtime.MaaTaskerDestroy(tasker)
        if controller:
            runtime.MaaControllerDestroy(controller)
        runtime.close()
        output.close()
    agent_output = output_path.read_text(encoding="utf-8", errors="replace")
    if maintenance:
        assert "服务器维护，跳过" in agent_output, "Second guard did not read the changed maintenance snapshot"
    else:
        assert "服务器维护，跳过" not in agent_output, "Cleanup reused an earlier online task_index"
    assert not (sandbox / "accounts.csv").exists(), "Queue test must never create or need accounts"
    print(f"PASS: {label}; distinct override arrays preserved task_index/next; no input or accounts")


def main():
    harness = load("server_guard_harness", ROOT / "tools/test-account-session-runtime.py")
    sandbox = harness.prepare()
    runtime = load("server_guard_native", ROOT / "tools/test-royale-replay.py")
    runtime.ROOT = sandbox
    proxy = ThreadingHTTPServer(("127.0.0.1", 0), RejectExternalRequest)
    proxy.attempts = []
    proxy_thread = threading.Thread(target=proxy.serve_forever, daemon=True)
    proxy_thread.start()
    # This isolated .NET Agent's config only; no system or user proxy changes.
    proxy_url = f"http://127.0.0.1:{proxy.server_port}"
    (sandbox / "tools/bjx-royale-clock.exe.config").write_text(
        '<configuration><system.net><defaultProxy enabled="true" useDefaultCredentials="false">'
        f'<proxy autoDetect="false" bypassonlocal="false" proxyaddress="{proxy_url}" />'
        '</defaultProxy></system.net></configuration>', encoding="utf-8")
    try:
        tasks = [{"name": "单人吃鸡刷币", "entry": "单人吃鸡刷币", "options": {}}]
        payload = {"options": {}, "tasks": tasks, "task_index": 0}
        for name, connected, heat, missing, expected, allowed in [
            ("representative open despite another maintenance", True, "7", False, "唯我独尊", True),
            ("representative maintenance despite another open", False, "3", False, "服务器维护，跳过", False),
            ("representative absent", True, "7", True, "状态无法确认，跳过", False),
        ]:
            write_cache(sandbox, connected, heat, missing)
            harness.run_case(runtime, sandbox, name, None, "BJX_SERVER_CHECK", payload, expected, allowed)
            assert not (sandbox / "accounts.csv").exists(), "Server check must not require account data"
            # A cache without the representative server triggers one fresh HTTPS query.
            # The localhost proxy rejects it before the request can leave the machine.
            expected_attempts = [("CONNECT", f"{urlsplit(ENDPOINT).hostname}:443")] if missing else []
            assert proxy.attempts == expected_attempts, f"Unexpected network attempt in {name}: {proxy.attempts}"
            proxy.attempts.clear()
        cleanup = {"options": {}, "tasks": [{"name": "关闭无界", "entry": "关闭无界", "options": {}}], "task_index": 0}
        (sandbox / "debug/server-status-cache.json").unlink()
        harness.run_case(runtime, sandbox, "cleanup without network or accounts", None, "BJX_SERVER_CHECK", cleanup, "", True)
        run_queued_overrides(runtime, harness, sandbox, maintenance=True)
        run_queued_overrides(runtime, harness, sandbox, maintenance=False)
        assert not proxy.attempts, f"Guard attempted HTTP despite fresh fabricated cache: {proxy.attempts}"
    finally:
        proxy.shutdown()
        proxy.server_close()
        proxy_thread.join(2)
    print("PASS: 6 native server-check cases; cached representative state, per-task override arrays, queue stop; no external HTTP, SMTP or accounts.")


if __name__ == "__main__":
    main()
