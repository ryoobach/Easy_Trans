# Build Guidelines

## Product identity
- Repository: `ryoobach/Easy_Trans`
- Product: Easy_Trans
- Keep this project separate from AutoChat, SeeingQ, Easy PXE, and XMEye.

## Versioning
- Start at version 0.01.
- Increase the build version by 0.01 for every build attempt, whether it succeeds or fails.
- Keep the displayed app version and packaged artifact version aligned.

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

## Quality gates
- Validate API connectivity.
- Validate language mapping for English, Lao, Thai, and Vietnamese.
- Validate incoming language detection and Korean translation.
- Validate per-conversation outgoing language selection.
- Validate original + translation, translation-only, and original-only modes.
- Verify duplicate-send prevention and translation-failure handling.
- Test multiple conversations and multiple messenger apps before claiming multi-instance support.
