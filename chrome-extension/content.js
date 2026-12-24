(() => {
  if (window.__easyTransInstalled) return;
  window.__easyTransInstalled = true;

  let busy = false;
  let allowNextSend = false;
  let lastNotice = "";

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
      const label = [
        button.getAttribute("aria-label"),
        button.getAttribute("title"),
        button.innerText
      ].filter(Boolean).join(" ").toLowerCase();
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
      const setter = Object.getOwnPropertyDescriptor(
        Object.getPrototypeOf(editor), "value"
      )?.set;
      if (setter) setter.call(editor, value);
      else editor.value = value;
      editor.dispatchEvent(new InputEvent("input", { bubbles: true, inputType: "insertText", data: value }));
      editor.dispatchEvent(new Event("change", { bubbles: true }));
      return;
    }

    const selection = window.getSelection();
    const range = document.createRange();
    range.selectNodeContents(editor);
    selection.removeAllRanges();
    selection.addRange(range);
    document.execCommand("insertText", false, value);
    editor.dispatchEvent(new InputEvent("input", {
      bubbles: true, inputType: "insertText", data: value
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
        font: "13px sans-serif", boxShadow: "0 2px 12px #0005",
        maxWidth: "320px"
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
    notice("번역 중입니다. 잠시만 기다려 주세요.");
    try {
      const result = await chrome.runtime.sendMessage({
        type: "EASY_TRANS_TRANSLATE",
        text: original
      });
      if (!result?.ok || !result.translated) {
        throw new Error(result?.error || "번역 결과를 받지 못했습니다.");
      }
      if (!editor.isConnected) throw new Error("입력창이 닫혀 전송을 취소했습니다.");
      if (readText(editor) !== original) {
        throw new Error("번역 중 입력 내용이 바뀌어 안전을 위해 전송을 취소했습니다.");
      }

      // Send both: translated text first, followed by the Korean original.
      const outgoing = result.translated + "\n\n" + original;
      replaceText(editor, outgoing);
      await new Promise(resolve => setTimeout(resolve, 250));

      if (readText(editor) !== outgoing) {
        throw new Error("번역문과 원문을 입력창에 넣지 못해 전송을 취소했습니다.");
      }

      const button = sendButton?.isConnected ? sendButton : findSendButton();
      if (button) {
        allowNextSend = true;
        button.click();
        setTimeout(() => { allowNextSend = false; }, 1200);
        await new Promise(resolve => setTimeout(resolve, 500));
        notice(readText(editor) === outgoing
          ? "번역문과 원문을 입력했습니다. 전송 여부를 확인해 주세요."
          : "번역문과 원문 전송 동작을 실행했습니다.");
      } else {
        notice("번역문과 원문을 입력했습니다. 메신저의 전송 버튼을 눌러 주세요.");
      }
    } catch (error) {
      notice(error?.message || "번역에 실패했습니다. 원문은 전송하지 않았습니다.", true);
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
    const label = [
      button.getAttribute("aria-label"),
      button.getAttribute("title"),
      button.innerText
    ].filter(Boolean).join(" ").toLowerCase();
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
