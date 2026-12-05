import { inDesktop, panelFetch } from "./bridge.mjs";

const byId = id => document.getElementById(id);
const rulesForm = byId("notification-rules");
const emailForm = byId("email-form");
const wecomForm = byId("wecom-form");
const marketList = byId("market-cards");
const profilePicker = byId("market-profile");
const categoryPicker = byId("market-category");
const filePicker = byId("market-file");
const kinds = ["task_result", "royale_balance", "dungeon_loot"];
const channels = ["email", "wecom"];
let market;
let busyMarket = false;
let loadedNotifications = false;
let loadingNotifications = false;

function element(tag, text = "", className = "") {
  const node = document.createElement(tag);
  node.textContent = text;
  node.className = className;
  return node;
}

function status(id, text = "", error = false) {
  const node = byId(id);
  node.textContent = text;
  node.dataset.error = String(error);
}

async function request(path, method = "GET", data) {
  const headers = { "X-BJX-Records": "1" };
  if (data !== undefined) headers["Content-Type"] = "application/json";
  const response = await panelFetch(path, { method, headers, body: JSON.stringify(data) });
  const result = await response.json();
  if (!response.ok) throw new Error(result.error || "BJX 本机服务暂时无法完成操作。");
  return result;
}

function fillNotifications(data, section = "all") {
  if (section === "all" || section === "rules") {
    for (const kind of kinds) {
      for (const channel of channels) rulesForm.elements[kind + "-" + channel].checked = data.rules[kind][channel];
    }
    rulesForm.querySelector('button[type="submit"]').disabled = false;
  }
  if (section === "all" || section === "email") {
    for (const field of ["host", "port", "user", "from", "to"]) emailForm.elements[field].value = data.email[field];
    emailForm.elements.password.value = "";
    emailForm.elements.password.placeholder = data.email.has_password ? "已保存，留空沿用" : "邮箱服务商提供的授权码";
  }
  if (section === "all" || section === "wecom") {
    wecomForm.elements.url.value = "";
    wecomForm.elements.url.placeholder = data.wecom.configured ? "已保存，输入新地址可更换" : "企业微信群机器人的地址";
  }
  for (const channel of channels) {
    byId(channel + "-state").textContent = data[channel].configured ? "已配置" : "待配置";
    document.querySelector('[data-test-channel="' + channel + '"]').disabled = !data[channel].configured;
  }
}

async function loadNotifications() {
  if (loadingNotifications) return;
  loadingNotifications = true;
  status("notification-status", "正在读取本机设置");
  try {
    fillNotifications(await request("/api/notifications"));
    loadedNotifications = true;
    status("notification-status");
  } catch (error) {
    status("notification-status", error.message, true);
  } finally {
    loadingNotifications = false;
  }
}

function bindSave(form, section, values) {
  form.addEventListener("submit", async event => {
    event.preventDefault();
    const submit = form.querySelector('button[type="submit"]');
    submit.disabled = true;
    status("notification-status", "正在保存");
    try {
      fillNotifications(await request("/api/notifications", "PUT", { section, ...values() }), section);
      status("notification-status", "已保存到本机");
    } catch (error) {
      status("notification-status", error.message, true);
    } finally {
      submit.disabled = false;
    }
  });
}

bindSave(rulesForm, "rules", () => ({
  rules: Object.fromEntries(kinds.map(kind => [
    kind, Object.fromEntries(channels.map(channel => [channel, rulesForm.elements[kind + "-" + channel].checked])),
  ])),
}));
bindSave(emailForm, "email", () => Object.fromEntries(new FormData(emailForm)));
bindSave(wecomForm, "wecom", () => Object.fromEntries(new FormData(wecomForm)));

for (const control of document.querySelectorAll("[data-test-channel]")) {
  control.addEventListener("click", async () => {
    control.disabled = true;
    status("notification-status", "正在发送测试通知");
    try {
      await request("/api/notifications/test", "POST", { channel: control.dataset.testChannel });
      status("notification-status", "测试通知已提交到所选渠道");
    } catch (error) {
      status("notification-status", error.message, true);
    } finally {
      control.disabled = false;
    }
  });
}

function updateOptions(select, options, fallback = "") {
  const selected = select.value || fallback;
  select.replaceChildren(...options.map(({ value, label }) => new Option(label, value)));
  if (options.some(option => option.value === selected)) select.value = selected;
}

