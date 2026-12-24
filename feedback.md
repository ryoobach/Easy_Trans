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

## Latest completed build: v0.51
- [x] Windows client shell and conversation settings UI exist.
- [x] KakaoTalk and Facebook Messenger (Chrome) detection adapters exist.
- [x] OCR-based incoming message polling exists.
- [x] Per-conversation target-language settings are persisted in the Windows client.
- [x] Chrome Manifest V3 bridge is packaged in the Windows artifact.
- [ ] Verify end-to-end automatic input and send on the user's Windows PC.
- [ ] Stabilize incoming OCR so it distinguishes new messages from other visible text.
- [ ] Implement LINE adapter.

## v0.52 focus
- [x] Make Lao the first-run and upgrade-migrated default outgoing language in the Chrome extension.
- [x] Add a bounded timeout to translation requests and keep failures fail-closed.
- [x] Cancel sending if the user changes the composer text while translation is in progress.
- [ ] Build and inspect the v0.52 artifact.
- [ ] Verify actual Korean-to-Lao translation, insertion, and delivery in live Facebook Messenger on the user's PC.
