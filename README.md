# BJX

剑网3无界的日常长草资源包。画面识别加模拟键鼠，任务用 [MaaFramework](https://github.com/MaaXYZ/MaaFramework) 的流水线描述。

公开仓库：<https://github.com/AnTiwwwwww/BJX-releases> · [下载内测整包](https://github.com/AnTiwwwwww/BJX-releases/releases)

Windows 内测版 [`0.4.3-beta.3`](https://github.com/AnTiwwwwww/BJX-releases/releases/tag/v0.4.3-beta.3) 使用定制 MXU `2.8.0-bjx.5`，包含每周侠行点、太极宫前三关和个人掉落复核。花萼楼签到已在指定账号完成本机整段验证，支持每日抽签及已采集的免费活动按钮，范围见 [签到验收记录](docs/validation/sign-in-20261113.md)。启动无界、账号登录、切换账号和独立正常关闭也可参加内测；2026-11-12 已在同一真实 Maa Controller／BJX Agent 队列完成不同账号的「登录 → 换号 → 正常关闭」，见 [账号验收记录](docs/validation/account-session-20261112.md) 和 [使用步骤](docs/account-session.md)。

现有挂机测试范围仍为「单人吃鸡刷币」和「定时开始」，**吃鸡运行前请关闭遮挡主界面的新手引导。每次提交个人匹配前，BJX 会切换并复核旗舰输出心法**。其余原有未完成任务继续保留标记；已有配置会保留勾选状态，请手动取消不准备测试的任务。给朋友的文件与使用步骤见 [内测说明](docs/beta-testing.md)。`0.4.2-beta.1` 起支持纯 GitHub 联网更新，无需 RID/CDK；旧版需先手动换包一次。使用方法和安装时机见 [GitHub 更新说明](docs/github-update.md)。

## 这一版做什么

- 开服维护检查：开始前自动查询魔盒的唯我独尊状态，按统一开服规则作为代表服，无需填写区服或账号行。代表服开放才继续；维护或无法确认时跳过剩余队列并复用本机邮件配置提醒，不执行结束后关闭或关机。普通游戏任务前使用最多 60 秒缓存复查，覆盖定时等待期间状态变化。纯关闭和诊断任务可离线使用，详见 [维护检查说明](docs/server-check.md)。
- 启动无界：连接游戏窗口前执行的预任务，可以单独勾选。填写自己的无界安装目录或客户端 EXE；路径留空时读取本机 `config/game.local.json`。寻找安装目录的外层范围最多 8 层、2048 个目录，识别完整安装后不扫描内部游戏资源。已有唯一匹配进程时复用，默认等待 180 秒，并恢复为普通带标题栏窗口、真实客户区 1920×1080。它总是先于普通任务里的「定时开始」执行，停止等待会保留已打开的游戏。
- 登录账号／切换账号：读取 `accounts.csv` 指定数据行，填写账号密码，再按区服、角色名称进入主界面；账号流程须在顶部固定区域完整识别「花萼楼、行记、背包、菜单」中的至少三个不同标记，再在自身角色栏精确核对目标角色名才算成功。支持底部中央和左上头像布局，左上布局还须核对同帧血量与等级；识别不到会超时停止。两不同账号的串行登录、换号已实测通过。已在主城时走「菜单 → 退出 → 返回登录」再重新认证，不进入设置，也不把当前账号当作指定账号。正常页面等待默认 180 秒；验证码、扫码或首次协议确认等待手动处理，默认 300 秒，这段时间不计入正常页面等待。登录失败停止整次队列，不自动重试密码。
- 切换角色（未完成）：默认不勾。点填写的角色名，再进入世界。已经在选人界面就直接点名字。
- 账号资料：在本机 `accounts.csv` 中维护账号、密码、区服和角色名称，一行一个角色。「账号表行号」从表头后的第一条记录开始计数；一次登录或换号只使用所选行，不轮询所有账号。
- 关闭无界：独立任务，只关闭当前绑定且身份核实通过的无界进程。默认发送正常关闭请求，在同时识别完整退出问句、「取消」和「确认」后最多确认一次，以原进程退出为成功，正常关闭已实测通过。默认等 15 秒；失去焦点时不点击确认，可显式选择「超时后强制结束」，该强制分支目前仅有隔离测试。AUTO-MAS 由 BJX 启动游戏时，可把正常关闭放在末位账号的任务队列最后。
- 领取邮件（未完成）：先点右上角「菜单」，再点「邮件」。亮的「全部领取」才点。灰色表示没有可领邮件，不点。领完后回到主界面。
- 大侠之路（未完成）：好做条目各自可勾选，默认都开。卡片上有「已完成」就跳过。浏览设计站会进入设计站再退回，查看沙盘界面打得开才算完成。许愿树、名望、好友装备这些点这张卡片自己的「刷新」。每日领到 100 后点开宝箱，再点「每周」领宝箱。
- 喝茶饼：任务默认不勾选。添加后可分别勾选领取当天免费茶饼、喝掉剩余茶饼和识别侠客名单，前两项默认勾选。进入红尘侠影后核对领取状态。饮茶先识别「活动」筛选结果，再从「喝茶结交」的未获得侠客中排除活动卡片。优先顺序可填侠客名字并用逗号或顿号分隔，按填写顺序饮茶。留空时优先列表右侧。可饮茶和跳过的活动侠客会写入 Agent 日志。寻访时连续两帧核对姓名和蓝色免费茶饼余额，点击后确认翻阅结果或扣减，余额归零后返回主界面。识别失败时保存截图，尝试返回主界面并报告任务失败。
- 签到：默认不勾。日常登录或签到遇到热点推送时，核对左上标题和底部空白提示，等提示稳定满 1 秒后点一次，连续两帧确认弹窗消失后继续。支持新版宽标题，包括文字分成「热」「点推送5」的画面。从主界面打开花萼楼，每日点击签筒并确认红点消失，逐个打开带红点或「新」的栏目，领取支持的金色免费按钮。**感恩回馈和月度充消只查看、不领取**，残留红点不重复处理。确认回到主界面后结束，其他无法确认的项目会停止后续任务。见 [热点推送处理路线](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/daily-promotion.png)、[签到说明](docs/sign-in.md)、[签到入口预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/signin-promotion.png) 和 [领取验收记录](docs/validation/sign-in-20261113.md)。
- 任务开始前由 BJX Agent 核对绑定的无界窗口，恢复普通带标题栏窗口，并按物理像素检查客户区 1920×1080，避免 Windows 125% 缩放把它误读为 1536×864。失去前台时最多等待 30 秒，期间不发送键鼠，点停止可取消；窗口身份、尺寸或前台检查失败会停止本次队列。界面缩放保持 100%。不再启动会阻塞停止的旧分辨率提示程序。
- 定时开始（MXU）：从添加任务中加入「定时开始」，放在普通任务列表最前面。勾选它，设置时间，再点开始，到点后执行后面勾选的普通任务。「启动无界」属于连接前预任务，会先启动游戏，再进入定时等待。默认不勾选，默认时间 14:00，使用本机时间；时间已过会顺延到明天。保持 BJX、游戏和电脑唤醒。等待中点停止或按本机停止快捷键 F11 可以取消。每次运行只等待一次，吃鸡循环排下一局时继续运行。不需要定时时取消勾选。
- 运行结束后操作（未完成，MXU）。从添加任务中加入这项，勾选并放在列表最后，选择关闭 BJX、关闭无界窗口或关机。默认不勾选，默认选项为不操作。MXU 本机 Web 服务确认前面的任务都成功结束后才执行。关闭无界仅使用正常关闭请求并等待 15 秒确认退出，不启用强制结束；关机使用 Windows 正常关机。
- 导出日志（未完成）：默认不勾。把当前日志和报错截图复制到 export 目录并打开文件夹。关键判断另外写在 `debug/bjx.log`，例如分辨率、有没有打开绝境、飞沙令剩余、Shift+C 和任务结果。
- 单人吃鸡刷币：默认不勾，每次提交个人匹配前自动切换并复核旗舰输出心法。Ctrl+L 打开绝境战场，先点「单人模式」，看到「龙门绝境」后记下底部还剩的飞沙令，再点「个人匹配」。出现「取消匹配」或「预计排队」就是还在排队，不点取消。这两个字连续三次都看不到后，还要看到右上角剩余人数才确认进局。局内大约每 10 秒按一次数字键 1，不按 2、3、4。进局满十分钟后，只有确认仍在局内且 Maa 绑定的无界窗口在前台时，才按一次 Shift+C；停止任务、排队、结算或回到主城时不按。提交匹配后只等待本局；看到右下角「下一步」「传出战场」或「退出战场」，等 2 分钟加载并确认返回主城后，才允许排下一把。未见退出页时不重开匹配页面。底部数字归 0 就停。默认打到代币上限，也可改成 1 到 3 局。「运行到几点」默认是本机时间、吃鸡任务启动日期的次日凌晨 01:30；即使凌晨 01:30 前启动也取次日。自定义时间同样按次日计算，同一任务跨午夜或排下一局时不顺延。到点结束吃鸡，额度归零或打满所选局数可提前结束。不寻路、不捡物资、不躲圈。命令行窗口按 F10 停止。
- JJC 2 对 2 匹配已实机验证跨服入场，结算和连排待复测。任务默认不勾选，默认跨服匹配，可切换为组队匹配。「打到」默认选代币上限，也可选 1 到 3 局。每局从主界面进入「菜单 → 竞技 → 名剑大会 → 2对2」，读取「本周还可获得名剑币」。额度为 0 时按 Esc 关闭名剑大会，核实回到主界面后结束。点击匹配后最多等 60 秒确认排队、匹配成功或入场。出现「名剑大会匹配成功」弹窗时点「确认进入」，继续观察入场。比分条旁出现比赛倒计时后，点第一个 `[A+1]` 目标图标，再点上方目标头像打开名片，选择「更多 → 跟随」。等待开赛和跟随期间也识别赛后页面。「全场最佳」页点「下一步」，结算表点「离开名剑大会」。等加载完成并确认回到主界面才计入一局，仍需继续时进入下一局重新读取额度。等待期间可以在 MXU 点停止。
- 十人单刷默认不勾选。开跑前使用「人物头像在左上角」布局，任务核对角色名和血量后读取背包周侠行点剩余量。固定清单目前收录已通过实机首验的雷域大泽 10 人普通单人模式老一巨型尖吻凤。按游戏进度在一次进本中依次挑战同秘境、同模式的可达清单目标，每次开怪前复查满员。老一经游戏内寻路和衣旎传送后，用武学助手参战。开怪前、战斗中或退本时确认本人死亡，先回城复活，再按「重跑上限」恢复当前副本。战斗连续三分钟无进展时也按同一上限恢复。确认退本后先查周额度，读不到时重开背包一次。额度为正才允许重跑或顺延，归零或清单跑完后报告剩余量，两次读不到时结束本项。无法确认退本时停止整条队列。[周额度记录](docs/validation/ten-solo-quota-20261125.md)、[雷域大泽验收记录](docs/validation/ten-solo-leiyu-20261125.md)、[助战阵容验证](docs/validation/ten-solo-roster-20261126.md)、[固定清单验证](docs/validation/ten-solo-fixed-list-20261126.md)。
- 循环按键：默认不勾选。在任务设置的「连招顺序」输入按键，默认 `1213141E1R`。支持字母和数字，可用空格或逗号分隔，按从左到右的顺序循环。每次按 `1` 后等 3 秒，其他键后等 1 秒。无界离开前台时暂停发键，30 秒内切回可继续。点击停止或按本机停止快捷键 F11 结束。
- 单人副本（未完成）：把一份脚本放进 `scripts/`，执行 `pwsh -File tools/sync-scripts.ps1`，重启 MXU 后出现在列表末尾。格式见 `scripts/README.md`。
- 原有日常任务开始前会尝试关掉已知弹窗。关闭词还没采集，这一步目前会直接跳过；账号登录使用专门的页面判断。
- 原有未完成日常模板在离开邮箱或大侠之路时，用右上角的关闭或 Esc 回到主界面，再识别上方「花萼楼」「行记」「外观」一排文字。签到、茶饼和账号会话各自核对返回画面。
- 原有日常任务看到「回城复活」会点它，并按「重跑上限」从头再跑这一项。默认再跑 2 次；账号密码提交不套用该重试规则。

约定写在 `GLOSSARY.md` 和 `docs/adr/`。名单来自苍生铸世之前的公开攻略，和实机不一致时改流水线里的文字。

## 运行

先按 [安装与构建说明](docs/installation.md) 准备 PowerShell 7、本开发版对应的 BJX 定制 MXU 2.8.0-bjx.5、MaaFramework 5.14.3 和中文 OCR v4。第三方依赖的下载地址和校验值见 [依赖清单](docs/dependencies.json)，定制 MXU 源码与构建版本见 [构建清单](integrations/mxu/build.json)。项目可放在任意有写权限的目录，日志和导出资料均随项目保存。

只有系统 PowerShell 5.1 时，任务启动前会弹出 PowerShell 7 安装指引；安装 7 后与 5.1 并存，无需卸载系统版本。已装 7 正常继续，并支持从标准安装目录定位尚未进入 PATH 的程序。

1. 将 BJX 整包或按 `tools/build-mxu.ps1` 构建的 `mxu.exe` 放在本仓库根目录，将 MaaFramework 的 `bin` 全部内容放到 `maafw/`。
2. 将同一套中文 OCR v4 的 `det.onnx`、`rec.onnx`、`keys.txt` 放进 `resource/model/ocr/`。执行 `pwsh -File tools/build.ps1`，关闭 BJX 后将 `build/tools/` 中的两个 EXE 复制到 `tools/`。
3. 启动 `mxu.exe`。它读取同目录的 `interface.json`。首次安装 PowerShell 或调整 PATH 后重新打开 BJX。
4. 游戏使用普通带标题栏的窗口、客户区 1920×1080、界面缩放 100%。沿用吃鸡测试时先手动登录，再在界面里选中标题含「剑网3」、类名为 `KGWin32App` 的窗口。测试新功能时按 [账号流程说明](docs/account-session.md) 先单独验证启动、登录或换号。
5. 勾选「单人吃鸡刷币」。需要定时时，将「定时开始」放在普通任务列表最前面并勾选；其余标注「未完成」的任务保持不勾选。吃鸡截止时间默认为任务启动日期的次日凌晨 01:30。

`mxu.exe` 和 `maafw/` 不进 git。OCR 模型在真正做文字识别时再放进 `resource/model/`，默认模型来自 [MaaCommonAssets](https://github.com/MaaXYZ/MaaCommonAssets)。

### 通知设置与功能市场

打开 BJX 主窗口顶部的「BJX 工具」→「通知设置」。可配置 SMTP 邮箱和企业微信群机器人、发送测试通知，并为任务结果和吃鸡飞沙令分别选择渠道。飞沙令在匹配前记录额度时发送，确认额度归零时也记录一次。维护提醒沿用面板的 SMTP 邮箱。渠道和规则保存在本机 `config/`。

MAS 的 QQ 副本汇报在每次副本结束或中止时发送一条，包含角色、副本、用时、已拾取合计及待核实物品。首领进度可在本机副本任务卡查看。终报全部送达才去重，投递失败时保留账号与管理汇总的 QQ 通知。此功能使用 [MAS 5.9.0 通知适配](integrations/mas/instance-reports.patch)。

「BJX 工具」→「功能市场」列出内置任务、已同步的副本脚本和导入的社区功能。选择运行配置并启停功能，对应任务列表会立即更新。运行中的配置在任务停止后可调整。社区作者可发布 BJX 功能包 JSON，有示例及 [导入格式](scripts/README.md#社区功能包)。

「BJX设置.cmd」和「角色记录.cmd」也可用浏览器打开同一份本机数据。用浏览器设置任务列表前，需要关闭 BJX 主窗口。

### 角色记录

打开「BJX 工具」→「角色记录」。添加角色后，按角色勾选日常和周常，直接填写代币的「当前持有」和「本周剩余可得」。填好数字后按回车或离开输入框即保存。条目和代币名称可自行添加。选择记录日期可以查看以前的进度和剩余额度。

改动自动保存到 `config/character-records.json`。以北京时间 07:00 为刷新时间。日常每天刷新。洛阳之战十人每周一和周五刷新。试炼之地、洛阳之战二十五人普通、洛阳之战二十五人英雄及其他自定义周常默认每周一刷新。代币持有量保留，剩余额度每周一换期。迁移 BJX 时可随 `config/` 一起复制记录。

武林通鉴十人显示两个轮换副本，每个角色分别勾选。记录页每周一 07:00 后自动从活动日历读取本周名单，周五刷新勾选进度。选择「记录日期」可以查看本机留存的名单和进度。旧版的整项勾选会显示为历史提示。首次获取每周名单需要联网，已保存的名单和进度可离线查看。[JX3API 活动日历](https://www.jx3api.com/active/calendar?num=0)

截图是黑的时，把 `interface.json` 里的 `screencap` 改成 `DXGI_DesktopDup_Window` 或 `ScreenDC`，窗口保持在前台。键鼠没反应时，保持 `Seize`，并让游戏窗口处于前台。窗口类名保持 `KGWin32App`，不要改回 `.*`。这两种都是 MaaFramework 文档里的正式控制方式。

### 网易 UU 远程的鼠标无法切出

如果鼠标能在远程桌面内移动，但到屏幕边缘无法切回操控端，先在**操控端（手边的另一台电脑）**键盘按一次 **Ctrl+Alt+Enter**，退出 UU 的游戏／沉浸式鼠标模式。此快捷键需由操控端处理，在被控电脑上模拟发送不能代替它。运行 BJX 时使用 UU 的普通鼠标模式。

2026-11-04 实机排查时，BJX 全部退出后仍无法切出；被控端光标范围正常，也没有卡住的修饰键，操控端按上述快捷键后恢复。这次现象确认是 UU 一侧保留了鼠标捕获状态，不能用「停止任务」是否返回判断 UU 是否已经退出该模式。触发 UU 切换模式的具体条件尚未确定。

BJX 默认 `Seize` 会激活游戏窗口，点击时移动真实鼠标。窗口消息输入只做过初步兼容验证，Ctrl+L、Shift+C、点击和完整任务尚未全部验收，默认控制方式保留。MXU 的开始／停止快捷键以设置页为准；本机当前是 F10 开始、F11 停止。上文的命令行 F10 停止不代表 MXU 的停止键，也不能解除 UU 的鼠标捕获。

## 文档

2026-11-05 修复吃鸡返回沧海集后反复按 1、不再匹配的问题：主城地图名单独识别，识别不到主城不再直接当作局内，只有右上角出现剩余人数才执行局内按键。提交匹配后的流程与匹配入口分开：准备阶段、黑屏、陌生画面和看起来像主城的画面都不能开启下一次匹配；必须看到退出页，等待加载并确认回到主城。正常的准备、局内画面等待和退出后加载持续等待，不按多局累计次数停止；启动时无法识别画面或实际操作出错时才截图结束。十分钟 Shift+C 改为局内循环同步检查，任务停止、回到主城或结算后不会由延时后台进程补按。

画面回归与计时验证方法见 [吃鸡回归样本](tests/fixtures/royale/README.md)。

2026-11-10 增加主界面文字的备用识别区域，同时用于退出后的回城确认，故障画面回放通过。**新号主城问题的实机修复仍待确认**：本次恢复运行发生在用户手动关闭新手引导之后，不能据此认定新增识别已解决问题。引导开关在设置中的路径待补充，随后再验证新号启动和退出后回城。两组文字识别都要求「花萼楼」「行记」成对命中；未看到退出页时仍禁止重新匹配。

2026-11-16 修正真实任务批量 OCR 合并区域后漏读「行记」的问题：启动和退出后的主界面判断改为依次识别两个小区域中的「花萼楼」与「行记」，两项均通过才继续。当前故障画面的真实流水线回放及旧样本回归已通过；这不代替前述新手引导分支的实机验收。窗口尺寸、停止与本轮恢复结果见 [验收记录](docs/validation/window-start-stop-20261116.md)。

- [每周刷侠行点路线图](.archify/workflow-weekly-points/weekly-points.html)（[预览](.archify/workflow-weekly-points/preview.png) · [图源](.archify/workflow-weekly-points/candidate.json) · [验证记录](.archify/workflow-weekly-points/validation.json)）。从副本外启动。太极宫可在同一趟打到侯青。退本确认周余为零即停，余 1 至 260 点时，比较未尝试的自动单首领路线及神行冷却。
十人单刷运行时，主窗口的副本任务卡显示角色、秘境进度、首领、当前动作和本步用时。展开箭头可查看各阶段耗时、最近一次重试和个人拾取核对结果。过往掉落明细在顶栏「掉落汇总」中查看。 [任务卡流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/dungeon-live-card.png)

一之窟全通从本外启动时，BJX 先核对本周额度，再打开当前角色的「侠客快捷」方案，自动补齐「自动行走、侠客开战、召请侠客」。有空位时直接补，三个位置已满时优先替换「侠客跟随」，每次点击后回读勾选。三项都已配好就直接入本。入本后核实召请和开战入口。第一次选侠客会核对职责、体力和实际出战名单。若绿色编号干扰两字侠客名的识别，会在编号左侧分别读两次姓名和等级，再核对选中人数。同一趟后续首领从队伍页逐格核实本人和九名存活侠客，人员变化时重新选人。开启「掉落汇总」的企业微信通知后，报告按首领列出物品、数量和拾取状态，长报告自动分条发送。[进本前自动配快捷](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-companion-setup.png) · [召请点选核对](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-cross-roster.png) · [入本、队伍和掉落流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-entry-party-loot.png)

在主城打开背包查侠行点时，其他人的金色名牌有时会叠到左上头像。已核实角色的姓名前若多出字，BJX 会分别读取头像中央原色文字和整栏白字。两处的姓名和位置都相符，才继续读取额度。[头像和背包核对流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-world-portrait.png)

一之窟 6/9 到达伍靖远时，云雪河的选敌键在上排、跳跃键在左下。BJX 核对这一布局的四个技能键，再用主技能的颜色和头像下的马头图标判断是否需要下马。9/9 等待芭德剧情结束时，头像气血分数若读不清，会在原角色头像上复读。六首领完整包在退本前还会读取「通关进度 9/9」。整栏读不清时会缩小范围复读，仍须看到完整文字和斜杠。[伍靖远到场核对](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-wujingyuan-controls.png) · [芭德终场与退本](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-bade-ending.png) · [终场进度栏复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-ending-progress.png) · [12 月 4 日四角色实测](docs/validation/cave-four-20261204.md)

一之窟战斗中，右下重伤提示出现时会立即核对本人气血和疗伤界面。苏什击退后持续丢失目标时，脚本可按一次 T 试骑，观察到本人骑乘读条后提前复查队伍和首领。已经领取终场掉落的角色在 9/9 接续时也能用读条缩短等待。[重伤与骑乘流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-injury-mount.png) · [实机与计时记录](docs/validation/cave-20261201.md)

韦柔丝和宋泉都先锁定并开启自动行走。游戏显示「已开启自动前进」后，脚本核实近身金锁和原队十人，再令侠客开战。韦柔丝重伤回营或从本内 3/9 接续时，会先按实读距离分段后撤。[旋转开场流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-opening.png) · [韦柔丝重试流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-wei-retry.png)

个人箱的物品名或领取标记一时看不清时，BJX 会在原位置复读。关窗前保存已点物品的领取标记，接续时继续领取剩余物品。[个人宝箱领取复核流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-loot-item-name.png)

两行同名通关宝箱依次领取时，游戏可能把左侧浮字累加为 ×2。BJX 会对照每次点击的系统消息和实际持有数，逐行统计掉落。[通关宝箱计数流程](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-end-box-count.png) · [两角通关与掉落记录](docs/validation/cave-20261201.md)

换号或选角进本时，游戏若询问是否自动调整侠缘配置，BJX 会点击「取消」保留当前配置。等弹窗消失后，再从游戏头像核实角色。[侠缘配置弹窗流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-login-roster.png)

从一之窟 6/9 或 7/9 重新启动时，若本人、进度和寻路入口清楚，小地图地名仍不清楚，BJX 等四秒后核对大地图。关图后再确认同一角色和进度。[本内接续流程图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-cold-entry-map.png)

多角色可在 BJX 和 AUTO-MAS 中分别配置日常、周常。每张任务卡绑定账号表行、区服和角色。任务先查本期完成回执，已有回执就跳过。目标待补时，BJX 核实当前角色。已是目标角色就直接继续，未登录时使用绑定账号登录，检测到其他角色时切换账号。核实目标角色后才开始执行。同一角色连续做两项周常时，每项都独立检查。

日常的「签到与茶饼」在签到、领取和饮用免费茶饼并返回主界面后写当天回执。只做周常的角色可设置 `"daily": false`，只做日常的角色可设置 `"weekly": []`。补做周常前会先核对日常名单的回执，缺项时报出角色名，MAS 将本次运行记为未完成。侠行点和一之窟每周一、周五北京时间 07:00 换期，吃鸡代币每周一 07:00 换期。[日常和周常路线预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/daily-weekly.png)

在 BJX 周常页展开角色的「刷侠义」卡，可按顺序查看自动路线和需要玩家协助的补点段。卡片列出各段的秘境和首领，并在有进度要求的脚本段标明目标。「一之窟全通」卡按开战前进度列出六位首领，并说明什么时候记为全通。两张卡都可以在运行前查看。

要优先打一之窟，把该角色的「一之窟全通」任务卡移到 BJX 周常配置首位，并将该角色排在 AUTO-MAS 周常账号列表首位。AUTO-MAS 5.9.0 在运行中调整账号顺序时，可在托管空闲后重启后端，让执行器重新读取列表。

- [单人吃鸡任务路线图（含窗口检查、开服、登录、换号、签到、茶饼、十人单刷与关闭）](.archify/workflow-bjx-ten-solo-review-20261126/bjx-session-route.html)（[十人单刷入口预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/ten-player-solo.png) · [雷域大泽入场预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/leiyu-entry.png) · [助战阵容预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/companions.png) · [首领与开战预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/leiyu-combat.png) · [战斗和恢复预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/leiyu-recovery.png) · [固定清单顺延预览](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/fixed-list.png) · [验证记录](.archify/workflow-bjx-ten-solo-review-20261126/validation.json)）
  - [运营活动中的商城特惠](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/signin-shop-offer.png) · [两种布局的武学助手识别](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-assistant-key.png) · [6/9 前往伍靖远](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-wujingyuan-route.png) · [到伍靖远处核对坐骑与技能](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-wujingyuan-controls.png) · [召请后复核同名侠客的出战章](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-roster-seal.png) · [宋泉战中失锁后停步](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-song-stopped.png) · [冷接进行中的宋泉战](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/cave-song-in-fight.png) · [两角色接续通关实测与逐段耗时](docs/validation/cave-auto-20261203.md)
  - 自定义副本动作 · [编排与独立动作](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-editor.png) · [配队与原生寻路](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-entry.png) · [开战、判胜与停步](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-combat.png) · [入本与退本查额度](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-boundary.png) · [作者校验与公开分享](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-authors.png)
  - 副本功能包示例 · [敖龙岛与一之窟老一](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-examples.png) · [一之窟后段与伍靖远](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-yizhi.png) · [阆风悬城与分段退本](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-langfeng.png) · [会战弓月城](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-gongyue.png) · [太极宫](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-taiji.png) · [首关门前停滞转地图寻路](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/taiji-map-recovery.png) · [侯青对话与场内续打](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-taiji-houqing.png) · [达摩洞余晖与冷龙峰葛木寒](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-damo.png) · [白帝江关罗芬](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-baidi.png) · [荒血路康疑](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-huangxue.png) · [巨冥湾钱宗龙与过关分支](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-juming.png) · [独孤九登船与虎翼突袭](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-juming-boat.png) · [九老洞魏华](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-jiulao.png)
  - 在 BJX 主窗口的「添加任务」中按副本或首领名选择内置副本。已有同 ID 的本机版本优先使用。
  - [一之窟苏什规避、蛇路回营与芭德跟随](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-yizhi-last.png) · [阆风悬城柳公子拉距与场界](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-liugongzi.png) · [召请姓名复核与小地图完整楼层](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-shared-hud.png) · [骆耀阳地图弹窗与目录查询](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-map-target-query.png) · [侠客快捷栏、队伍实名、选敌与行走提示](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-shortcut-slots.png) · [浅色小地图地名双重识别](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-pale-map.png) · [苏什地面技能与个人箱逐件拾取](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-late-combat-loot.png) · [苏什实测躲红带、出震荡圈与击退回跟](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-sushi-final.png) · [芭德让坦克先手和被吹后的跟随](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-bade-tank.png) · [跨角色入本时的左上姓名复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-cross-hud.png) · [滚动名册和点选绿标核对](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-cross-roster.png) · [一之窟六首领完整挑战与骑乘过渡](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-complete-six.png)
  - [九老洞前三连打](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-jiulao-later.png) · [钟不归转火寒山剑](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-zhong-sword.png) · [自动站背与 15 尺站位](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-autoposition.png) · [洛阳之战前二](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-luoyang.png) · [首领个人掉落与拾取](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot.png) · [未核宝箱接续](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot-resume.png) · [已有进度补领与条件退本](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-existing-chest.png) · [BJX 主窗口掉落汇总与通知](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-report.png)
  - [名册单字残名与预选人数](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-roster-single.png) · [十人姓名越界与旋转近身回弹](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-rebound.png) · [桌面掉落收据与中止汇总](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot-receipt.png)
  - [一之窟重伤免费回营、按进度重试与营地寻路](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-death-reentry.png)
  - [收起世界聊天与系统拾取回执](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/world-chat.png) · [吃鸡前复核旗舰输出心法](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/royale-output.png) · [每个副本一条 QQ 汇报](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/dungeon-qq.png)
  - [一之窟剧情寻路后等待目标区并重新核队](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-path-arrival.png) · [旋转首领击败后核停、掉落和重开接续](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-receipt.png) · [个人宝箱领空与数量未核实的掉落汇总](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-chest-cleared.png) · [用同次金色系统拾取消息核数](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot-system.png) · [复查旧宝箱与保留来源回执](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot-preserve.png) · [战后停步与同本原生寻路复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-path-verify-stop.png) · [6/9 涅槃窟小地图复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-nirvana-map.png) · [本内核对一之窟大地图并恢复原进度](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-atlas-entry.png) · [6/9 地名模糊时骑乘找伍靖远](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-atlas-ride.png) · [各阶段独立核图和寻找实名首领](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-stage-atlas.png) · [题字、地标及关闭已开地图](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-atlas-title.png) · [满进度核图、核查末箱并退本](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-atlas-finish.png) · [物品行与透出的骑乘技能文字](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-loot-card-boundary.png) · [芭德蛇路前关闭助手与图标核实](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-bade-assistant.png) · [芭德到场、近身跟随与坦克先手](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-bade-pull.png) · [本内冷启动的头像姓名核对](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-portrait-edge.png) · [选角入场后的推送和秘境角色核实](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-login-instance.png) · [开场实名首领近距分支与原升降台路线](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-near-first.png) · [自有侠客卡出战章压住体力时的识别](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-roster-stamina.png) · [旋转开场衔接与行走回执](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-opening.png) · [营地追踪页的进度与出口复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-camp-evidence.png) · [韦柔丝和宋泉各自的开走时机](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-start-mode.png) · [旋转续打停步、游戏回执与中止](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-reenter.png) · [第九张侠客选中后在原页确认召请](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-roster-ninth.png) · [首领姓名与距离的同帧复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-boss-title.png) · [旋转开启后复核首领和金锁](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-orbit-target-receipt.png) · [伍靖远路上核图、选目标与下马](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-ride-road.png) · [独立核对通关进度与分数](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-fixed-progress.png) · [苏什击退后丢失目标与重新开战](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-sushi-lost.png) · [苏什技能空档跟随](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-sushi-distance.png) · [召请列表翻页与冷启动关闭旧表单](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-roster-title.png) · [按进度骑乘、芭德剧情及全部自由拾取](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/encounter-stage-finish.png)
  - [签到抽取与奖励提示移位后的复核](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/signin-reward.png)
  - [选角入场与本人头像核验](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/login-role-confirmation.png) · [登录协议与人工验证](.archify/workflow-bjx-ten-solo-review-20261126/manual-preview/login-manual-confirmation.png)
  - [十人普通单刷首领实测记录](docs/ten-solo-boss-research.md)
- [签到奖励弹窗处理路线图](.archify/workflow-bjx-signin-recovery-20261127/bjx-session-route.html)（[预览图](.archify/workflow-bjx-signin-recovery-20261127/visual-check/bjx-session-route.visual-check.2048x1320.light.png) · [签到局部图](.archify/workflow-bjx-signin-recovery-20261127/manual-preview/sign-in.png) · [验证记录](.archify/workflow-bjx-signin-recovery-20261127/validation.json)）
- [桌面通知与功能市场路线图](.archify/workflow-bjx-desktop-tools-20261123-152949/bjx-desktop-route.html)（[预览图](.archify/workflow-bjx-desktop-tools-20261123-152949/review/bjx-desktop-route.visual-check.1440x900.light.png)）
- [JJC 2 对 2 连排与结算路线图](.archify/workflow-bjx-jjc-quota-exit-20261125-115828/bjx-jjc-route.html)（[预览图](.archify/workflow-bjx-jjc-quota-exit-20261125-115828/visual-check/bjx-jjc-route.visual-check.2048x1320.light.png) · [验证记录](.archify/workflow-bjx-jjc-quota-exit-20261125-115828/validation.json)）
- [可编辑连招路线图](.archify/workflow-bjx-key-cycle-20261123-104225/bjx-key-cycle-route.html)（[预览图](.archify/workflow-bjx-key-cycle-20261123-104225/visual-check/bjx-key-cycle-route.visual-check.2048x1320.light.png)）
- [领茶饼和侠客饮茶路线图](.archify/workflow-bjx-tea-20261124-114725/bjx-tea-route.html)（[预览图](.archify/workflow-bjx-tea-20261124-114725/visual-check/bjx-tea-route.visual-check.2048x1320.light.png) · [验证记录](.archify/workflow-bjx-tea-20261124-114725/validation.json)）
- [架构取舍](docs/architecture.md)
- [启动、登录与账号切换](docs/account-session.md)
- [任务前维护检查与邮件](docs/server-check.md)
- [魔盒与官网公开接口](docs/server-status-research.md)
- [GitHub 联网更新](docs/github-update.md)
- [朋友内测与打包](docs/beta-testing.md)
- [安装与构建](docs/installation.md)
- [公开源码包与隐私范围](docs/publishing.md)
- [第三方组件与素材许可](THIRD_PARTY_NOTICES.md)
- [路线](docs/roadmap.md)
- [怎么补一张模板](docs/capture.md)
- [单人副本脚本](scripts/README.md)

## 本地账号表

打开仓库根目录的 `accounts.csv` 填写资料；新拉取仓库时，将空白模板 [accounts.example.csv](accounts.example.csv) 复制为 `accounts.csv`，保留已有资料。

| 列 | 填写内容 |
| --- | --- |
| 账号 | 登录用的账号，按原样填写并保留前导零 |
| 密码 | 登录密码，按原样填写 |
| 区服 | 游戏选服页显示的服务器名；需先选大区时填写「大区/服务器名」 |
| 角色名称 | 角色选择界面显示的完整名称 |
| 备注 | 可留空，例如账号用途 |

一行对应一个角色，同一账号多个角色就填写多行，重复对应账号、密码和区服。登录任务里的行号从 1 开始，不包含表头；空行保留行号，选择空行会报错。推荐保存为 CSV UTF-8，支持带或不带 BOM；也兼容带 BOM 的 UTF-16LE 和 Excel 保存的无 BOM GB18030/GBK。读取时严格校验编码和中文表头，不改写原文件。用 Excel 导入时将所有列设为文本，避免账号、密码被转成数字或公式。账号前导零和密码首尾空格原样保留。

`accounts.csv` 中的资料为明文，只留在本机，已加入 Git 忽略；仓库仅保留空白模板。本开发版的登录／换号任务会读取所选行，密码不进入命令行、任务流水线、剪贴板或 Maa `InputText` 日志。画面可见账号仍可能被 OCR 日志或截图记录，分享日志前需要检查。完整字段规则见 [账号流程说明](docs/account-session.md)。

## 范围

现有日常任务从已经登录的主界面开始接手。本候选版另提供启动、账号登录与换号流程；验证码、短信验证和扫码由用户手动完成，程序等待后继续核对页面。两不同账号的一轮登录、换号及正常关闭已通过本机验证；其他分辨率、实际验证码和长期无人值守仍需分别验证。

只做窗口画面和模拟输入。内存读取、注入、改封包不在这个项目里。

自动化操作违反剑网3的使用协议，账号仍可能受到限制。

## 许可

BJX 自有代码和文档使用 MIT。MaaFramework、MXU、OCR 上游、路线图查看器与字体分别遵循自己的许可证，完整范围和许可副本见 [第三方声明](THIRD_PARTY_NOTICES.md)。游戏截图不适用 BJX 的 MIT 许可，公开源码包排除这些本地回归样本。
