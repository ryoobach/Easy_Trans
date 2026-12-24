# Build Guidelines

## Product identity
- Repository: `ryoobach/Easy_Trans`
- Product: Easy_Trans
- Keep this project separate from AutoChat, SeeingQ, Easy PXE, and XMEye.

## Versioning
- The next build attempt is version 0.44; the following attempt is 0.45, then 0.46, and so on.
- Increase the version by 0.01 for every new GitHub Actions build run, whether it succeeds or fails.
- Use the workflow run number as the monotonically increasing build-attempt counter; never reset to 0.01.
- Keep VERSION.txt as the last assigned baseline and keep the app display, executable metadata, ZIP/artifact name, and packaged executable version aligned.

## Build and delivery
- Build on GitHub Actions; do not require the user to maintain local source code.
- Publish a downloadable artifact for each successful build.
- Show the Actions/build result and provide a direct artifact link.
- Keep the package simple: one extraction at most, then launch the app directly.
- Do not put a ZIP inside another ZIP.

## Runtime design
- Windows client uses the Zorin-hosted translation API over the local network.
- Do not require a paid translation API, subscription, or expiring trial.
- Keep app adapters separate from the common translation engine.
- Store settings per messenger conversation instance.
- Never commit LAN secrets, tokens, passwords, or private keys.

## Facebook Chrome extension\n- Package the Manifest V3 extension in every Windows build under `ChromeExtension`.\n- Use the Zorin translation API from the extension service worker.\n- Intercept both Enter and Messenger send-button actions; never fall back to sending Korean source text on translation failure.\n- Verify selectors and actual sending against the current Messenger web UI before claiming the integration is complete.\n\n## Quality gates
- Validate API connectivity.
- Validate language mapping for English, Lao, Thai, and Vietnamese.
- Validate incoming language detection and Korean translation.
- Validate per-conversation outgoing language selection.
- Validate original + translation, translation-only, and original-only modes.
- Verify duplicate-send prevention and translation-failure handling.
- Test multiple conversations and multiple messenger apps before claiming multi-instance support.
