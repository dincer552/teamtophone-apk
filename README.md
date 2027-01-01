# TeamToPhone Android

Android client for the TeamToPhone Windows Host + Google Cloud Relay architecture.

## Current transport

- Windows Host connects outbound to `wss://teamtophone-relay.dinceryuk.com/v1/host`.
- Android connects outbound to `wss://teamtophone-relay.dinceryuk.com/v1/device`.
- The public hostname is routed by the `teamtophone-google-vm` Cloudflare Tunnel to `http://localhost:3000` on the VM.
- The VM has no external public IPv4 requirement; the Relay Node process remains bound to `127.0.0.1:3000`.
- The existing SSH hostname `gcp-ssh.dinceryuk.com` is a separate ingress rule on the same tunnel and is not changed by the Relay app.

Relay health: `https://teamtophone-relay.dinceryuk.com/health`.

## Backward-compatible invite migration

TTP1 invites are normally supplied by the Windows Host. This version recognizes only the retired exact hostname `35.208.151.239.nip.io` and replaces it with `teamtophone-relay.dinceryuk.com`. The saved Host ID, pair ID and 256-bit pair secret are preserved. Other custom WSS hostnames are not rewritten.

The app persists the canonical invite again using the existing Android Keystore-protected SecureConfig storage. No new pairing secret is generated during this migration.

## Pairing and security

1. Register the Windows Host once with the Relay's one-time enrollment key.
2. In the Host app, generate a TTP1 phone pairing invite.
3. Paste the complete invite into this Android app.
4. Android authenticates the device with an HMAC proof and verifies the Host response proof.
5. Requests and responses use the shared TTP1 AES-256-CBC + HMAC-SHA256 encrypted envelope.

The invite is a secret. Share it only with the intended phone. Android stores it encrypted with an AES-GCM key held by Android Keystore. The device ID is randomly generated and retained locally.

The Relay stores Host credential hashes and live socket routing state only. It forwards encrypted envelopes without decrypting or persisting message content. The Host remains read-only.

**Company data:** Do not transfer real company Teams messages through a personal Google Cloud project without explicit company IT/security approval. Use synthetic data until approved.

## Android implementation

- Native Java Android app.
- OkHttp WebSocket client with default TLS certificate and hostname validation.
- WSS only; cleartext HTTP is disabled.
- TTP1 HMAC device authentication, Host proof verification and AES-256-CBC + HMAC-SHA256 envelopes.
- Android Keystore AES-GCM protection for saved pairing invite.
- Read-only `state.get` and `messages.get` operations.

## Build and release

Requirements: JDK 17, Android SDK Platform 37 / Build Tools 37.0.0, Gradle 9.6.0.

Local test/build:
```bash
gradle --no-daemon testDebugUnitTest assembleDebug
```

GitHub Actions runs unit tests and builds the APK. Release APKs are signed by the central My App Store signing service; no signing key is stored in this repository.

## Legacy files

The former hand-written `android/` source and manual APK packer describe the old local HTTP/5088 design. They are not used by the current Gradle build. Do not pair the old LAN APK with the Relay Host.
