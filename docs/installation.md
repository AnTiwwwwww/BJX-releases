# 安装、构建与本地配置

BJX 是 Windows x64 项目。当前工作区为尚未发布的 `0.4.3-beta.3` 本地候选版，四项账号会话功能和花萼楼签到已通过本机验证，可参加内测；签到的已测范围见 [验收记录](validation/sign-in-20261113.md)。以下为该工作区的构建组合，公开下载版仍是 `0.4.2-beta.1`。升级依赖后需要重新跑回归。源码包不包含第三方程序、模型或游戏截图。

| 组件 | 当前验证版本 | 用途 |
| --- | --- | --- |
| PowerShell | 7（本机 7.6.9） | 执行任务辅助脚本，支持 PATH 或标准安装目录 |
| .NET Framework | 4.x，使用系统 `Framework64/v4.0.30319/csc.exe` | 构建和运行自有 C# 辅助程序 |
| [MXU](https://github.com/MaaXYZ/MXU/releases/tag/v2.8.0) | 2.8.0-bjx.5 Windows x86_64，见本地构建清单 | 任务界面、BJX 工具和 GitHub 更新 |
| [MaaFramework](https://github.com/MaaXYZ/MaaFramework/releases/tag/v5.14.3) | 5.14.3 Windows x86_64 | 识别、控制器与自定义动作 |
| [MaaCommonAssets](https://github.com/MaaXYZ/MaaCommonAssets/tree/dabcd4681ac990dc4361de26416d986abd80e4aa/OCR/ppocr_v4/zh_cn) | `ppocr_v4/zh_cn`，固定版本见依赖清单 | 中文 OCR |

## 1. 准备目录与 PowerShell

将 BJX 放在有写权限的目录，中文和空格路径均可。下文所有命令在 BJX 根目录的 PowerShell 7 终端中执行；运行时日志等资料总是相对项目目录定位，与启动时的工作目录无关。

按 [Microsoft 的安装说明](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) 安装 PowerShell 7，或使用：

```powershell
winget install --id Microsoft.PowerShell --exact --source winget
```

安装后重新打开终端和 BJX，让 PATH 生效。运行 `Get-Command pwsh.exe` 应能找到实际程序。Windows 自带的 `powershell.exe` 5.1 不能代替它；如果使用 PowerShell ZIP 便携版，请将其目录加入 PATH。PowerShell 7 与系统 5.1 并存，不需要卸载 5.1。

BJX 在启动任务的 Agent 和辅助脚本前检查 PowerShell 7。只有 5.1 时会弹出安装指引，提供上面的安装命令与微软说明页入口，并阻止本次启动；未检测到 5.1 时显示通用缺失提示。已经安装 7 时正常继续，不因系统仍有 5.1 而提醒。PATH 尚未刷新时会尝试 `%ProgramFiles%\PowerShell\7\pwsh.exe`。弹窗只提供指引，不自动下载或安装软件。

## 2. 获取并核对依赖

[dependencies.json](dependencies.json) 固定下载地址和 SHA-256。压缩包的校验值已与上游 Release 元数据核对；OCR 文件已与固定版本的 Git 文件对象及本机使用的模型核对。

以下命令下载到本机 `deps/`，只复用校验通过的文件，不修改正在使用的运行库：

```powershell
$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath './docs/dependencies.json' -Raw | ConvertFrom-Json
New-Item -ItemType Directory -Path './deps' -Force | Out-Null
foreach ($asset in $manifest.assets) {
    $target = Join-Path './deps' $asset.file
    if (-not (Test-Path -LiteralPath $target)) {
        Invoke-WebRequest -Uri $asset.url -OutFile $target
    }
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $asset.sha256) {
        throw "校验失败：$($asset.file)。请移走该下载文件后重新下载。"
    }
}
```

关闭 BJX 后，完成以下文件放置：

1. 使用与所选 BJX 版本配套的 `mxu.exe`。本开发版需安装 Node.js 22、pnpm 10.28.0、Rust stable 与 Visual Studio C++ 构建工具后执行 `./tools/build-mxu.ps1`，复制 `build/mxu-patched/mxu.exe` 到根目录。不能仅将新资源覆盖到旧 `0.4.2` 整包后就认定新功能完整可用：连接前启动和失败队列状态也依赖本轮 MXU 补丁。上游原版不含 BJX 定制补丁。保留上游许可，详见 `integrations/mxu/README.md`，版本以 `integrations/mxu/build.json` 为准。
2. 解压 MaaFramework 压缩包，将其中 **`bin` 的全部内容** 放到 BJX 的 `maafw/`。不只复制单个 DLL，也不混用不同版本。
3. 创建 `resource/model/ocr/`，将 `deps/det.onnx`、`deps/rec.onnx`、`deps/keys.txt` 复制进去，三个文件必须来自同一套中文 OCR v4 模型。

目录应为：

```text
BJX/
├── mxu.exe
├── interface.json
├── maafw/
│   ├── MaaFramework.dll
│   ├── MaaAgentClient.dll
│   ├── MaaAgentServer.dll
│   └── ...其余 bin 文件
├── tools/
│   ├── bjx-run.exe
│   └── bjx-royale-clock.exe
└── resource/model/ocr/
    ├── det.onnx
    ├── rec.onnx
    └── keys.txt
```

## 3. 从源码构建辅助程序

构建脚本使用 Windows 的 .NET Framework 编译器，不需要 NuGet 包。找不到编译器时先安装或启用 .NET Framework 4.8。

```powershell
pwsh -NoLogo -NoProfile -File ./tools/build.ps1
```

产物位于 `build/tools/`，默认不会覆盖当前运行的程序。关闭 BJX 后安装：

```powershell
Copy-Item -LiteralPath './build/tools/bjx-run.exe' -Destination './tools/bjx-run.exe'
Copy-Item -LiteralPath './build/tools/bjx-royale-clock.exe' -Destination './tools/bjx-royale-clock.exe'
```

也可用 `-OutputDirectory <目录>` 指定输出位置。源码包默认只带 `.cs` 源码，首次使用必须构建并复制这两个 EXE。`bjx-royale-clock.exe` 同时承载吃鸡计时、进程启动和账号会话动作，不能保留旧 EXE 而仅更新新 `.cs` 文件。Git 工作区内已有的辅助 EXE 也可按此步骤重新构建。

## 4. 可选本地资料

- 无界路径：在「启动无界」选项填写自己的安装目录或 `bin/vk_mb/bin64_m/JX3ClientX3DX64.exe`。外层发现最多 8 层、2048 个目录，识别完整安装后不深入内部资源目录；多个候选或外层范围超限时填写更精确的路径。也可在本机 `config/game.local.json` 保存 `game_path` 字段，界面路径留空时读取；发布包不提供开发者路径作为默认值。
- 账号表：复制根目录的 `accounts.example.csv` 为 `accounts.csv`，一行一个角色；已有文件请保留。「登录账号／切换账号」按所选数据行号读取它。推荐 CSV UTF-8；兼容带 BOM 的 UTF-16LE，以及无 BOM GB18030/GBK。用 Excel 导入时把各列设为文本，保持账号前导零和密码空格。具体格式见 [账号流程说明](account-session.md)。
- 在主窗口顶部打开「BJX 工具」，这里提供通知设置、功能市场和角色记录。在「通知设置」配置 SMTP 邮箱和企业微信群机器人，保存后可分别发送测试通知。邮箱采用 STARTTLS，默认端口 587。维护提醒沿用 SMTP 配置。原有配置和历史记录随项目的 `config/` 保留。
- 手动配置时可参照 `examples/wecom-webhook.example.json` 和 `examples/royale-mail.example.json`，分别保存为 `config/wecom-webhook.local.json` 和 `config/royale-mail.local.json`。

`config/` 不存在时先创建。通知配置缺失或字段为空会跳过发送，正常任务可继续。账号表和本地配置为明文，请只在本机填写；它们被 Git 忽略，也不会进入公开源码包。

## 5. 运行与验证

启动根目录 `mxu.exe`。使用现有吃鸡任务时，选择已登录的无界窗口，保持普通带标题栏窗口、真实客户区 1920×1080、界面缩放 100%，BJX 会在个人匹配前复核旗舰输出心法。公开 `0.4.2` 内测包仍只建议测试吃鸡和按需使用的定时开始；朋友使用对应整包可跳过依赖下载和编译步骤，见 [内测说明](beta-testing.md)。

本候选版可先只勾选「启动无界」验证路径与窗口，再测试「登录账号」或「切换账号」的指定数据行。已在主城时先走「菜单 → 退出 → 返回登录」重新认证；初始设置页先关闭，不点击恢复默认。验证码／扫码默认留出 300 秒手动处理；失去前台时最多等待 30 秒，期间不发送输入。启动预任务总在普通「定时开始」之前执行。账号流程以顶部固定区域的「花萼楼、行记、背包、菜单」至少三个不同完整标记确认主界面，再核实底部本人栏或左上头像的完整角色名。头像布局同时核对血量与等级，整图漏字时在同一画面局部重读。

启动和两不同账号的「登录 → 换号 → 正常关闭」已通过本机实测，可参加内测。正常关闭等待 15 秒，只对完整退出问句及「取消、确认」的明确弹窗确认一次；无焦点不点击，以原进程结束为成功。强制关闭仍须显式选择，强制分支和运行结束后入口目前仅通过隔离测试。实际验收由自有脚本驱动 BJX Agent 与 Maa，未通过点击 MXU GUI 完成；首次使用观察全过程，其他分辨率、实际验证码和长期重复运行需要分别验证，见 [验收记录](validation/account-session-20261112.md)。独立切换角色等原有未完成任务保持不勾选。

无需启动游戏的构建和路径检查：

```powershell
pwsh -NoLogo -NoProfile -File ./tools/test-portability.ps1
pwsh -NoLogo -NoProfile -File ./tools/test-royale-deadline.ps1
pwsh -NoLogo -NoProfile -File ./tools/test-royale-deadline.ps1 -AssemblyPath ./build/tools/bjx-royale-clock.exe
pwsh -NoLogo -NoProfile -File ./tools/test-accounts.ps1
pwsh -NoLogo -NoProfile -File ./tools/test-login-flow.ps1
python -X utf8 ./tools/test-periodic-plan.py
pwsh -NoLogo -NoProfile -File ./tools/test-periodic.ps1 -Agent ./tools/bjx-royale-clock.exe
pwsh -NoLogo -NoProfile -File ./tools/test-game-process.ps1
pwsh -NoLogo -NoProfile -File ./tools/test-window-dpi.ps1 -AssemblyPath ./tools/bjx-royale-clock.exe
pwsh -NoLogo -NoProfile -File ./tools/test-window-check.ps1
python -X utf8 ./tools/test-account-session-runtime.py
pwsh -NoLogo -NoProfile -File ./tools/test-server-check.ps1
python -X utf8 ./tools/test-server-check-runtime.py
```

OCR 回放另外需要 Python、Pillow 和本机截图样本，见 [回归说明](../tests/fixtures/royale/README.md)。公开源码包不会携带游戏截图；缺少样本时不能把未执行的回放当作通过。

账号状态机测试使用虚构资料和模拟页面；原生会话测试在隔离目录编译 Agent，使用不产生真实输入的 Controller，验证失败时后续队列停止。它们不读取用户账号表、不连接游戏，也不能代替真实登录／换号验收。MaaFramework 将停止中的任务回报为原生成功状态，MXU 还需依据失败动作和停止状态校正界面结果。

如果 PowerShell 连最小命令都不能执行、但 `pwsh -Version` 正常，检查 Windows 是否挂着失联的网络盘。2026-11-16 本机线程栈确认，离线映射使 PowerShell 在默认驱动器初始化时等待，BJX 的额度记录和局内计时脚本因此尚未开始执行。先恢复对应网络连接，再验证脚本启动并重新开始任务；不要把不断点击开始当作恢复方法。本轮证据和实机待验范围见 [窗口与任务启动验收](validation/window-start-stop-20261116.md)。
