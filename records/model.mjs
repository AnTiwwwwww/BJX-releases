const hour = 60 * 60 * 1000;
const dayLength = 24 * hour;
const shanghaiOffset = 8 * hour;
const resetOffset = 7 * hour;

const weeklyPresets = [
  { id: "trial", name: "试炼之地" },
  { id: "luoyang-10", name: "洛阳之战十人", friday: true },
  { id: "luoyang-25-normal", name: "洛阳之战二十五人普通" },
  { id: "luoyang-25-heroic", name: "洛阳之战二十五人英雄" },
];

export function gameDay(now = Date.now()) {
  return new Date(now + shanghaiOffset - resetOffset).toISOString().slice(0, 10);
}

export function shiftDay(day, offset) {
  const date = Date.parse(day + "T00:00:00Z");
  return new Date(date + offset * dayLength).toISOString().slice(0, 10);
}

export function weekOf(day) {
  const weekday = new Date(day + "T00:00:00Z").getUTCDay();
  return shiftDay(day, -((weekday + 6) % 7));
}

export function shortDate(day) {
  const [, month, date] = day.split("-");
  return Number(month) + "月" + Number(date) + "日";
}

export function visibleTasks(role, group, day) {
  return role.tasks[group].filter(task =>
    (!task.retired || task.retired > day) && (group !== "weekly" || !isLegacyRaidTask(task)));
}

export function isLegacyRaidTask(task) {
  return task.preset === "wulin-10" || (!task.preset && task.name.replace(/\s+/g, "") === "武林通鉴十人");
}

function weeklyPresetNamed(name) {
  const compactName = name.replace(/\s+/g, "");
  return weeklyPresets.find(preset => preset.name === compactName);
}

export function resetsOnFriday(task) {
  const preset = weeklyPresetNamed(task.name) ?? weeklyPresets.find(preset => preset.id === task.preset);
  return isLegacyRaidTask(task) || Boolean(preset?.friday);
}

export function raidPeriod(day) {
  const monday = weekOf(day);
  const friday = shiftDay(monday, 4);
  return day >= friday ? friday : monday;
}

export function taskPeriod(task, group, day) {
  if (group === "daily") return day;
  return resetsOnFriday(task) ? raidPeriod(day) : weekOf(day);
}

export function progressOf(tasks, group, day) {
  return tasks.reduce((done, task) => done + Number(task.done.includes(taskPeriod(task, group, day))), 0);
}

export function raidCompletions(role, day) {
  return role.raid_done?.[raidPeriod(day)] ?? [];
}

export function setRaidCompletion(role, day, name, checked) {
  const period = raidPeriod(day);
  const history = role.raid_done ??= {};
  const completed = new Set(history[period]);
  if (checked) completed.add(name);
  else completed.delete(name);
  if (completed.size) history[period] = [...completed].sort();
  else delete history[period];
}

export function legacyRaidCompleted(role, day) {
  const period = raidPeriod(day);
  return role.tasks.weekly.some(task => isLegacyRaidTask(task) && task.done.includes(period));
}

export function newTask(name) {
  return { id: crypto.randomUUID(), name, done: [], retired: null };
}

function missingWeeklyPresets(role) {
  return weeklyPresets.filter(preset => !role.tasks.weekly.some(task => task.preset === preset.id));
}

export function needsWeeklyPresets(role) {
  return missingWeeklyPresets(role).length > 0;
}

export function addWeeklyPresets(role) {
  const tasks = role.tasks.weekly;
  for (const preset of missingWeeklyPresets(role)) {
    const existing = tasks.filter(task => !task.preset && weeklyPresetNamed(task.name) === preset);
    if (existing.length) {
      // Reuse the old task and its Monday keys, even if the user retired it.
      for (const task of existing) task.preset = preset.id;
    } else {
      tasks.push({ ...newTask(preset.name), preset: preset.id });
    }
  }
}

export function newToken(name) {
  return { id: crypto.randomUUID(), name, owned: null, remaining: {} };
}

export function newRole(name, server) {
  const role = {
    id: crypto.randomUUID(),
    name,
    server,
    tasks: {
      daily: ["花萼楼签到", "大侠之路每日宝箱", "领取茶饼", "侠客饮茶"].map(newTask),
      weekly: ["大侠之路每周宝箱"].map(newTask),
    },
    tokens: ["飞沙令", "名剑币"].map(newToken),
  };
  addWeeklyPresets(role);
  return role;
}

export function parseAmount(text) {
  if (text === "") return null;
  if (!/^[0-9]+$/.test(text) || !Number.isSafeInteger(Number(text))) {
    throw new Error("请输入非负整数，留空表示未填写。");
  }
  return Number(text);
}
