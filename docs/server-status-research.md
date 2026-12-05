# 剑网 3 开服状态接入调研

核查日期：2026-11-12，Asia/Shanghai。本文件只记录公开接口调查与验证；生产接入及验收由任务实现另行记录。调研未读取账号表、密码、邮箱或本机配置。

## 结论

可以读取开服状态。魔盒 JX3BOX 首页有正在使用的 HTTP 接口；JX3API 是另一个独立的数据服务，也有免费状态查询。根据用户“区服统一开服维护，只查一个即可”的补充，BJX 固定查询唯我独尊作为代表服，维护时跳过后续任务并发邮件；无需配置账号区服，不采用轮询等开服方案。实际接入见 [维护检查说明](server-check.md)。周一、周四只能用作维护提醒条件，不应直接判定停服或写死恢复时刻。

## 魔盒首页使用的接口

```text
GET https://spider2.jx3box.com/api/spider/server/server_state
```

该路径来自魔盒自有仓库的 `getServers()`，域名来自公共配置 `__spider2`。请求不带参数，返回各区服记录。本轮在不提供 Cookie、Token 或游戏凭据的情况下得到 HTTP 200。它是已验证可访问的首页数据接口；本轮没有找到针对外部应用的调用频限、服务可用性承诺或稳定版本合同，不能由一次无鉴权成功推导出永久无限调用。[首页请求源码](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/service/spider.js)、[服务域名配置](https://github.com/JX3BOX/jx3box-common/blob/74421081f9e8367635b0e6fa0649f06d7448a5bc/data/jx3box.json)

| 字段 | 已核实含义与使用边界 |
| --- | --- |
| `zone_name` | 大区名称，用于避免不同大区同名匹配 |
| `server_name`、`main_server` | 服务器名称、主服名称；魔盒前端优先展示 `main_server` |
| `connect_state` | 魔盒展示开服状态所使用的布尔值；不能证明账号认证、排队或客户端版本检查一定成功 |
| `heat` | 魔盒界面映射：`6` 流畅、`7` 繁忙、`8` 爆满、`3` 维护 |
| `maintain_time` | 响应包含此 Unix 时间字段，但本轮未找到其精确定义；不可当作官方预计维护结束时间 |
| `delay` | 响应包含此字段；BJX 的开服判断不需要依赖它 |

以上名称选择、状态读取和 `heat` 映射可由魔盒组件及中文语言包核对。[开服展示组件](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/views/index/components/servers.vue)、[中文状态文案](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/locale/zh-CN/index.js)

北京时间 **2026-11-12 11:33** 的实测返回 22 条记录。其中「电信区 / 唯我独尊」和「双线区 / 天鹅坪」均为 `connect_state=true`、`heat="7"`，即该次查询显示开放且繁忙。这是查询时刻的快照，不能当作持续状态。[实测数据端点](https://spider2.jx3box.com/api/spider/server/server_state)

魔盒的 NODE Swagger 文档不是这个 Spider 接口的说明。本轮检查其 v1/v2 定义，未发现该开服路径；不要从 NODE 文档缺少条目得出魔盒没有开服接口。[NODE 文档](https://node.jx3box.com/documentation)

## 合服名称和冲突状态的处理

14:16 的第二次公开查询仍为 22 条。响应没有 `alias` 字段，所有条目的 `server_name` 与 `main_server` 相同，因此**本次样本不能证明该接口会完整枚举旧服名或合服别名**。记录中的主服名称可用于匹配，但不能把用户填写的任意旧服名自动当成当前主服。魔盒的静态 `server_zone.json` 仍含「电信五区」等旧名称，不能直接覆盖实时接口的「电信区」。[状态接口](https://spider2.jx3box.com/api/spider/server/server_state)、[魔盒静态大区数据](https://github.com/JX3BOX/jx3box-data/blob/master/data/server/server_zone.json)

西山居官方数据互通查询页接受 GET 参数 `server`。查询「满江红」和「唯我独尊」，均显示同组为电信区的「唯我独尊、满江红、侠客行、百无禁忌」。这是独立的合服资料；该页返回 HTML，没有经本轮核实的稳定 JSON 合服 API。可以给用户提供查询入口，初版不必为了容忍旧服名而抓取网页猜测映射。[官方查询：满江红](https://zt.xoyo.com/jx3/server/?server=%E6%BB%A1%E6%B1%9F%E7%BA%A2)、[官方查询：唯我独尊](https://zt.xoyo.com/jx3/server/?server=%E5%94%AF%E6%88%91%E7%8B%AC%E5%B0%8A)

以下是 BJX 的保守判定建议，**不是魔盒保证的服务端合同**：

| `connect_state` | `heat` | BJX 判定 |
| --- | --- | --- |
| 布尔 `true` | `6`、`7`、`8` | 开放；繁忙或爆满不等同于维护 |
| 布尔 `false` | `3` | 维护 |
| 其他组合、缺字段、无法解析 | 任意 | 无法确认，不自动放行 |

对同一目标服的多条记录，必须大区、主服身份和状态一致才可归并；多大区同名、互相矛盾、目标服不存在均归为无法确认。此时邮件应写「无法确认开服状态，已跳过」，不能写成「服务器正在维护」。不要复制前端 `!!raw` 真值转换：字符串 `"false"` 在 JavaScript 中为真，未知值应严格拒绝。

第二次查询观察到的四组状态均一致：`false/3` 3 条、`true/6` 3 条、`true/7` 11 条、`true/8` 5 条。没有实测到冲突记录；冲突处理是对接口异常的设计选择，不是已观察到的服务端行为。[前端状态处理依据](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/views/index/components/servers.vue)

## 独立备选：JX3API

```text
GET https://www.jx3api.com/server/status/check?server=唯我独尊&type=2
```

当前站点 OpenAPI 将此接口标为 `x-level: 0`，参数 `server` 可选；`type=1`（默认）取状态合集，其他值查询西山居服务器列表，并注明 **60 秒缓存**。这与魔盒不是同一家服务。本轮两种模式都在未提供 Token 时返回 HTTP 200 / `code=200`。[当前 OpenAPI](https://www.jx3api.com/openapi)、[服务主页](https://www.jx3api.com/)

实测响应结构也不同：

- `type=1`：`data` 是数组；目标记录包含 `server`、`zone`、数值 `status=1`、`lasttime`、`shuttime`。
- `type=2`：`data` 是对象；目标记录为 `zone="电信区"`、`server="唯我独尊"`、`status="拥挤"`。

接入时应按确定的模式解析，未知字符串、缺字段或缺目标服均归为「未知」，不可用字段真值自动放行。当前官方 TypeScript SDK 仍出现 `/data/status/check` 及不同返回类型约定，实施时应依据当前 OpenAPI和实际返回复核，不能直接照旧 SDK 猜测结构。[SDK 状态模块](https://github.com/JX3API/JX3API-TS/blob/main/src/modules/status.ts)

## 其他已经核实的可用接口

下表均为公开 GET，实测未附带 Cookie、Token 或游戏账号。魔盒接口是第三方站点数据，西山居域名接口才是游戏运营方服务；JX3API 也不能称作「剑网 3 官方 API」。示例中的 `per=1` 用于控制数据量，具体分页限制以提供方文档为准。

| 提供方 / 用途 | URL 与参数示例 | 主要返回字段与用途 | 实测及边界 |
| --- | --- | --- | --- |
| 西山居：当前大区和服务器列表 | `https://ws.xoyo.com/core/jx3server/get_records` | `status`、`data.records[大区].id`、`data.records[大区].servers[服名].id`；可用于区服选择、名称校验 | HTTP 200，`status=1`，无界区/双线区/电信区共 16 服。它不提供实时开服状态，也不是完整旧服名表 |
| 西山居：数据互通查询 | `https://zt.xoyo.com/jx3/server/?server=满江红` | HTML 中的当前大区、同组服名 | 可供用户核对合服；结构可能改版，不是稳定 JSON 合同 |
| 魔盒：游戏公告 / 更新新闻 | `https://cms.jx3box.com/api/cms/game/news?client=std&per=3` | `code=0`、`data.list[].post_title/post_url/post_date`、分页字段；可在维护邮件附官方公告链接 | HTTP 200，当前前三条包括 11 月 12 日维护公告；聚合数据不是官方实时开服依据 |
| 魔盒：地图资料 | `https://node.jx3box.com/v2/map/list?client=std&per=1` | `code=0`、`data.list[].ID/Name/DisplayName/MapType/RegionName`、`total/page/pageSize` | HTTP 200；可用于地图名称、资料展示，不返回玩家实时坐标 |
| 魔盒：技能资料 | `https://node.jx3box.com/v2/skill?client=std&per=1&with_parse=false` | `data.list[].SkillID/Level/Name/IconID/Desc` 等 | HTTP 200；技能数据库，不是当前技能冷却、战斗状态或 Boss 实时面向 |
| 魔盒：物品资料（含无界） | `https://node.jx3box.com/v2/item?client=wujie&per=1` | `data.rows[].id/Name/IconID/Quality`、`has_more/next_cursor` | HTTP 200；普通分页限制前三页，每页最多 100 条，更多数据用返回游标；不是玩家背包 |
| 魔盒：活动资料 | `https://cms.jx3box.com/api/cms/pvx/event?_no_page=1` | `data[]` 的 `name/type/start_time/end_time/status/link/is_show_index` | HTTP 200；同时含历史活动及魔盒社区活动，需按日期与类型筛选，不可全当成游戏正在进行的活动 |
| 魔盒：日期日历归档 | `https://cms.jx3box.com/api/cms/calendar/archive/2026/11/12?client=std` | `code=0`、`data` | HTTP 200，但本次 `data=[]`；空数据不能推断当天无游戏活动 |

官方区服列表的 URL 与字段读取可在西山居发布的选择组件中核对。[西山居区服组件源码](https://zhcdn01.xoyo.com/xassets/com/jx3/serverlist/v2/server.js)、[官方组件说明](https://xfe.seasungame.com/index.php?a=show&c=index&catid=1757&id=32&m=content)。官方返回的 16 个区服在本轮魔盒状态响应中均能精确匹配；魔盒另有 6 条记录，含缘起、国际服和其他服，因此不能直接把整张状态表当作无界当前选服清单。

魔盒新闻及日历接口来自它的 CMS service；当前新闻组件使用 CMS 路径。[CMS 请求源码](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/service/cms.js)、[新闻组件](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/views/index/components/news.vue)。活动请求和筛选来自首页源码。[活动请求](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/service/index.js)、[活动组件](https://github.com/JX3BOX/index/blob/b630e5d931e3c4df71cba1072e79e50164c6f29e/src/views/index/components/activity.vue)。地图、技能和物品参数/分页依据：[NODE v2 OpenAPI](https://node.jx3box.com/v2/docs/swagger.json)。

不建议直接接旧的 `spider2.../api/spider/jx3news?client=std`：虽然它返回 HTTP 200，但本轮最前面的维护公告仍是 3 月。另一个旧源码中的 `/api/cms/game/daily` 本轮使用 `client=std` 及 `date` 两种查询都返回 400；参数尚未核实，不把它列为已可用的日常接口。

上述接口没有经验证的「读取当前账号角色在线状态、背包、当前 UI、实时坐标、Boss 面向、代替客户端登录/换号」能力。BJX 的本地识别和登录流程仍需要负责这些实时状态；数据库中的地图或技能资料不能替代实机判断。

## 维护时段与 BJX 本轮接入策略

官网近期列出了 11 月 9 日和 11 月 5 日的例行维护公告，对应周一、周四；也列出 11 月 2 日维护延迟补偿。它们支持「常在周一、周四维护」这一经验，但不足以形成固定开关服时间规则。第二次调查已从魔盒当前 CMS 新闻接口获得 11 月 12 日维护公告的官方链接，但仍未核实正文，不推断当天具体维护起止时刻。[剑网 3 官网](https://jx3.seasungames.cn/)、[11 月 12 日维护公告入口](https://jx3.xoyo.com/index/index.html#/article-details?kid=1335923)

以下为最新用户要求对应的行为与实现建议；本调研文件不声称生产验收已经完成：

1. 在游戏任务开始前只查魔盒中的电信区／唯我独尊，以此代表同步维护的区服；不读取账号表、不请求官网名单，也不聚合其他区服。响应异常或代表服字段矛盾归为无法确认。
2. 使用「开放 / 维护 / 未知」三种状态。HTTP 失败、接口改版、目标服缺失或返回矛盾均为未知，保留可见原因。
3. 维护时直接跳过后续队列，并发送一条邮件提醒，包含代表服、检测时间和状态；不重复提交密码、不持续轮询等开服。
4. 未知时建议同样跳过并提醒，但邮件必须明确写成「无法确认」，与维护区分。开放时继续正常任务，由游戏页面复核实际登录状态。
5. 维护、未知或用户取消不应被记为任务成功，也不应触发仅成功后执行的关机等动作。邮件发送失败需如实显示，不能因此继续游戏任务。
6. 周一、周四上午可额外显示维护提醒；其他日期照常检查，覆盖临时维护。对维护公告的预计时间仅作展示，不作为自动放行依据。

本调研仅修改此文档，未改任务代码或配置；生产接入时仍需由实现任务同步路线图。
