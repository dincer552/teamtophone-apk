# TeamToPhone Android

Android client for the TeamToPhone Host + Google Cloud Relay architecture.

## Current architecture

- Windows Host reads the Teams local cache in read-only mode.
- Host connects outbound to the Google Cloud Relay over WSS at wss://35.208.151.239.nip.io/v1/host.
- Android connects outbound to wss://35.208.151.239.nip.io/v1/device.
- Relay stores Host credential hashes only and routes live sockets in memory.
- Application data is encrypted end-to-end by the Host and Android with the shared TTP1 envelope (AES-256-CBC + HMAC-SHA256). The Relay cannot decrypt message content.
- Android receives a TTP1 pairing invite from the Host. It does not receive the Host enrollment token.

Protocol source of truth: https://github.com/dincer552/teamstophone-host/blob/main/RELAY_PROTOCOL.md.

## Pairing flow

1. Register the Windows Host once with the Relay's one-time enrollment key.
2. In the Host app, create a new phone pairing invite.
3. Paste the complete TTP1|wss://...|hostId|pairId|pairSecret invite into this Android app.
4. The app authenticates the device with an HMAC proof and verifies the Host's response proof.
5. Requests and responses are encrypted before they pass through the Relay.

The pairing invite is a secret. Share it only with the intended phone. Android stores it encrypted with an AES-GCM key held by Android Keystore. Device ID is randomly generated and retained locally.

## Android implementation

- Native Java Android app (no WebView for remote content).
- OkHttp WebSocket client with TLS certificate validation and reconnect backoff.
- WSS only; cleartext HTTP is disabled in the manifest.
- TTP1 HMAC device authentication, Host proof verification and AES-256-CBC + HMAC-SHA256 envelopes.
- Android Keystore AES-GCM protection for the pairing invite.
- Read-only state.get and messages.get operations.

## Build

Requirements: JDK 17, Android SDK Platform 36 and Build Tools 36.0.0, Gradle 9.6.0.

Command: gradle --no-daemon testDebugUnitTest assembleDebug

Output: app/build/outputs/apk/debug/app-debug.apk

GitHub Actions builds and unit-tests the debug APK and uploads it as TeamToPhone-Android-Relay-v2-debug. The workflow does not publish a release or use a signing key from the repository.

## Signing

The previous repository contained a public JKS signing key with a static password. That key must not be reused. It is excluded from the new build and ignored by Git. A production release signing key must be generated separately and stored only in a private secret store; until then, CI creates a debug-signed APK for testing. Debug-signed builds are not intended for public distribution and cannot update an APK signed with a different key.

## Legacy files

The former hand-written android/ source and manual APK packer describe the old local HTTP/5088 design. They are not used by the new Gradle build. Do not use the old LAN APK with the new Relay Host.
