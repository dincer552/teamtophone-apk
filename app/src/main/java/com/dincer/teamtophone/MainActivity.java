package com.dincer.teamtophone;

import android.app.Activity;
import android.Manifest;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Build;
import android.graphics.Typeface;
import android.os.Bundle;
import android.text.Html;
import android.util.TypedValue;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import org.json.JSONArray;
import org.json.JSONObject;

public final class MainActivity extends Activity implements RelayClient.Listener {
    private final int accent = 0xFF4B53BC;
    private SecureConfig config;
    private RelayClient relay;
    private LinearLayout root;
    private LinearLayout content;
    private TextView statusView;
    private EditText inviteInput;
    private ScrollView scroll;
    private String activeChatId = "";
    private boolean showingMessages = false;
    private String firstMessageKey = "";

    @Override protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        config = new SecureConfig(this);
        buildBase();
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 7408);
        }
        String saved = null;
        try { saved = config.loadInvite(); } catch (Exception ignored) { }
        if (saved == null || saved.isEmpty()) showSetup();
        else {
            try {
                TeamInvite invite = TeamInvite.parse(saved);
                String canonicalInvite = invite.toInviteString();
                if (!canonicalInvite.equals(saved)) config.saveInvite(canonicalInvite);
                startRelay(invite);
                showChatsPlaceholder();
            } catch (Exception ex) {
                showSetup();
                toast("Kayıtlı davet okunamadı. Yeniden girin.");
            }
        }
    }

    private int dp(int value) {
        return (int) TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, value,
                getResources().getDisplayMetrics());
    }

    private void buildBase() {
        root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(0xFFF3F4F8);
        root.setPadding(dp(16), dp(16), dp(16), dp(12));
        setContentView(root);
        TextView title = new TextView(this);
        title.setText("Teams Phone");
        title.setTextSize(TypedValue.COMPLEX_UNIT_SP, 24);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        title.setTextColor(accent);
        root.addView(title);
        statusView = new TextView(this);
        statusView.setText("Bağlantı bekleniyor.");
        statusView.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        statusView.setTextColor(0xFF596273);
        statusView.setPadding(0, dp(6), 0, dp(12));
        root.addView(statusView);
        scroll = new ScrollView(this);
        content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        scroll.addView(content, new ScrollView.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        root.addView(scroll, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f));
    }

    private void showSetup() {
        content.removeAllViews();
        showingMessages = false;
        addText(content, "Host uygulamasında oluşturulan TTP1 telefon eşleştirme davetini buraya yapıştırın.",
                14, 0xFF444B5A, false);
        inviteInput = new EditText(this);
        inviteInput.setHint("TTP1|wss://...|hostId|pairId|pairSecret");
        try {
            String previous = config.loadInvite();
            if (previous != null) inviteInput.setText(previous);
        } catch (Exception ignored) { }
        inviteInput.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        inviteInput.setMinLines(4);
        inviteInput.setMaxLines(6);
        inviteInput.setGravity(android.view.Gravity.TOP | android.view.Gravity.START);
        inviteInput.setInputType(android.text.InputType.TYPE_CLASS_TEXT |
                android.text.InputType.TYPE_TEXT_FLAG_MULTI_LINE |
                android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        content.addView(inviteInput, matchWrap());
        Button connect = makeButton("Güvenli şekilde eşleştir");
        content.addView(connect, matchWrap());
        connect.setOnClickListener(v -> {
            String raw = inviteInput.getText().toString().trim();
            try {
                TeamInvite invite = TeamInvite.parse(raw);
                config.saveInvite(invite.toInviteString());
                startRelay(invite);
                showChatsPlaceholder();
            } catch (Exception ex) {
                toast(ex.getMessage() == null ? "Davet geçersiz." : ex.getMessage());
            }
        });
        addText(content, "Eşleştirme sırrı Android Keystore AES-GCM ile korunur. Yalnızca WSS kullanılır; düz HTTP kapalıdır.",
                12, 0xFF798293, false);
    }

    private void startRelay(TeamInvite invite) {
        if (relay != null) relay.close();
        relay = new RelayClient(invite, config.getOrCreateDeviceId(), this);
        relay.connect();
    }

    private void showChatsPlaceholder() {
        content.removeAllViews();
        showingMessages = false;
        addText(content, "Host doğrulaması tamamlanınca sohbetler burada görünecek.",
                14, 0xFF596273, false);
        Button refresh = makeButton("Sohbetleri yenile");
        content.addView(refresh, matchWrap());
        refresh.setOnClickListener(v -> { if (relay != null) relay.requestState(); });
        Button change = makeButton("Eşleştirme ayarları");
        content.addView(change, matchWrap());
        change.setOnClickListener(v -> showSetup());
    }

    private void renderChats(JSONObject state) {
        JSONArray chats = state.optJSONArray("chats");
        if (chats == null) {
            addText(content, "Relay yanıtında sohbet listesi bulunamadı.", 13, 0xFFB3261E, false);
            return;
        }
        content.removeAllViews();
        showingMessages = false;
        activeChatId = "";
        addText(content, "Sohbetler · " + chats.length(), 17, 0xFF202533, true);
        for (int i = 0; i < chats.length(); i++) {
            JSONObject chat = chats.optJSONObject(i);
            if (chat == null) continue;
            String id = chat.optString("id", "");
            String name = chat.optString("title", "Sohbet");
            String preview = chat.optString("preview", "");
            Button item = makeButton(name + (preview.isEmpty() ? "" : "\n" + preview));
            item.setGravity(android.view.Gravity.START | android.view.Gravity.CENTER_VERTICAL);
            item.setMinHeight(dp(64));
            content.addView(item, matchWrap());
            item.setOnClickListener(v -> {
                activeChatId = id;
                showingMessages = true;
                relay.requestMessages(id, null, 60);
                content.removeAllViews();
                addText(content, name + " yükleniyor...", 15, 0xFF202533, true);
            });
        }
        Button refresh = makeButton("Yenile");
        content.addView(refresh, matchWrap());
        refresh.setOnClickListener(v -> { if (relay != null) relay.requestState(); });
        Button settings = makeButton("Eşleştirme ayarları");
        content.addView(settings, matchWrap());
        settings.setOnClickListener(v -> showSetup());
    }

    private void renderMessages(JSONObject data) {
        JSONArray messages = data.optJSONArray("messages");
        JSONObject chat = data.optJSONObject("chat");
        content.removeAllViews();
        showingMessages = true;
        String chatName = chat == null ? "Sohbet" : chat.optString("title", "Sohbet");
        addText(content, chatName, 18, 0xFF202533, true);
        Button back = makeButton("← Sohbetlere dön");
        content.addView(back, matchWrap());
        back.setOnClickListener(v -> { if (relay != null) relay.requestState(); });
        firstMessageKey = "";
        if (messages != null) {
            if (messages.length() > 0) firstMessageKey = messages.optJSONObject(0).optString("key", "");
            for (int i = 0; i < messages.length(); i++) {
                JSONObject message = messages.optJSONObject(i);
                if (message == null) continue;
                String sender = message.optString("sender", "");
                String html = message.optString("html", "");
                TextView body = new TextView(this);
                body.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
                body.setTextColor(0xFF262B35);
                body.setPadding(dp(12), dp(9), dp(12), dp(9));
                body.setBackgroundColor(message.optBoolean("me", false) ? 0xFFE5E9FF : 0xFFFFFFFF);
                CharSequence safeText = android.os.Build.VERSION.SDK_INT >= 24
                        ? Html.fromHtml(html, Html.FROM_HTML_MODE_COMPACT) : Html.fromHtml(html);
                body.setText(sender.isEmpty() ? safeText : sender + "\n" + safeText);
                content.addView(body, matchWrap());
            }
        }
        if (data.optBoolean("hasMore", false) && !firstMessageKey.isEmpty()) {
            Button older = makeButton("Daha eski mesajlar");
            content.addView(older, matchWrap());
            older.setOnClickListener(v -> relay.requestMessages(activeChatId, firstMessageKey, 60));
        }
    }

    @Override public void onStatus(String status) { statusView.setText(status); }

    @Override public void onAuthenticated() {
        content.removeAllViews();
        addText(content, "Host doğrulandı. Şifreli sohbet verisi alınıyor...",
                14, 0xFF356B45, false);
    }

    @Override public void onPayload(JSONObject payload) {
        if (payload == null) return;
        if (payload.has("chats")) renderChats(payload);
        else if (payload.has("messages")) renderMessages(payload);
        else if (showingMessages && relay != null) relay.requestMessages(activeChatId, null, 60);
    }

    private TextView addText(LinearLayout parent, String value, int size, int color, boolean bold) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(TypedValue.COMPLEX_UNIT_SP, size);
        view.setTextColor(color);
        if (bold) view.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        view.setPadding(0, dp(8), 0, dp(8));
        parent.addView(view, matchWrap());
        return view;
    }

    private Button makeButton(String text) {
        Button button = new Button(this);
        button.setText(text);
        button.setAllCaps(false);
        button.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
        button.setTextColor(0xFF222738);
        button.setMinHeight(dp(48));
        return button;
    }

    private LinearLayout.LayoutParams matchWrap() {
        return new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.WRAP_CONTENT);
    }

    private void toast(String message) { Toast.makeText(this, message, Toast.LENGTH_LONG).show(); }

    @Override protected void onStart() {
        super.onStart();
        stopService(new Intent(this, MessageMonitorService.class));
        if (relay == null) {
            try {
                String saved = config.loadInvite();
                if (saved != null && !saved.isEmpty()) {
                    TeamInvite invite = TeamInvite.parse(saved);
                    String canonicalInvite = invite.toInviteString();
                    if (!canonicalInvite.equals(saved)) config.saveInvite(canonicalInvite);
                    startRelay(invite);
                    showChatsPlaceholder();
                }
            } catch (Exception ignored) { }
        }
    }

    @Override protected void onStop() {
        if (relay != null) {
            relay.close();
            relay = null;
        }
        try {
            String saved = config.loadInvite();
            if (saved != null && !saved.isEmpty()) {
                Intent service = new Intent(this, MessageMonitorService.class);
                if (Build.VERSION.SDK_INT >= 26) startForegroundService(service);
                else startService(service);
            }
        } catch (Exception ignored) { }
        super.onStop();
    }

    @Override protected void onDestroy() {
        if (relay != null) relay.close();
        super.onDestroy();
    }
}
