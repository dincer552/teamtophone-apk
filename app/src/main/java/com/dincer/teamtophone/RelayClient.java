package com.dincer.teamtophone;

import android.os.Handler;
import android.os.Looper;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okhttp3.WebSocket;
import okhttp3.WebSocketListener;
import org.json.JSONObject;
import java.util.UUID;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;

final class RelayClient {
    interface Listener {
        void onStatus(String status);
        void onAuthenticated();
        void onPayload(JSONObject payload);
    }

    private final TeamInvite invite;
    private final String deviceId;
    private final Listener listener;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ScheduledExecutorService retryExecutor = Executors.newSingleThreadScheduledExecutor();
    private final AtomicBoolean retryPending = new AtomicBoolean(false);
    private final OkHttpClient http = new OkHttpClient.Builder()
            .pingInterval(20, TimeUnit.SECONDS)
            .connectTimeout(15, TimeUnit.SECONDS)
            .readTimeout(0, TimeUnit.MILLISECONDS)
            .build();
    private volatile WebSocket socket;
    private volatile boolean stopped = false;
    private volatile boolean authenticated = false;
    private volatile String currentNonce = "";
    private int retrySeconds = 2;

    RelayClient(TeamInvite invite, String deviceId, Listener listener) {
        this.invite = invite;
        this.deviceId = deviceId;
        this.listener = listener;
    }

    void connect() { stopped = false; openSocket(); }

    void close() {
        stopped = true;
        authenticated = false;
        retryExecutor.shutdownNow();
        WebSocket current = socket;
        socket = null;
        if (current != null) current.close(1000, "user_disconnect");
        http.dispatcher().cancelAll();
        status("Bağlantı kapatıldı.");
    }

    void requestState() {
        JSONObject inner = new JSONObject();
        try {
            inner.put("type", "request");
            inner.put("requestId", UUID.randomUUID().toString());
            inner.put("operation", "state.get");
            sendEncrypted(inner);
        } catch (Exception ex) { status("Sohbet listesi isteği hazırlanamadı."); }
    }

    void requestMessages(String chatId, String before, int limit) {
        JSONObject inner = new JSONObject();
        try {
            inner.put("type", "request");
            inner.put("requestId", UUID.randomUUID().toString());
            inner.put("operation", "messages.get");
            inner.put("chatId", chatId);
            inner.put("limit", Math.max(1, Math.min(300, limit)));
            if (before != null && !before.isEmpty()) inner.put("before", before);
            sendEncrypted(inner);
        } catch (Exception ex) { status("Mesaj isteği hazırlanamadı."); }
    }

    private void openSocket() {
        if (stopped) return;
        authenticated = false;
        status("Relay'e güvenli bağlantı kuruluyor...");
        Request request = new Request.Builder().url(invite.deviceEndpoint()).build();
        socket = http.newWebSocket(request, new WebSocketListener() {
            @Override public void onOpen(WebSocket webSocket, Response response) {
                retrySeconds = 2;
                currentNonce = RelayCrypto.encodeBase64Url(RelayCrypto.randomBytes(16));
                String signed = "TTP1|device-connect|" + invite.hostId + "|" + invite.pairId +
                        "|" + deviceId + "|" + currentNonce;
                try {
                    JSONObject hello = new JSONObject();
                    hello.put("type", "device.connect");
                    hello.put("hostId", invite.hostId);
                    hello.put("pairId", invite.pairId);
                    hello.put("deviceId", deviceId);
                    hello.put("nonce", currentNonce);
                    hello.put("proof", RelayCrypto.createProof(invite.pairSecret, signed));
                    webSocket.send(hello.toString());
                    status("Relay bağlantısı kuruldu; Host doğrulaması bekleniyor.");
                } catch (Exception ex) {
                    status("Cihaz doğrulama isteği oluşturulamadı.");
                    webSocket.close(1008, "client_auth_error");
                }
            }

            @Override public void onMessage(WebSocket webSocket, String text) {
                handleMessage(webSocket, text);
            }

            @Override public void onFailure(WebSocket webSocket, Throwable t, Response response) {
                authenticated = false;
                status("Bağlantı kesildi; yeniden bağlanılıyor.");
                scheduleReconnect();
            }

            @Override public void onClosed(WebSocket webSocket, int code, String reason) {
                authenticated = false;
                if (!stopped) scheduleReconnect();
            }
        });
    }

