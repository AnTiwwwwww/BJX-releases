"""Run the isolated 雷域大泽 Agent against one already logged-in game window."""

import argparse
import ctypes as c
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import threading
import time

ROOT = Path(__file__).resolve().parents[1]


def main():
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument('hwnd', type=int, help='game window handle in decimal')
    args.add_argument('--agent', required=True, type=Path, help='Agent built by tools/build.ps1 -TenSoloPilot')
    args.add_argument('--capture', type=Path, help='local, ignored directory for proof frames')
    args.add_argument('--timeout', default=900, type=int, help='maximum run time in seconds')
    options = args.parse_args()
    agent = options.agent.resolve(strict=True)
    if agent.name != 'bjx-royale-clock-ten-solo-pilot.exe':
        args.error('--agent must be the separately built pilot Agent')
    if options.hwnd <= 0 or options.timeout < 1:
        args.error('hwnd and timeout must be positive')
    stop_path = ROOT / 'debug' / 'ten-solo-pilot.stop'
    if stop_path.exists():
        args.error('clear the existing stop file before starting another run: ' + str(stop_path))
    if options.capture:
        options.capture.mkdir(parents=True, exist_ok=False)
        os.environ['BJX_SESSION_CAPTURE'] = '1'

    suite = importlib.util.spec_from_file_location('bjx_royale_replay', ROOT / 'tools/test-royale-replay.py')
    module = importlib.util.module_from_spec(suite)
    suite.loader.exec_module(module)
    entry = next(task['entry'] for task in json.loads((ROOT / 'interface.json').read_text(encoding='utf-8-sig'))['task']
                 if task['name'] == '十人单刷')
    runtime = module.Runtime(agent_path=agent, agent_stdout=subprocess.PIPE)
    messages = []

    def read_agent():
        for line in iter(runtime.clock.stdout.readline, b''):
            message = line.decode('utf-8', errors='replace').strip()
            if message.startswith('BJX '):
                print(message, flush=True)
                messages.append(message)
                if options.capture:
                    current = agent.parent.parent / 'debug/login-capture/last-frame.png'
                    if current.is_file():
                        shutil.copyfile(current, options.capture / f'{len(messages):02d}.png')

    reader = threading.Thread(target=read_agent, daemon=True)
    reader.start()
    controller = tasker = None
    try:
        runtime.agent.MaaAgentClientSetTimeout(runtime.client, -1)
        create = runtime.lib.MaaWin32ControllerCreate
        create.restype = c.c_void_p
        create.argtypes = [c.c_void_p, c.c_uint64, c.c_uint64, c.c_uint64]
        controller = create(options.hwnd, 2, 1, 1)
        if not controller:
            raise RuntimeError('无法绑定指定的无界窗口')
        raw = c.c_bool(True)
        assert runtime.MaaControllerSetOption(controller, 3, c.byref(raw), c.sizeof(raw))
        assert runtime.MaaControllerWait(controller, runtime.MaaControllerPostConnection(controller)) == 3000
        tasker = runtime.MaaTaskerCreate()
        assert runtime.MaaTaskerBindResource(tasker, runtime.resource)
        assert runtime.MaaTaskerBindController(tasker, controller)
        task = runtime.MaaTaskerPostTask(tasker, entry.encode(), b'{}')
        deadline = time.monotonic() + options.timeout
        while runtime.MaaTaskerStatus(tasker, task) in (1000, 2000):
            if stop_path.exists() or time.monotonic() >= deadline:
                runtime.MaaTaskerWait(tasker, runtime.MaaTaskerPostStop(tasker))
                break
            time.sleep(0.25)
        status = runtime.MaaTaskerStatus(tasker, task)
    finally:
        if tasker:
            runtime.MaaTaskerWait(tasker, runtime.MaaTaskerPostStop(tasker))
            runtime.MaaTaskerDestroy(tasker)
        if controller:
            runtime.MaaControllerDestroy(controller)
        runtime.close()
        reader.join(timeout=2)
    passed = status == 3000 and any(m.startswith('BJX 十人单刷首验通过') for m in messages)
    print('TASK_RESULT', json.dumps({'status': status, 'passed': passed}), flush=True)
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
