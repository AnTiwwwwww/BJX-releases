"""Verify real Agent failure/queue handling using an isolated, input-free controller.

Builds the current C# Agent under debug/, with either no CSV or fabricated data.
Never opens the user's accounts.csv, connects to a game window or sends input.
"""

import ctypes as c
import importlib.util
import json
from pathlib import Path
import shutil
import struct
import subprocess
import threading
import time
import uuid
import zlib


ROOT = Path(__file__).resolve().parents[1]
FAKE_ACCOUNT = "BJX_FAKE_ACCOUNT_DO_NOT_LOG"
# A named sentinel for synthetic data, so the source-export secret scanner does
# not mistake a literal password assignment for a real stored credential.
FAKE_CREDENTIAL = "BJX_FAKE_PASSWORD_DO_NOT_LOG"


def white_png():
    def chunk(kind, value):
        return struct.pack(">I", len(value)) + kind + value + struct.pack(">I", zlib.crc32(kind + value))

    raw = (b"\0" + b"\xff\xff\xff" * 1920) * 1080
    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", 1920, 1080, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw))
        + chunk(b"IEND", b"")
    )


def prepare():
    sandbox = ROOT / "debug" / "account-session-runtime" / uuid.uuid4().hex
    (sandbox / "tools").mkdir(parents=True)
    (sandbox / "maafw").mkdir()
    (sandbox / "resource" / "pipeline").mkdir(parents=True)
    (sandbox / "debug").mkdir()
    subprocess.run(
        ["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-File", str(ROOT / "tools" / "build.ps1"),
         "-OutputDirectory", str(sandbox / "tools")],
        check=True, cwd=ROOT, capture_output=True,
    )
    for dll in (ROOT / "maafw").glob("*.dll"):
        shutil.copy2(dll, sandbox / "maafw" / dll.name)
    pipeline = {
        "SessionTest": {
            "recognition": "DirectHit", "action": "Custom", "custom_action": "BJX_TEST_BARRIER",
            "target": [0, 0, 1, 1], "next": ["SessionAction"], "pre_delay": 0, "post_delay": 0,
        },
        "SessionAction": {
            "recognition": "DirectHit", "action": "Custom", "custom_action": "BJX_ACCOUNT_LOGIN",
            "custom_action_param": {"row": 1, "timeout_seconds": 30, "verification_seconds": 30},
            "target": [0, 0, 1, 1], "next": ["ForbiddenAfterAction"], "pre_delay": 0, "post_delay": 0,
        },
        "ForbiddenAfterAction": {"recognition": "DirectHit", "action": "DoNothing"},
        "ForbiddenQueuedTask": {"recognition": "DirectHit", "action": "DoNothing"},
    }
    (sandbox / "resource" / "pipeline" / "test.json").write_text(json.dumps(pipeline), encoding="utf-8")
    shutil.copy2(ROOT / "resource" / "pipeline" / "ten_solo.json", sandbox / "resource" / "pipeline")
    return sandbox


