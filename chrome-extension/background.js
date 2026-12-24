const API = "http://192.168.0.102:8000";

chrome.runtime.onInstalled.addListener(async () => {
  const current = await chrome.storage.local.get(["defaultTarget"]);
  if (!current.defaultTarget) {
    await chrome.storage.local.set({ defaultTarget: "en" });
  }
});

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (message?.type !== "EASY_TRANS_TRANSLATE") return;
  (async () => {
    try {
      const settings = await chrome.storage.local.get(["defaultTarget"]);
      const target = settings.defaultTarget || "en";
      const response = await fetch(API + "/translate", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          text: String(message.text || ""),
          source: "ko",
          target,
          back_translate: false
        })
      });
      if (!response.ok) throw new Error("번역 서버 응답 오류: " + response.status);
      const data = await response.json();
      const translated = findTranslation(data);
      if (!translated) throw new Error("번역 결과가 비어 있습니다.");
      sendResponse({ ok: true, translated, target });
    } catch (error) {
      sendResponse({ ok: false, error: error?.message || "번역 실패" });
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