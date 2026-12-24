(() => {
  if (window.__easyTransInstalled) return;
  window.__easyTransInstalled = true;

  let busy = false;
  let allowNextSend = false;
  let lastNotice = "";

  const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
  const visible = element => {
    if (!element) return false;
    const rect = element.getBoundingClientRect();
    return rect.width > 0 && rect.height > 0;
  };

  function findComposer() {
    const candidates = [...document.querySelectorAll(
      '[contenteditable="true"][role="textbox"], [contenteditable="true"][aria-label], textarea'
    )].filter(visible);
    return candidates.find(el => {
      const label = (el.getAttribute("aria-label") || "").toLowerCase();
      const placeholder = (el.getAttribute("data-placeholder") || "").toLowerCase();
      return !label.includes("search") && !placeholder.includes("search");
    }) || null;
  }

  function findSendButton() {
    const buttons = [...document.querySelectorAll('button,[role="button"]')].filter(visible);
    return buttons.find(button => {
      const label = [button.getAttribute("aria-label"), button.getAttribute("title"), button.innerText]
        .filter(Boolean).join(" ").toLowerCase();
      return /^(send|보내기|전송)$/.test(label.trim()) ||
        /send message|메시지 보내기|메시지 전송/.test(label);
    }) || null;
  }

  function readText(editor) {
    return (editor?.value ?? editor?.innerText ?? editor?.textContent ?? "").trim();
  }

  function replaceText(editor, value) {
    editor.focus();
    if (editor instanceof HTMLTextAreaElement || editor instanceof HTMLInputElement) {
      const setter = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(editor), "value")?.set;
      if (setter) setter.call(editor, value);
      else editor.value = value;
      editor.dispatchEvent(new InputEvent("input", {
        bubbles: true, inputType: value ? "insertText" : "deleteContentBackward", data: value || null
      }));
      editor.dispatchEvent(new Event("change", { bubbles: true }));
      return;
    }
    const selection = window.getSelection();
    const range = document.createRange();
    range.selectNodeContents(editor);
    selection.removeAllRanges();
    selection.addRange(range);
    if (value) document.execCommand("insertText", false, value);
    else document.execCommand("delete");
    editor.dispatchEvent(new InputEvent("input", {
      bubbles: true, inputType: value ? "insertText" : "deleteContentBackward", data: value || null
    }));
  }

  function notice(message, error = false) {
    if (lastNotice === message) return;
    lastNotice = message;
    let node = document.getElementById("easy-trans-status");
    if (!node) {
      node = document.createElement("div");
      node.id = "easy-trans-status";
      Object.assign(node.style, {
        position: "fixed", right: "18px", bottom: "18px", zIndex: "2147483647",
        padding: "9px 13px", borderRadius: "8px", color: "#fff",
        font: "13px sans-serif", boxShadow: "0 2px 12px #0005", maxWidth: "320px"
      });
      document.documentElement.appendChild(node);
    }
    node.style.background = error ? "#a83232" : "#245b43";
    node.textContent = "Easy_Trans: " + message;
    clearTimeout(node._timer);
    node._timer = setTimeout(() => { node.remove(); lastNotice = ""; }, 3500);
  }

  async function translateAndSend(editor, sendButton) {
    if (busy) return;
    const original = readText(editor);
    if (!original) return;
    busy = true;
    notice("메시지를 처리하고 있습니다.");
    try {
      const settings = await chrome.storage.local.get(["sendMode"]);
      const mode = ["translated", "both", "original"].includes(settings.sendMode)
        ? settings.sendMode : "translated";
      let outgoing = original;

      if (mode !== "original") {
        const result = await chrome.runtime.sendMessage({
          type: "EASY_TRANS_TRANSLATE", text: original
        });
        if (!result?.ok || !result.translated) {
          throw new Error(result?.error || "번역 결과를 받지 못했습니다. 원문 전송을 취소했습니다.");
        }
        outgoing = mode === "both" ? result.translated + "\n\n" + original : result.translated;
      }

      if (!editor.isConnected) throw new Error("입력창이 닫혀 전송을 취소했습니다.");
      if (readText(editor) !== original) {
        throw new Error("처리 중 입력 내용이 바뀌어 전송을 취소했습니다.");
      }

      replaceText(editor, outgoing);
      await delay(250);
      if (readText(editor) !== outgoing) {
        throw new Error("메시지를 입력창에 적용하지 못해 전송을 취소했습니다.");
      }

      const button = sendButton?.isConnected ? sendButton : findSendButton();
      if (!button) {
        notice("메시지를 입력했습니다. 메신저의 전송 버튼을 눌러 주세요.", true);
        return;
      }

      allowNextSend = true;
      button.click();
      setTimeout(() => { allowNextSend = false; }, 1200);

      // Messenger normally clears the composer itself. If it leaves the just-sent
      // text behind, clear the stale editor after the click has had time to run.
      await delay(850);
      if (editor.isConnected && readText(editor) === outgoing) {
        replaceText(editor, "");
        await delay(120);
        if (readText(editor)) {
          editor.textContent = "";
          editor.dispatchEvent(new InputEvent("input", {
            bubbles: true, inputType: "deleteContentBackward", data: null
          }));
        }
      }
      notice(mode === "original" ? "원문 전송 동작을 실행했습니다." :
        mode === "both" ? "번역문과 원문 전송 동작을 실행했습니다." : "번역문 전송 동작을 실행했습니다.");
    } catch (error) {
      notice(error?.message || "처리에 실패했습니다. 원문은 전송하지 않았습니다.", true);
    } finally {
      busy = false;
    }
  }

  document.addEventListener("keydown", event => {
    if (event.key !== "Enter" || event.shiftKey || event.isComposing) return;
    const editor = event.target?.closest?.('[contenteditable="true"],textarea,input');
    if (!editor || !visible(editor)) return;
    event.preventDefault();
    event.stopPropagation();
    event.stopImmediatePropagation();
    translateAndSend(editor, findSendButton());
  }, true);

  document.addEventListener("click", event => {
    const button = event.target?.closest?.('button,[role="button"]');
    if (!button || allowNextSend) return;
    const label = [button.getAttribute("aria-label"), button.getAttribute("title"), button.innerText]
      .filter(Boolean).join(" ").toLowerCase();
    if (!(/^(send|보내기|전송)$/.test(label.trim()) ||
          /send message|메시지 보내기|메시지 전송/.test(label))) return;
    const editor = findComposer();
    if (!editor || !readText(editor)) return;
    event.preventDefault();
    event.stopPropagation();
    event.stopImmediatePropagation();
    translateAndSend(editor, button);
  }, true);

  notice("페이스북 메신저 연결됨");
})();