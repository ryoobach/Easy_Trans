const API = "http://192.168.0.102:8000";
const TARGETS = new Set(["lo", "en", "th", "vi"]);

chrome.runtime.onInstalled.addListener(async () => {
  const current = await chrome.storage.local.get(["defaultTarget", "sendMode", "settingsSchemaVersion"]);
  const updates = {};
  if (!TARGETS.has(current.defaultTarget)) updates.defaultTarget = "lo";

  // v0.64: migrate installations that inherited the old original-only default.
  // An explicit new choice is preserved after this one-time schema migration.
  if ((current.settingsSchemaVersion || 0) < 4) {
    updates.sendMode = "translated";
    updates.settingsSchemaVersion = 4;
  }
  if (Object.keys(updates).length) await chrome.storage.local.set(updates);
});

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (message?.type !== "EASY_TRANS_TRANSLATE") return;
  (async () => {
    try {
      const text = String(message.text || "").trim();
      if (!text) throw new Error("번역할 문장이 없습니다.");

      const settings = await chrome.storage.local.get(["defaultTarget"]);
      const target = TARGETS.has(settings.defaultTarget) ? settings.defaultTarget : "lo";
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 15000);
      let response;
      try {
        response = await fetch(API + "/translate", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ text, source: "ko", target, back_translate: false }),
          signal: controller.signal
        });
      } finally {
        clearTimeout(timeout);
      }

      if (!response.ok) throw new Error("번역 서버 응답 오류: " + response.status);
      const data = await response.json();
      const translated = findTranslation(data);
      if (!translated) throw new Error("번역 결과가 비어 있습니다.");
      sendResponse({ ok: true, translated, target });
    } catch (error) {
      const message = error?.name === "AbortError"
        ? "번역 서버 응답 시간이 초과되었습니다."
        : (error?.message || "번역 실패");
      sendResponse({ ok: false, error: message });
    }
  })();
  return true;
});

function findTranslation(root) {
  if (typeof root === "string") return root.trim();
  if (!root || typeof root !== "object") return "";
  for (const key of ["translated_text", "translation", "translated", "text", "result"]) {
    const value = root[key];
    if (typeof value === "string" && value.trim()) return value.trim();
    if (value && typeof value === "object") {
      const nested = findTranslation(value);
      if (nested) return nested;
    }
  }
  return "";
}
