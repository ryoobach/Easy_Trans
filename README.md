# Easy_Trans

Independent multi-messenger translation assistant for Windows, using the translation service hosted on Zorin.

## Project goals

- Treat messaging applications as transport adapters, not as the translation engine.
- Support multiple applications and multiple conversation instances at the same time.
- Keep language preferences and translation state isolated per conversation.
- Detect the incoming message language automatically and translate non-Korean messages to Korean.
- Translate outgoing Korean messages to the conversation's configured language.
- Support outgoing modes: translated text only, original + translation in one message, or original only.
- Initial priority languages: English, Lao, Thai, Vietnamese.
- Initial integration target: KakaoTalk PC. Facebook Messenger (Chrome) and LINE follow after the first adapter is stable.
- Use the existing Zorin translation API at `http://192.168.0.102:8000` during LAN development. Do not embed credentials or machine-specific secrets.

## Architecture

1. Windows client: conversation detection, UI, OCR/accessibility, safe message composition.
2. Messenger adapters: app-specific detection and input methods.
3. Conversation manager: independent settings and state for each app + conversation.
4. Shared translation client: calls the Zorin API.
5. Translation server: existing NLLB service on Zorin.

## Current verified groundwork

- Zorin API health endpoint responds from Windows.
- NLLB translation endpoint successfully translated `Enjoy it~` to Korean `즐기세요~`.
- A KakaoTalk window screenshot was captured on Windows and OCR on Zorin recognized a message from it.
- This repository is the home of the independent Windows client. It is not AutoChat.

## Safety behavior

- Never send a message twice because translation modified the input field.
- Never silently send the original text when translation fails.
- Preserve the original text and require a clear user action if translation is uncertain or unavailable.
- Do not mix messages, language settings, or send state between conversations.
- Automatic sending must remain opt-in; begin with preview/confirmation until reliable.

See [BUILD_GUIDELINES.md](BUILD_GUIDELINES.md) and [feedback.md](feedback.md).


## Facebook Messenger for Chrome (Manifest V3)

Facebook Messenger is now the primary integration target. The build includes the `ChromeExtension` folder, which uses a Manifest V3 service worker and content script to intercept Messenger Enter/send actions, request translation from the Zorin API, and send the translated text. The extension currently provides a default outgoing language setting (English, Lao, Thai, Vietnamese).

After extracting the build once:
1. Open `chrome://extensions` in Chrome and enable Developer mode.
2. Select **Load unpacked** and choose the packaged `ChromeExtension` folder.
3. Open Facebook Messenger and choose the outgoing language from the Easy_Trans extension popup.

The extension requires access to the configured Zorin translation API at `http://192.168.0.102:8000`. Messenger DOM selectors can change; verify the actual send behavior in the target account before relying on automatic sending. Translation errors are blocked rather than falling back to sending the Korean original.