function fillMarket(data) {
  market = data;
  updateOptions(profilePicker, data.profiles.map(profile => ({ value: profile.id, label: profile.name || "运行配置" })),
    data.current_profile);
  if (!data.profiles.length) profilePicker.replaceChildren(new Option("暂无运行配置", ""));
  const categories = [...new Set(data.catalog.map(task => task.category))];
  updateOptions(categoryPicker, [{ value: "", label: "全部分类" },
    ...categories.map(category => ({ value: category, label: category }))]);

  let note = inDesktop ? "启停会立即更新所选运行配置的任务列表。" :
    "启用的功能会加入所选运行配置，下次打开 BJX 后可在任务列表使用。";
  if (!data.profiles.length) note = "先打开一次 BJX 创建运行配置，再回到这里刷新。";
  else if (!inDesktop && data.client_open) note = "请先关闭 BJX 客户端，再刷新并应用任务选择。";
  byId("market-client-state").textContent = note;
  renderMarket();
}

function renderMarket() {
  if (!market) return;
  const profile = market.profiles.find(item => item.id === profilePicker.value);
  const selected = new Set(profile?.selected ?? []);
  byId("market-profile-busy").hidden = !inDesktop || !profile?.running;
  const query = byId("market-search").value.trim().toLowerCase();
  const category = categoryPicker.value;
  const activeOnly = byId("market-active").checked;
  const visible = market.catalog.filter(task =>
    (!category || task.category === category) && (!activeOnly || selected.has(task.id)) &&
    [task.title, task.description, task.author].some(text => (text || "").toLowerCase().includes(query)));
  marketList.replaceChildren(...visible.map(task => {
    const card = element("article", "", "sheet market-card");
    const meta = [task.source, task.category, task.author, task.version].filter(Boolean).join(" · ");
    card.append(element("p", meta, "card-meta"), element("h3", task.title));
    if (task.description) {
      const details = element("details");
      details.append(element("summary", "功能说明"), element("p", task.description));
      card.append(details);
    }
    const enabled = selected.has(task.id);
    const action = element("div", "", "card-action");
    const control = element("button", enabled ? "停用" : "启用", "quiet");
    control.type = "button";
    control.disabled = busyMarket || !profile || (inDesktop ? profile.running : market.client_open);
    control.setAttribute("aria-label", (enabled ? "停用 " : "启用 ") + task.title);
    control.addEventListener("click", () => changeMarket("/api/market/selection", "PUT", {
      profile: profile.id, task: task.id, enabled: !enabled,
    }, enabled ? "已停用" : "已启用"));
    action.append(control, element("span", enabled ? "已启用" : "可启用", "card-meta"));
    card.append(action);
    return card;
  }));
  byId("market-empty").hidden = visible.length !== 0;
}

async function changeMarket(path, method, data, message = "") {
  if (busyMarket) return;
  busyMarket = true;
  renderMarket();
  status("market-status", method === "GET" ? "正在读取功能列表" : "正在保存");
  try {
    fillMarket(await request(path, method, data));
    status("market-status", message);
  } catch (error) {
    status("market-status", error.message, true);
  } finally {
    busyMarket = false;
    renderMarket();
  }
}

byId("market-search").addEventListener("input", renderMarket);
for (const control of [profilePicker, categoryPicker, byId("market-active")]) control.addEventListener("change", renderMarket);
byId("refresh-market").addEventListener("click", () => changeMarket("/api/market", "GET"));
byId("import-pack").addEventListener("click", () => filePicker.click());
filePicker.addEventListener("change", async () => {
  const [file] = filePicker.files;
  filePicker.value = "";
  if (!file) return;
  try {
    if (file.size > 256 * 1024) throw new Error("功能包须小于 256 KB。");
    const pack = JSON.parse(await file.text());
    await changeMarket("/api/market/import", "POST", pack, "功能包已导入，可在列表中启用。");
  } catch (error) {
    const message = error instanceof SyntaxError ? "功能包的 JSON 格式不正确。" : error.message;
    status("market-status", message, true);
  }
});

function navigate() {
  const marketPage = location.hash === "#market";
  byId("market").hidden = !marketPage;
  byId("notifications").hidden = marketPage;
  for (const link of document.querySelectorAll("[data-page]")) {
    const active = link.dataset.page === (marketPage ? "market" : "notifications");
    if (active) link.setAttribute("aria-current", "page");
    else link.removeAttribute("aria-current");
  }
  if (marketPage) void changeMarket("/api/market", "GET");
  else if (!loadedNotifications) void loadNotifications();
}

window.addEventListener("hashchange", navigate);
if (inDesktop) window.addEventListener("bjx-panel-active", navigate);
setInterval(() => request("/api/session").catch(() => {}), 90_000);
navigate();
