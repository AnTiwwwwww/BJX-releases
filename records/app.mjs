import {
  gameDay, shiftDay, weekOf, shortDate, visibleTasks, progressOf, taskPeriod,
  resetsOnFriday, needsWeeklyPresets, addWeeklyPresets, newTask, newToken, newRole, parseAmount,
  isLegacyRaidTask, legacyRaidCompleted, raidCompletions, setRaidCompletion,
} from "./model.mjs";
import { inDesktop, panelFetch } from "./bridge.mjs";

const byId = id => document.getElementById(id);
const status = byId("save-status");
const notice = byId("notice");
const dialog = byId("editor");
const editorName = byId("entry-name");
const editorServer = byId("entry-server");
const recordDay = byId("record-day");
const saveEditor = byId("save-editor");
const retireTask = byId("retire-task");
const periodTitles = { daily: "日常", weekly: "周常" };

let state;
let selectedRoleId;
let selectedDay;
let currentDay = gameDay();
let editor;
let writes = Promise.resolve();
let pendingWrites = 0;
let raidLookup;
let loading = false;

function element(tag, text = "", className = "") {
  const node = document.createElement(tag);
  node.textContent = text;
  node.className = className;
  return node;
}

function button(text, action, focusKey) {
  const node = element("button", text, "quiet");
  node.type = "button";
  if (focusKey) node.dataset.focus = focusKey;
  node.addEventListener("click", action);
  return node;
}

function displayMessage(node, message = "") {
  node.textContent = message;
  node.hidden = message.length === 0;
}

function updateStatus(text, kind) {
  status.textContent = text;
  status.dataset.state = kind;
}

async function request(path, options) {
  try {
    return await panelFetch(path, options);
  } catch {
    throw new Error("本机记录服务已断开，请重新打开「角色记录」。");
  }
}

async function readResponse(response) {
  const result = await response.json();
  if (!response.ok) throw new Error(result.error || "本机记录读取或保存失败。");
  return result;
}

function commit(change) {
  pendingWrites++;
  const pending = writes.then(async () => {
    updateStatus("正在保存", "saving");
    for (let attempt = 0; attempt < 3; attempt++) {
      const draft = structuredClone(state);
      change(draft);
      const response = await request("/api/records", {
        method: "PUT",
        headers: { "Content-Type": "application/json", "X-BJX-Records": "1" },
        body: JSON.stringify(draft),
      });
      if (response.status === 409) {
        // Replay the single user edit on top of the latest records from another tab.
        state = await response.json();
        continue;
      }
      state = await readResponse(response);
      displayMessage(notice);
      updateStatus("已保存到本机", "saved");
      render();
      return;
    }
    throw new Error("记录刚被另一页面修改。请再试一次。");
  });
  writes = pending.catch(() => {
    updateStatus("保存未完成", "error");
    render();
  }).finally(() => {
    pendingWrites--;
  });
  return pending;
}

function reportWrite(error) {
  displayMessage(notice, error.message);
}

function getRow(rows, id) {
  const row = rows.find(value => value.id === id);
  if (!row) throw new Error("这条记录已发生变化，请重新选择。");
  return row;
}

function displayDate() {
  return selectedDay || currentDay;
}

function renderRoles(role, day, raids) {
  const choices = state.characters.map(character => {
    const daily = visibleTasks(character, "daily", day);
    const weekly = visibleTasks(character, "weekly", day);
    const icon = element("span", Array.from(character.name)[0], "role-icon");
    icon.setAttribute("aria-hidden", "true");
    const details = element("span");
    details.append(element("span", character.name, "role-item-name"));
    if (character.server) details.append(element("span", character.server, "role-item-details"));
    const raidDone = raidCompletions(character, day);
    const weeklyDone = progressOf(weekly, "weekly", day) + raidDone.length;
    const progress = "日 " + progressOf(daily, "daily", day) + "/" + daily.length +
      " · 周 " + weeklyDone + "/" + (weekly.length + raids.length);
    details.append(element("span", progress, "role-item-details role-item-progress"));
    const control = button("", () => {
      selectedRoleId = character.id;
      render();
    }, "role-" + character.id);
    control.className = "role-choice";
    control.setAttribute("aria-current", String(character.id === role.id));
    control.append(icon, details);
    return control;
  });
  byId("role-list").replaceChildren(...choices);
}

