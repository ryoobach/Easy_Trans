# Easy_Trans Project Status

- Repository: `ryoobach/Easy_Trans`
- Default branch: `main`
- Product: Windows x64 translation assistant with Chrome Manifest V3 bridge for Facebook Messenger.
- Latest completed build attempt: v0.62 (Actions run 62, success).
- Next build attempt: v0.63 (Actions run 63).

## User-confirmed priorities
- Primary practical goal: type Korean into Facebook Messenger in Chrome on the Windows PC, translate it to Lao, and send automatically when translation mode is selected.
- The Chrome extension offers three send modes: translated only, translated + Korean original, and Korean original only.
- Lao is the default target; English, Thai, and Vietnamese remain selectable.
- The user may sign in from a Galaxy Tab, but this Windows/Chrome extension package does not claim Android Chrome extension support.
- Build and deliver through GitHub Actions. Do not ask the user to edit source locally.

## v0.62 changes
- Added a persisted send-mode selector to the Chrome extension popup.
- Original-only mode bypasses the translation API and sends the entered text unchanged.
- Prevented the Windows global keyboard hook from intercepting Messenger Enter; the Chrome extension owns Messenger sending to avoid competing handlers.
- Added post-click clearing for stale composer text.

## v0.62 build result
- GitHub Actions run 62 succeeded.
- Artifact: `Easy_Trans_0.62_win-x64`.
- ZIP contains the EXE and `ChromeExtension/` at the root; no nested archive.
- Live Messenger verification is still required for original-only, translated-only, combined mode, and consecutive messages.

## Remaining verification
- Confirm the extension is reloaded in Chrome after extracting the package.
- Test original-only mode, then send a second message immediately.
- Test translated-only and translated + original modes.
- Verify the composer clears after each successful send.
- Incoming translation/OCR stability and LINE adapter remain incomplete.

## Known integration detail
- Messenger send mode is selected in the Chrome extension popup (click the Easy_Trans toolbar icon). The Windows app's own send-mode dropdown does not automatically synchronize with Chrome extension storage.
