# Easy_Trans Project Status

- Repository: `ryoobach/Easy_Trans`
- Default branch: `main`
- Product: Windows x64 translation assistant with Chrome Manifest V3 bridge for Facebook Messenger.
- Latest completed build before this change: v0.51 (Actions run 51, success).
- Current build attempt prepared by this commit: v0.52 (Actions run 52).
- Next build after run 52: v0.53, regardless of whether run 52 succeeds or fails.

## User-confirmed priorities
- Primary practical goal: type Korean into Facebook Messenger in Chrome on the Windows PC, translate it to Lao, insert the Lao text, and send it automatically.
- Lao is the default outgoing language; English, Thai, and Vietnamese remain available.
- The user may also sign in from a Galaxy Tab, but this Windows/Chrome extension package is a PC workflow; do not imply Android Chrome extension support.
- Keep replies short when the user says "다음 빌드", "고고", "고고씽", or similar; immediately continue the work.
- Build and deliver through GitHub Actions. Do not ask the user to edit source locally.

## Current implementation
- Windows WPF client and Chrome Manifest V3 Messenger bridge are present.
- Extension intercepts Enter and send-button actions, requests Korean-to-selected-language translation from Zorin API `http://192.168.0.102:8000/translate`, and inserts the translated text.
- v0.52 changes Lao to the first-run and upgrade-migrated default, bounds API requests to 15 seconds, cancels if composer text changes during translation, and uses cautious delivery status messages.
- Translation failure remains fail-closed; never send Korean source text as fallback.

## Remaining work / verification
- Verify the v0.52 GitHub Actions run and artifact.
- Live-test Korean-to-Lao translation, insertion, and actual send in the user's Facebook Messenger session on Windows. Build success alone does not prove delivery.
- Per-conversation language settings are not yet wired into the Chrome extension; it currently uses one extension-wide target language.
- Incoming translation and OCR stability remain incomplete.
- LINE adapter remains unimplemented.

## Relevant latest baseline
- Pre-v0.52 source commit: `7ab84cc0ea10d412cff5db3fd337e345bb086302`.
- v0.52 source commit: see latest main branch commit after push.
- CI workflow: `.github/workflows/windows-build.yml` (push to main triggers Windows build; workflow run number maps to 0.xx version).
