# Build Guidelines

## Product identity
- Repository: `ryoobach/Easy_Trans`
- Product: Easy_Trans
- Keep this project separate from AutoChat, SeeingQ, Easy PXE, and XMEye.

## Versioning
- Latest completed build attempt: 0.62 (GitHub Actions run 62, success).
- The next build attempt is version 0.63 (GitHub Actions run 63).
- Increase the version by 0.01 for every new GitHub Actions build run, whether it succeeds or fails.
- The workflow run number is the monotonically increasing build-attempt counter; never reset it.
- Keep VERSION.txt as the last completed build baseline and keep app display, executable metadata, ZIP/artifact name, and packaged executable version aligned.

## Build and delivery
- Build on GitHub Actions; do not require the user to maintain local source code.
- Publish a downloadable artifact for each successful build.
- Show the Actions/build result and provide a direct artifact link.
- Keep the package simple: one extraction at most, then launch the app directly.
- Do not put a ZIP inside another ZIP.

## Runtime design
- Windows client uses the Zorin-hosted translation API at `http://192.168.0.102:8000`.
- Do not require a paid translation API, subscription, or expiring trial.
- Keep app adapters separate from the common translation engine.
- Store settings per messenger conversation instance where the app integration supports it.
- Never commit LAN secrets, tokens, passwords, or private keys.
- Windows and Chrome on the PC are the supported desktop target. Android tablet Chrome extension support is not assumed.

## Facebook Messenger in Chrome
- Package the Manifest V3 extension in every Windows build under `ChromeExtension`.
- Use the Zorin translation API from the extension service worker.
- The initial outgoing language must default to Lao (`lo`); English, Thai, and Vietnamese remain selectable.
- Intercept both Enter and Messenger send-button actions.
- Never send the Korean source text when translation fails or the input changes while translation is running.
- Chrome extension send mode is independently configurable: translated only, translated + original, or original only.
- Messenger Chrome sending is owned by the MV3 extension; the Windows global keyboard hook must not intercept its Enter key.
- After the Messenger send action, clear any stale composer text only after the send click has been issued.
- Verify the selected send mode in the live Messenger conversation; do not infer delivery from successful compilation.
- Validate API connectivity, Korean-to-Lao translation, composer insertion, and actual send in the live Messenger UI.
- Validate incoming language detection and Korean translation.
- Validate per-conversation outgoing language selection.
- Verify duplicate-send prevention and translation-failure handling.
- Test multiple conversations and multiple messenger apps before claiming multi-instance support.
