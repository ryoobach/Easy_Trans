# Feedback and Acceptance Checklist

## Product requirements
- [ ] Independent Windows app named Easy_Trans.
- [ ] Multiple messenger applications supported through separate adapters.
- [ ] Multiple simultaneous conversation instances supported.
- [ ] Each conversation has independent outgoing language and send mode.
- [ ] Incoming language is detected per message, not assumed from the outgoing language.
- [ ] Korean incoming messages remain Korean; supported foreign languages are translated to Korean.
- [ ] Korean outgoing messages are translated to the conversation's configured language.
- [x] Chrome Messenger extension supports translated-only, translated + original, and original-only modes.
- [ ] Duplicate sends are prevented.
- [ ] Translation failures never trigger an unintended send.

## Initial language priority
1. Lao (default outgoing language)
2. English
3. Thai
4. Vietnamese

## Current test notes
- KakaoTalk main window was detected through Windows UI Automation.
- KakaoTalk screenshot capture succeeded.
- OCR on Zorin recognized the visible English message `Enjoy it~`.
- Zorin API health check succeeded from Windows.
- Translation API test returned `즐기세요~` for `Enjoy it~`.

## Latest completed build: v0.63
- [x] Windows client shell and conversation settings UI exist.
- [x] KakaoTalk and Facebook Messenger (Chrome) detection adapters exist.
- [x] OCR-based incoming message polling exists.
- [x] Per-conversation target-language settings are persisted in the Windows client.
- [x] Chrome Manifest V3 bridge is packaged in the Windows artifact.
- [x] Lao is the first-run and upgrade-migrated default outgoing language in the Chrome extension.
- [x] Translation requests have a bounded timeout and fail closed.
- [ ] Verify actual Korean-to-Lao translation, insertion, and delivery in live Facebook Messenger on the user's PC.

## v0.64 focus
- [x] Add a persisted Chrome extension send-mode selector.
- [x] Make original-only mode bypass translation.
- [x] Prevent the Windows keyboard hook from racing the extension on Messenger Enter.
- [x] Clear stale composer text after issuing the send click.
- [x] Build and inspect the v0.63 artifact.
- [ ] Verify that both translated text and original Korean appear in the live Messenger conversation.
- [ ] Verify actual delivery and duplicate-send prevention in the user's live Messenger session.
