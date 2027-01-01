package com.dincer.teamtophone;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Intent;
import android.os.Build;
import android.os.IBinder;
import org.json.JSONArray;
import org.json.JSONObject;
import java.util.HashMap;
import java.util.Map;

public final class MessageMonitorService extends Service implements RelayClient.Listener {
    private static final String CHANNEL = "teamtophone_messages";
    private static final int FOREGROUND_ID = 7408;
    private RelayClient relay;
    private final Map<String, String> lastSeen = new HashMap<>();
    private boolean seeded;

    @Override public void onCreate() {
        super.onCreate();
        createChannel();
        Notification ongoing = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.sym_action_chat)
                .setContentTitle("Teams Phone")
                .setContentText("Yeni mesajlar güvenli bağlantı üzerinden izleniyor.")
                .setOngoing(true)
                .setCategory(Notification.CATEGORY_SERVICE)
                .build();
        startForeground(FOREGROUND_ID, ongoing);
    }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        try {
            SecureConfig config = new SecureConfig(this);
            String raw = config.loadInvite();
            if (raw == null || raw.isEmpty()) {
                stopSelf();
                return START_NOT_STICKY;
            }
            TeamInvite invite = TeamInvite.parse(raw);
            String canonicalInvite = invite.toInviteString();
            if (!canonicalInvite.equals(raw)) config.saveInvite(canonicalInvite);
            if (relay != null) relay.close();
            relay = new RelayClient(invite, config.getOrCreateDeviceId(), this);
            relay.connect();
        } catch (Exception ex) {
            stopSelf();
            return START_NOT_STICKY;
        }
        return START_STICKY;
    }

    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public void onStatus(String status) {
        Notification n = new Notification.Builder(this, CHANNEL)
                .setSmallIcon(android.R.drawable.sym_action_chat)
                .setContentTitle("Teams Phone")
                .setContentText(status)
                .setOngoing(true)
                .setCategory(Notification.CATEGORY_SERVICE)
                .build();
        ((NotificationManager)getSystemService(NOTIFICATION_SERVICE)).notify(FOREGROUND_ID, n);
    }

    @Override public void onAuthenticated() { }

    @Override public void onPayload(JSONObject payload) {
        if (payload == null) return;
        JSONArray chats = payload.optJSONArray("chats");
        if (chats == null) return;
        Map<String, String> current = new HashMap<>();
        int newMessages = 0;
        String latestSender = "";
        String latestPreview = "";
        for (int i = 0; i < chats.length(); i++) {
            JSONObject chat = chats.optJSONObject(i);
            if (chat == null) continue;
            String id = chat.optString("id", "");
            if (id.isEmpty()) continue;
            String fingerprint = chat.optString("count", "0") + "|" +
                    chat.optString("lastTime", "0") + "|" + chat.optString("lastSender", "") +
                    "|" + chat.optString("preview", "");
            current.put(id, fingerprint);
            String previous = lastSeen.get(id);
            if (seeded && previous != null && !previous.equals(fingerprint)) {
                newMessages++;
                latestSender = chat.optString("lastSender", "Yeni mesaj");
                latestPreview = chat.optString("preview", "");
            }
        }
        if (seeded && newMessages > 0) {
            String title = newMessages == 1 ? latestSender : newMessages + " sohbette yeni mesaj";
            String body = latestPreview.isEmpty() ? "Yeni Teams mesajı geldi." : latestPreview;
            Notification n = new Notification.Builder(this, CHANNEL)
                    .setSmallIcon(android.R.drawable.sym_action_chat)
                    .setContentTitle(title)
                    .setContentText(body)
                    .setStyle(new Notification.BigTextStyle().bigText(body))
                    .setAutoCancel(true)
                    .setCategory(Notification.CATEGORY_MESSAGE)
                    .setPriority(Notification.PRIORITY_HIGH)
                    .build();
            ((NotificationManager)getSystemService(NOTIFICATION_SERVICE))
                    .notify((int)(System.currentTimeMillis() & 0x7fffffff), n);
        }
        lastSeen.clear();
        lastSeen.putAll(current);
        seeded = true;
    }

    private void createChannel() {
        if (Build.VERSION.SDK_INT >= 26) {
            NotificationChannel channel = new NotificationChannel(CHANNEL,
                    "Teams mesaj bildirimleri", NotificationManager.IMPORTANCE_HIGH);
            channel.setDescription("Yeni Teams mesajlarını bildirir.");
            ((NotificationManager)getSystemService(NOTIFICATION_SERVICE)).createNotificationChannel(channel);
        }
    }

    @Override public void onDestroy() {
        if (relay != null) relay.close();
        super.onDestroy();
    }
}