function taskRow({ key, name, checked, refresh, change, edit }) {
  const row = element("li", "", "task-row");
  const label = element("label");
  const toggle = element("input");
  toggle.type = "checkbox";
  toggle.checked = checked;
  toggle.dataset.focus = "check-" + key;
  row.dataset.done = String(checked);
  toggle.addEventListener("change", () => {
    row.dataset.done = String(toggle.checked);
    change(toggle.checked).catch(reportWrite);
  });

  const title = element("span", name);
  const details = element("span");
  details.append(title);
  if (refresh) {
    const schedule = element("small", refresh, "task-reset");
    title.id = "task-name-" + key;
    schedule.id = "task-reset-" + key;
    details.append(schedule);
    toggle.setAttribute("aria-labelledby", title.id);
    toggle.setAttribute("aria-describedby", schedule.id);
  }
  label.append(toggle, details);
  row.append(label);
  if (edit) {
    const control = button("编辑", edit, "edit-" + key);
    control.setAttribute("aria-label", "编辑" + name);
    row.append(control);
  }
  return row;
}

function appendRaidRows(list, role, day, raids, completed) {
  const week = weekOf(day);
  for (const [index, name] of raids.entries()) {
    list.append(taskRow({
      key: "raid-" + week + "-" + index,
      name,
      checked: completed.includes(name),
      refresh: "武林通鉴十人 · 周一、周五刷新",
      change: checked => commit(draft => {
        if (!draft.raid_weeks?.[week]?.includes(name)) {
          throw new Error("该周副本名单已变化，请重新选择。");
        }
        setRaidCompletion(getRow(draft.characters, role.id), day, name, checked);
      }),
    }));
  }
  if (!raids.length) {
    const item = element("li", "", "raid-note");
    if (week !== weekOf(currentDay)) {
      item.textContent = "该周的武林通鉴名单未保存在本机。";
    } else if (raidLookup?.week === week && raidLookup.error) {
      item.append(element("span", raidLookup.error));
      item.append(button("重试", () => refreshRaidRotation(true), "retry-raids"));
    } else {
      item.textContent = "正在获取本周武林通鉴名单";
    }
    list.append(item);
  }
  if (legacyRaidCompleted(role, day)) {
    list.append(element("li", "旧版「武林通鉴十人」已勾选。", "raid-note"));
  }
}

function renderChecklist(role, group, day, raids = []) {
  const title = periodTitles[group];
  const tasks = visibleTasks(role, group, day);
  const panel = byId(group);
  const header = element("div", "", "sheet-heading");
  const heading = element("h2", title);
  heading.id = group + "-heading";
  const checkedRaids = group === "weekly" ? raidCompletions(role, day) : [];
  const done = progressOf(tasks, group, day) + checkedRaids.length;
  const total = tasks.length + raids.length;
  header.append(heading, element("span", done + " / " + total, "completion"));

  const monday = weekOf(day);
  const range = group === "daily" ? shortDate(day) : shortDate(monday) + " – " + shortDate(shiftDay(monday, 6));
  const label = element("p", range, "period-label");
  const meter = element("progress");
  meter.max = Math.max(1, total);
  meter.value = done;
  meter.setAttribute("aria-label", title + "完成进度");

  const list = element("ul", "", "task-list");
  for (const task of tasks) {
    const period = taskPeriod(task, group, day);
    const refresh = resetsOnFriday(task) ? "周一、周五刷新" : "周一刷新";
    list.append(taskRow({
      key: task.id,
      name: task.name,
      checked: task.done.includes(period),
      refresh: group === "weekly" ? refresh : "",
      change: checked => commit(draft => {
        const character = getRow(draft.characters, role.id);
        const record = getRow(character.tasks[group], task.id);
        const periods = new Set(record.done);
        if (checked) periods.add(period);
        else periods.delete(period);
        record.done = [...periods].sort();
      }),
      edit: () => openEditor({ kind: "task", roleId: role.id, group, row: task }),
    }));
  }
  if (group === "weekly") appendRaidRows(list, role, day, raids, checkedRaids);
  else if (!total) list.append(element("li", "还没有" + title + "条目", "no-tasks"));
  const actions = element("div", "", "task-actions");
  actions.append(button("添加" + title, () => openEditor({ kind: "task", roleId: role.id, group }), "add-" + group));
  panel.replaceChildren(header, label, meter, list, actions);
}

