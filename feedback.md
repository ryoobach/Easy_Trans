# Feedback and Acceptance Checklist

## Product requirements
- [ ] Independent Windows app named Easy_Trans.
- [ ] Multiple messenger applications supported through separate adapters.
- [ ] Multiple simultaneous conversation instances supported.
- [ ] Each conversation has independent outgoing language and send mode.
- [ ] Incoming language is detected per message, not assumed from the outgoing language.
- [ ] Korean incoming messages remain Korean; supported foreign languages are translated to Korean.
- [ ] Outgoing Korean messages are translated to the conversation's configured language.
- [ ] Send mode can be original only, translation only, or original + translation.
- [ ] Duplicate sends are prevented.
- [ ] Translation failures never trigger an unintended send.

## Initial language priority
- English
- Lao
- Thai
- Vietnamese

## Initial adapter order
1. KakaoTalk PC
2. Facebook Messenger in Chrome
3. LINE

## Current test notes
- KakaoTalk main window was detected through Windows UI Automation.
- KakaoTalk screenshot capture succeeded.
- OCR on Zorin recognized the visible English message `Enjoy it~`.
- Zorin API health check succeeded from Windows.
- Translation API test returned `즐기세요~` for `Enjoy it~`.

## Current build target: v0.44
- [x] Windows client shell and conversation settings UI exist.
- [x] KakaoTalk and Facebook Messenger (Chrome) detection adapters exist.
- [x] OCR-based incoming message polling exists.
- [x] Per-conversation target-language settings are persisted.
- [x] Keyboard-hook based outgoing translation and send path exists; validate against real KakaoTalk and Chrome Messenger clients.
- [ ] Verify end-to-end automatic input and send on the user's Windows PC.
- [ ] Stabilize incoming OCR so it distinguishes new messages from other visible text.
- [ ] Implement LINE adapter.

## v0.44 focus
- Ensure KakaoTalk original-only mode does not call the translation service.
- Keep translation failure fail-closed: do not send the original text accidentally.
- Keep build version synchronized across UI, executable metadata, and artifact name.