    private void handleMessage(WebSocket webSocket, String text) {
        try {
            JSONObject message = new JSONObject(text);
            String type = message.optString("type", "");
            if ("device.auth.result".equals(type)) {
                boolean accepted = message.optBoolean("accepted", false);
                boolean identityMatches = invite.hostId.equals(message.optString("hostId")) &&
                        invite.pairId.equals(message.optString("pairId")) &&
                        deviceId.equals(message.optString("deviceId")) &&
                        currentNonce.equals(message.optString("nonce"));
                String signed = "TTP1|host-accept|" + invite.hostId + "|" + invite.pairId +
                        "|" + deviceId + "|" + currentNonce;
                boolean valid = identityMatches && RelayCrypto.verifyProof(
                        invite.pairSecret, signed, message.optString("proof", ""));
                if (!accepted || !valid) {
                    authenticated = false;
                    status("Host eşleştirmeyi reddetti veya doğrulama başarısız.");
                    webSocket.close(1008, "pairing_rejected");
                    return;
                }
                authenticated = true;
                status("Host doğrulandı · uçtan uca şifreleme hazır.");
                main.post(listener::onAuthenticated);
                requestState();
                return;
            }
            if ("device.rejected".equals(type) || "error".equals(type)) {
                authenticated = false;
                String reason = message.optString("reason", message.optString("code", "connection_rejected"));
                status("Relay isteği reddetti: " + reason);
                return;
            }
            if ("host.data".equals(type)) {
                if (!authenticated || !invite.hostId.equals(message.optString("hostId")) ||
                        !invite.pairId.equals(message.optString("pairId")) ||
                        !deviceId.equals(message.optString("deviceId"))) return;
                JSONObject envelope = message.optJSONObject("envelope");
                if (envelope == null) return;
                JSONObject payload = new JSONObject(RelayCrypto.decryptEnvelope(
                        envelope, invite.pairId, deviceId, invite.pairSecret));
                String innerType = payload.optString("type", "");
                if ("snapshot.changed".equals(innerType)) {
                    requestState();
                    main.post(() -> listener.onPayload(payload));
                } else if ("response".equals(innerType)) {
                    JSONObject body = payload.optJSONObject("payload");
                    main.post(() -> listener.onPayload(body == null ? payload : body));
                }
            }
        } catch (Exception ex) {
            status("Relay mesajı doğrulanamadı; güvenli aktarım durduruldu.");
        }
    }

    private void sendEncrypted(JSONObject inner) throws Exception {
        if (!authenticated || socket == null) {
            status("Önce Host bağlantısının doğrulanması gerekiyor.");
            return;
        }
        JSONObject outer = new JSONObject();
        outer.put("type", "device.request");
        outer.put("hostId", invite.hostId);
        outer.put("pairId", invite.pairId);
        outer.put("deviceId", deviceId);
        outer.put("envelope", RelayCrypto.encryptEnvelope(
                inner.toString(), invite.pairId, deviceId, invite.pairSecret));
        if (!socket.send(outer.toString())) status("İstek Relay'e gönderilemedi.");
    }

    private void scheduleReconnect() {
        if (stopped || !retryPending.compareAndSet(false, true)) return;
        int delay = retrySeconds;
        retrySeconds = Math.min(60, retrySeconds * 2);
        retryExecutor.schedule(() -> {
            retryPending.set(false);
            if (!stopped) openSocket();
        }, delay, TimeUnit.SECONDS);
        status("Yeniden bağlantı " + delay + " saniye sonra denenecek.");
    }

    private void status(String value) { main.post(() -> listener.onStatus(value)); }
}