function amountField(role, currency, week, field, label) {
  const input = element("input", "", "amount");
  input.type = "text";
  input.inputMode = "numeric";
  input.autocomplete = "off";
  input.maxLength = 16;
  input.placeholder = "未填写";
  const value = field === "owned" ? currency.owned : currency.remaining[week];
  input.defaultValue = value == null ? "" : String(value);
  input.dataset.focus = currency.id + "-" + field;
  input.setAttribute("aria-label", currency.name + " " + label);
  input.addEventListener("input", () => {
    input.setCustomValidity("");
    updateStatus("编辑中", "saving");
  });
  input.addEventListener("keydown", event => {
    if (event.key === "Enter") input.blur();
  });
  input.addEventListener("change", () => {
    let value;
    try {
      value = parseAmount(input.value.trim());
    } catch (error) {
      input.setCustomValidity(error.message);
      input.reportValidity();
      displayMessage(notice, error.message);
      return;
    }
    // Treat the submitted value as the baseline when another field triggers rendering.
    input.defaultValue = input.value;
    commit(draft => {
      const row = getRow(getRow(draft.characters, role.id).tokens, currency.id);
      if (field === "owned") row.owned = value;
      else if (value === null) delete row.remaining[week];
      else row.remaining[week] = value;
    }).catch(reportWrite);
  });
  return input;
}

function renderCurrencies(role, week) {
  const label = week === weekOf(currentDay) ? "本周剩余可得" : "该周剩余可得";
  byId("remaining-heading").textContent = label;
  const rows = role.tokens.map(currency => {
    const row = element("tr");
    const name = element("td");
    const edit = button(currency.name, () => openEditor({ kind: "token", roleId: role.id, row: currency }),
      "edit-" + currency.id);
    edit.classList.add("currency-name");
    edit.setAttribute("aria-label", "编辑代币 " + currency.name);
    name.append(edit);
    const owned = element("td");
    owned.append(amountField(role, currency, week, "owned", "当前持有"));
    const remaining = element("td");
    remaining.append(amountField(role, currency, week, "remaining", label));
    row.append(name, owned, remaining);
    return row;
  });
  if (!rows.length) {
    const row = element("tr");
    const message = element("td", "还没有代币记录", "currency-missing");
    message.colSpan = 3;
    row.append(message);
    rows.push(row);
  }
  byId("currency-list").replaceChildren(...rows);
}

function render() {
  if (!state) return;
  const active = document.activeElement;
  const focusKey = active?.dataset.focus;
  const amountDraft = active?.classList.contains("amount") && active.value !== active.defaultValue ? active.value : null;
  const role = state.characters.find(item => item.id === selectedRoleId) || state.characters[0];
  byId("empty").hidden = Boolean(role);
  byId("workspace").hidden = !role;
  if (!role) return;

  selectedRoleId = role.id;
  const day = displayDate();
  const week = weekOf(day);
  const raids = state.raid_weeks?.[week] ?? [];
  recordDay.max = currentDay;
  recordDay.value = day;
  byId("today").hidden = !selectedDay;
  byId("role-name").textContent = role.name;
  displayMessage(byId("role-server"), role.server);
  renderRoles(role, day, raids);
  renderChecklist(role, "daily", day);
  renderChecklist(role, "weekly", day, raids);
  renderCurrencies(role, week);

  if (focusKey && !dialog.open) {
    const target = document.querySelector('[data-focus="' + CSS.escape(focusKey) + '"]');
    if (target) {
      if (amountDraft !== null) target.value = amountDraft;
      target.focus({ preventScroll: true });
    }
  }
}

function openEditor(details) {
  editor = details;
  const { kind, group, row } = editor;
  const label = kind === "role" ? "角色" : kind === "token" ? "代币" : periodTitles[group];
  byId("editor-title").textContent = (row ? "编辑" : "添加") + label;
  byId("entry-name-label").textContent = kind === "task" ? "条目名称" : label + "名称";
  editorName.value = row?.name || "";
  editorName.setCustomValidity("");
  editorServer.value = row?.server || "";
  byId("server-field").hidden = kind !== "role";
  retireTask.hidden = kind !== "task" || !row;
  displayMessage(byId("editor-error"));
  dialog.showModal();
  editorName.focus();
  if (row) editorName.select();
}

async function refreshRaidRotation(force = false) {
  const week = weekOf(currentDay);
  if (!state?.characters.length || state.raid_weeks?.[week]) return;
  if (raidLookup?.week === week && (raidLookup.pending || (!force && Date.now() < raidLookup.retryAt))) return;
  const lookup = { week, pending: true, error: "", retryAt: 0 };
  raidLookup = lookup;
  render();
  try {
    const response = await request("/api/raid-rotation", { headers: { "X-BJX-Records": "1" } });
    if (response.status === 404) throw new Error("请重新启动本机角色记录服务以更新副本名单。");
    const rotation = await readResponse(response);
    if (rotation.week !== week || weekOf(gameDay()) !== week) return;
    await commit(draft => {
      draft.raid_weeks ??= {};
      draft.raid_weeks[week] ??= rotation.names;
    });
  } catch (error) {
    lookup.error = error.message;
    lookup.retryAt = Date.now() + 5 * 60_000;
  } finally {
    lookup.pending = false;
    render();
  }
}