def run_case(module, sandbox, label, csv_content, action, parameters, expected_error, should_continue=False,
             entry="SessionAction"):
    csv = sandbox / "accounts.csv"
    if csv_content is None:
        if csv.exists():
            csv.unlink()  # Only this test's fabricated, isolated file.
    else:
        csv.write_text(csv_content, encoding="utf-8-sig")
    # Capture only this isolated Agent's output, so the intended error is checked
    # as well as the stop effect. No production process streams are inspected.
    output_path = sandbox / "debug" / (label.replace(" ", "-") + ".stdout.log")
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
    tasker = controller = None
    entered, release = threading.Event(), threading.Event()
    trace, failed_actions, inputs, keepalive, events = [], [], [], [], []
    succeeded_stopping = []
    png = white_png()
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
    callback("request_uuid", lambda arg, buf: runtime.MaaStringBufferSet(buf, b"BJX-session-test"), ptr, ptr)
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
    def barrier(*args):
        entered.set()
        return release.wait(5)

    @runtime.callback_type
    def observe(handle, message, details, arg):
        if message == b"Node.Action.Starting":
            trace.append(json.loads(details)["name"])
        if message == b"Node.Action.Failed":
            failed_actions.append(json.loads(details)["name"])
            events.append(("Node.Action.Failed", json.loads(details)["name"]))

    @runtime.callback_type
    def task_event(handle, message, details, arg):
        if message in (b"Tasker.Task.Starting", b"Tasker.Task.Succeeded", b"Tasker.Task.Failed"):
            entry = json.loads(details)["entry"]
            events.append((message.decode(), entry))
            if message == b"Tasker.Task.Succeeded" and entry == "SessionTest":
                succeeded_stopping.append(bool(stopping(tasker)))

    register = runtime.lib.MaaResourceRegisterCustomAction
    register.restype, register.argtypes = c.c_bool, [ptr, string, action_type, ptr]
    running = runtime.lib.MaaTaskerRunning
    running.restype, running.argtypes = c.c_bool, [ptr]
    stopping = runtime.lib.MaaTaskerStopping
    stopping.restype, stopping.argtypes = c.c_bool, [ptr]
    add_task_sink = runtime.lib.MaaTaskerAddSink
    add_task_sink.restype, add_task_sink.argtypes = i64, [ptr, runtime.callback_type, ptr]
    try:
        assert register(runtime.resource, b"BJX_TEST_BARRIER", barrier, None), "Failed to register test barrier"
        controller = runtime.MaaCustomControllerCreate(c.byref(callbacks), None)
        assert controller, "Failed to create input-free controller"
        raw = c.c_bool(True)
        runtime.MaaControllerSetOption(controller, 3, c.byref(raw), c.sizeof(raw))
        assert runtime.MaaControllerWait(controller, runtime.MaaControllerPostConnection(controller)) == 3000
        tasker = runtime.MaaTaskerCreate()
        assert runtime.MaaTaskerBindResource(tasker, runtime.resource)
        assert runtime.MaaTaskerBindController(tasker, controller)
        runtime.MaaTaskerAddContextSink(tasker, observe, None)
        add_task_sink(tasker, task_event, None)
        override = {"SessionTest": {"next": [entry]}}
        if action is not None:
            override[entry] = {"custom_action": action, "custom_action_param": parameters}
        first = runtime.MaaTaskerPostTask(tasker, b"SessionTest", json.dumps(override).encode())
        assert entered.wait(5), "Task did not reach the deterministic test barrier"
        queued = runtime.MaaTaskerPostTask(tasker, b"ForbiddenQueuedTask", b"{}")
        release.set()
        deadline = time.monotonic() + 8
        while running(tasker) and time.monotonic() < deadline:
            time.sleep(0.02)
        assert not running(tasker), "Failure did not stop the real Maa queue"
        assert entry in trace, "Agent action was not reached"
        if should_continue:
            assert "ForbiddenAfterAction" in trace and "ForbiddenQueuedTask" in trace, "Successful guard did not continue the queue"
            assert entry not in failed_actions, "Successful guard unexpectedly failed"
        else:
            assert "ForbiddenAfterAction" not in trace, "Continued the current task after guard/session failure"
            assert "ForbiddenQueuedTask" not in trace, "Ran a later task after guard/session failure"
            assert entry in failed_actions, "Agent did not report its action as failed"
        # Maa 5.14.3 treats post_stop as a successfully stopped pipeline, even
        # when its custom action failed. The UI must separately preserve the
        # action failure; this test verifies native queue effects, not MXU state.
        first_status = runtime.MaaTaskerStatus(tasker, first)
        assert first_status in (3000, 4000), "Session task did not terminate"
        if should_continue:
            assert first_status == 3000 and runtime.MaaTaskerStatus(tasker, queued) == 3000, "Allowed queue did not succeed"
        else:
            assert runtime.MaaTaskerStatus(tasker, queued) != 3000, "Later queue task succeeded after stop"
        assert not inputs, "An input method was called"
        observed_events = list(events)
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
    assert expected_error in agent_output, "Agent stopped for an unexpected reason"
    log_bytes = b"".join(path.read_bytes() for path in (sandbox / "debug").rglob("*.log"))
    assert FAKE_ACCOUNT.encode() not in log_bytes and FAKE_CREDENTIAL.encode() not in log_bytes, "Credential leaked to native logs"
    outcome = "allowed action continued the queue" if should_continue else "failed action stopped the queue"
    print("PASS: " + label + "; " + outcome + "; no input/credential log; native task status=" + str(first_status))
    if label == "missing CSV":
        print("EVENT ORDER: " + json.dumps(observed_events, ensure_ascii=False))
        print("STOPPING INSIDE SUCCEEDED CALLBACK: " + json.dumps(succeeded_stopping))


def main():
    sandbox = prepare()
    spec = importlib.util.spec_from_file_location("bjx_session_replay", ROOT / "tools" / "test-royale-replay.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.ROOT = sandbox
    interface = json.loads((ROOT / "interface.json").read_text(encoding="utf-8-sig"))
    ten_solo_entry = next(task["entry"] for task in interface["task"] if task["name"] == "十人单刷")
    complete = "账号,密码,区服,角色名称,备注\n" + FAKE_ACCOUNT + "," + FAKE_CREDENTIAL + ",测试区服,测试角色,虚构资料\n"
    cases = [
        ("window check rejects a non-Win32 controller without accounts", None, "BJX_REQUIRE_GAME_WINDOW", {}, "窗口检查失败：当前连接不是无界 Windows 窗口"),
        ("missing CSV", None, "BJX_ACCOUNT_LOGIN", {"row": 1}, "无法读取账号表"),
        ("invalid CSV row", "账号,密码,区服,角色名称\n,,测试区服,测试角色\n", "BJX_ACCOUNT_LOGIN", {"row": 1}, "都必须填写"),
        ("login rejects a non-Win32 controller", complete, "BJX_ACCOUNT_LOGIN", {"row": 1}, "不是无界"),
        ("close rejects a non-Win32 controller", None, "BJX_CLOSE_GAME", {"force": False}, "不是无界"),
        ("sign-in rejects a non-Win32 controller", None, "BJX_SIGN_IN", {"timeout_seconds": 30}, "不是无界"),
        ("sign-in rejects an invalid timeout", None, "BJX_SIGN_IN", {"timeout_seconds": 1}, "数值超出允许范围"),
        ("tea rejects a non-Win32 controller", None, "BJX_TEA", {"phase": "drink", "priority": "贺闲"}, "不是无界"),
        ("ten-player solo rejects a non-Win32 controller at its MXU entry", None, None, None, "不是无界", False, ten_solo_entry),
        ("key cycle rejects invalid input before binding", None, "BJX_LOOP_SKILL_KEYS", {"sequence": "1+e"}, "连招顺序需包含"),
    ]
    for case in cases:
        run_case(module, sandbox, *case)
    print("PASS: " + str(len(cases)) + " isolated native Agent scenarios; real accounts.csv was never opened.")


if __name__ == "__main__":
    main()
