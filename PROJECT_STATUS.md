# Easy_Trans Project Status

- Repository: `ryoobach/Easy_Trans`
- Default branch: `main`
- Product: Windows x64 translation assistant with Chrome Manifest V3 bridge for Facebook Messenger.
- Latest completed build attempt: v0.53 (Actions run 53, success).
- Current source changes target v0.54 (Actions run 54); this build attempt includes Messenger send-mode and duplicate-hook fixes.

## User-confirmed priorities
- Primary practical goal: type Korean into Facebook Messenger in Chrome on the Windows PC, translate it to Lao, insert the Lao text, and send it automatically.
- Outgoing Messenger send mode is selectable: translated only, translated + original, or original only.
- Lao is the default outgoing language; English, Thai, and Vietnamese remain available.
- The user may also sign in from a Galaxy Tab, but this Windows/Chrome extension package is a PC workflow; do not imply Android Chrome extension support.
- Build and deliver through GitHub Actions. Do not ask the user to edit source locally.

## v0.53 implementation
- Chrome extension intercepts Enter and Messenger send-button actions.
- After translation succeeds and the composer is confirmed unchanged, it inserts: translated text, blank line, original Korean text.
- It verifies the combined text is present in the composer before invoking Messenger send.
- Translation failure or composer changes still cancel sending; Korean source is never sent alone as a fallback.

## v0.54 implementation
- Added a Messenger extension send-mode selector and persisted setting.
- Original-only mode bypasses translation and sends the entered Korean unchanged.
- Prevented the Windows global keyboard hook from racing the Chrome extension on Messenger Enter.
- Added post-click stale-composer clearing.

## Remaining verification
- Inspect the v0.54 GitHub Actions result and artifact.
- Live-test the combined translated + original message in Facebook Messenger on the user's Windows PC. The model cannot claim end-to-end delivery until the live conversation confirms it.
- Per-conversation language settings are not yet wired into the Chrome extension; it currently uses one extension-wide target language.
- Incoming translation and OCR stability remain incomplete.
- LINE adapter remains unimplemented.

## Relevant baseline
- v0.52 source commit: `d98cfa42b7875e6b079fe2d36c1b29da6d310117`.
- CI workflow: `.github/workflows/windows-build.yml` (push to main triggers Windows build; workflow run number maps to 0.xx version).