function ensureUnique(rows, name, id, server) {
  if (rows.some(row => row.id !== id && row.name === name && (server === undefined || row.server === server))) {
    throw new Error("已有同名记录。");
  }
}

async function saveDialog(change, afterSave) {
  const submitted = editor;
  saveEditor.disabled = true;
  retireTask.disabled = true;
  try {
    await commit(change);
    if (editor === submitted) dialog.close();
    if (afterSave) afterSave();
  } catch (error) {
    if (editor === submitted && dialog.open) displayMessage(byId("editor-error"), error.message);
    else reportWrite(error);
  } finally {
    saveEditor.disabled = false;
    retireTask.disabled = false;
  }
}

byId("editor-form").addEventListener("submit", event => {
  event.preventDefault();
  const name = editorName.value.trim();
  const server = editorServer.value.trim();
  if (!name) {
    editorName.setCustomValidity("请输入名称。");
    editorName.reportValidity();
    return;
  }
  const { kind, roleId, group, row } = editor;
  if (kind === "role") {
    const added = row ? null : newRole(name, server);
    saveDialog(draft => {
      ensureUnique(draft.characters, name, row?.id, server);
      if (added) draft.characters.push(added);
      else Object.assign(getRow(draft.characters, row.id), { name, server });
    }, added ? () => {
      selectedRoleId = added.id;
      render();
      void refreshRaidRotation();
    } : null);
  } else {
    const added = row ? null : kind === "task" ? newTask(name) : newToken(name);
    saveDialog(draft => {
      const character = getRow(draft.characters, roleId);
      const entries = kind === "task" ? character.tasks[group] : character.tokens;
      if (group === "weekly" && isLegacyRaidTask({ name })) {
        throw new Error("武林通鉴十人按当周副本分别显示。");
      }
      ensureUnique(entries.filter(entry => !entry.retired), name, row?.id);
      if (added) entries.push(added);
      else getRow(entries, row.id).name = name;
    });
  }
});

retireTask.addEventListener("click", () => {
  const { roleId, group, row } = editor;
  const day = gameDay();
  saveDialog(draft => {
    const character = getRow(draft.characters, roleId);
    getRow(character.tasks[group], row.id).retired = day;
  });
});

editorName.addEventListener("input", () => editorName.setCustomValidity(""));
byId("close-editor").addEventListener("click", () => dialog.close());
byId("empty-add").addEventListener("click", () => openEditor({ kind: "role" }));
byId("add-role").addEventListener("click", () => openEditor({ kind: "role" }));
byId("edit-role").addEventListener("click", () => openEditor({ kind: "role", row: getRow(state.characters, selectedRoleId) }));
byId("add-token").addEventListener("click", () => openEditor({ kind: "token", roleId: selectedRoleId }));
byId("today").addEventListener("click", () => { selectedDay = null; render(); });
recordDay.addEventListener("change", () => {
  if (!recordDay.value || !recordDay.checkValidity()) {
    recordDay.value = displayDate();
    return;
  }
  selectedDay = recordDay.value === currentDay ? null : recordDay.value;
  render();
});

function syncClock() {
  const day = gameDay();
  if (day !== currentDay) {
    currentDay = day;
    render();
  }
  void refreshRaidRotation();
}

setInterval(syncClock, 30_000);
document.addEventListener("visibilitychange", syncClock);
window.addEventListener("online", () => refreshRaidRotation(true));
window.addEventListener("beforeunload", event => {
  const dirtyNumber = [...document.querySelectorAll(".amount")].some(input => input.value !== input.defaultValue);
  if (pendingWrites === 0 && !dirtyNumber) return;
  event.preventDefault();
  event.returnValue = "";
});
// Keep the local listener available while this page is open.
setInterval(() => request("/api/session").catch(() => {}), 90_000);

async function loadRecords() {
  if (loading) return;
  loading = true;
  try {
    state = await readResponse(await request("/api/records"));
    displayMessage(notice);
    updateStatus("本机保存", "saved");
    if (state.characters.some(needsWeeklyPresets)) {
      await commit(draft => {
        for (const role of draft.characters) addWeeklyPresets(role);
      }).catch(reportWrite);
    } else {
      render();
    }
    void refreshRaidRotation();
  } catch (error) {
    updateStatus("读取未完成", "error");
    reportWrite(error);
  } finally {
    loading = false;
  }
}

if (inDesktop) window.addEventListener("bjx-panel-active", () => {
  if (!state) void loadRecords();
});
await loadRecords();
