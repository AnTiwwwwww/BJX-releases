export const inDesktop = window.parent !== window && new URLSearchParams(location.search).has("bjx-desktop");

let nextRequest = 0;
const pending = new Map();

if (inDesktop) {
  document.documentElement.dataset.desktop = "";

  window.addEventListener("message", event => {
    if (event.source !== window.parent || event.origin !== location.origin) return;
    const message = event.data;
    if (message?.type === "bjx-panel-response") pending.get(message.id)?.(message);
    if (message?.type === "bjx-panel-active") window.dispatchEvent(new Event("bjx-panel-active"));
  });

  window.addEventListener("keydown", event => {
    if (event.key === "Escape" && !event.defaultPrevented && !document.querySelector("dialog[open]")) {
      window.parent.postMessage({ type: "bjx-panel-close" }, location.origin);
    }
  });
}

export function panelFetch(path, options = {}) {
  if (!inDesktop) return fetch(path, options);

  return new Promise((resolve, reject) => {
    const id = ++nextRequest;
    const timeout = setTimeout(() => {
      pending.delete(id);
      reject(new Error("本机服务响应超时，请稍后确认操作结果。"));
    }, 25_000);
    pending.set(id, message => {
      clearTimeout(timeout);
      pending.delete(id);
      resolve(new Response(JSON.stringify(message.body), { status: message.status }));
    });
    window.parent.postMessage({ type: "bjx-panel-request", id, method: options.method ?? "GET",
      path, body: options.body }, location.origin);
  });
}
