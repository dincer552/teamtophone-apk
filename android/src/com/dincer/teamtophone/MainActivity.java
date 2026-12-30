package com.dincer.teamtophone;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

public class MainActivity extends Activity {
    private static final String PREFS = "cfg";
    private static final int ACCENT = 0xFF4B53BC;

    private LinearLayout root;
    private WebView web;
    private boolean showingSettings = false;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        try {
            getWindow().setStatusBarColor(ACCENT);
        } catch (Throwable ignored) { }
        root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(0xFFF2F3F8);
        setContentView(root);

        String server = prefs().getString("server", "");
        String token = prefs().getString("token", "");
        if (server.length() == 0 || token.length() == 0) {
            showSettings();
        } else {
            showWeb(server, token);
        }
    }

    private SharedPreferences prefs() {
        return getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }

    private int dp(int v) {
        return (int) TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, v, getResources().getDisplayMetrics());
    }

    private void toast(String s) {
        Toast.makeText(this, s, Toast.LENGTH_SHORT).show();
    }

    // ---------------- Settings screen ----------------
    private void showSettings() {
        showingSettings = true;
        if (web != null) {
            root.removeView(web);
            web.destroy();
            web = null;
        }
        root.removeAllViews();

        ScrollView sv = new ScrollView(this);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(22), dp(28), dp(22), dp(22));
        sv.addView(box, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        root.addView(sv, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));

        TextView title = new TextView(this);
        title.setText("Teams Phone");
        title.setTextSize(TypedValue.COMPLEX_UNIT_SP, 26);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        title.setTextColor(ACCENT);
        box.addView(title);

        TextView desc = new TextView(this);
        desc.setText("Bilgisayardaki TeamToPhone program\u0131nda g\u00f6r\u00fcnen sunucu adresini ve giri\u015f anahtar\u0131n\u0131 girin.\r\nTelefon, bilgisayarla ayn\u0131 Wi-Fi a\u011f\u0131nda olmal\u0131d\u0131r.");
        desc.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
        desc.setTextColor(0xFF444B5A);
        desc.setPadding(0, dp(8), 0, dp(20));
        box.addView(desc);

        TextView l1 = new TextView(this);
        l1.setText("Sunucu adresi");
        l1.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        l1.setTextColor(0xFF6B7280);
        box.addView(l1);

        final EditText inServer = new EditText(this);
        inServer.setHint("http://192.168.1.20:5088");
        inServer.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        inServer.setSingleLine(true);
        inServer.setText(prefs().getString("server", ""));
        inServer.setTextSize(TypedValue.COMPLEX_UNIT_SP, 16);
        box.addView(inServer);

        TextView l2 = new TextView(this);
        l2.setText("Giri\u015f anahtar\u0131 (token)");
        l2.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        l2.setTextColor(0xFF6B7280);
        l2.setPadding(0, dp(14), 0, 0);
        box.addView(l2);

        final EditText inToken = new EditText(this);
        inToken.setHint("orn: k7m2pq4x");
        inToken.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        inToken.setSingleLine(true);
        inToken.setText(prefs().getString("token", ""));
        inToken.setTextSize(TypedValue.COMPLEX_UNIT_SP, 16);
        box.addView(inToken);

        Button btn = new Button(this);
        btn.setText("Ba\u011flan");
        btn.setAllCaps(false);
        btn.setTextColor(Color.WHITE);
        btn.setTextSize(TypedValue.COMPLEX_UNIT_SP, 17);
        btn.setTypeface(Typeface.DEFAULT_BOLD);
        btn.setBackgroundColor(ACCENT);
        LinearLayout.LayoutParams blp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(50));
        blp.topMargin = dp(22);
        box.addView(btn, blp);

        btn.setOnClickListener(new View.OnClickListener() {
            public void onClick(View v) {
                String s = inServer.getText().toString().trim();
                String t = inToken.getText().toString().trim();
                if (s.length() == 0) { toast("Sunucu adresini girin"); return; }
                if (!s.startsWith("http://") && !s.startsWith("https://")) s = "http://" + s;
                Uri u;
                try { u = Uri.parse(s); } catch (Exception e) { toast("Adres ge\u00e7ersiz"); return; }
                String q = u.getQueryParameter("t");
                if (q != null && q.length() > 0) t = q;
                if (u.getHost() == null || u.getHost().length() == 0) { toast("Adres ge\u00e7ersiz"); return; }
                if (t.length() == 0) { toast("Giri\u015f anahtar\u0131n\u0131 girin"); return; }
                String base = u.getScheme() + "://" + u.getHost() + (u.getPort() > 0 ? ":" + u.getPort() : "");
                prefs().edit().putString("server", base).putString("token", t).apply();
                showWeb(base, t);
            }
        });

        TextView hint = new TextView(this);
        hint.setText("Adres ve anahtar, bilgisayardaki TeamToPhone penceresinde yazar. Sunucu program\u0131 a\u00e7\u0131k oldu\u011fu s\u00fcrece sohbetler otomatik g\u00fcncellenir.");
        hint.setTextSize(TypedValue.COMPLEX_UNIT_SP, 12);
        hint.setTextColor(0xFF8A90A0);
        hint.setPadding(0, dp(18), 0, 0);
        box.addView(hint);
    }

    // ---------------- Web view ----------------
    private void showWeb(String server, String token) {
        showingSettings = false;
        root.removeAllViews();
        if (web == null) {
            web = new WebView(this);
            WebSettings ws = web.getSettings();
            ws.setJavaScriptEnabled(true);
            ws.setDomStorageEnabled(true);
            ws.setLoadsImagesAutomatically(true);
            ws.setCacheMode(WebSettings.LOAD_NO_CACHE);
            ws.setUserAgentString(ws.getUserAgentString() + " TeamToPhone/1.0");
            web.setBackgroundColor(0xFFF2F3F8);
            web.setWebViewClient(new WebViewClient() {
                @Override
                public boolean shouldOverrideUrlLoading(WebView view, String url) {
                    return handleUrl(url);
                }

                @Override
                public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                    if (Build.VERSION.SDK_INT >= 21) {
                        return handleUrl(request.getUrl() == null ? null : request.getUrl().toString());
                    }
                    return false;
                }

                @Override
                public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                    if (Build.VERSION.SDK_INT >= 23 && request != null && request.isForMainFrame()) {
                        showLoadError();
                    }
                }

                @SuppressWarnings("deprecation")
                @Override
                public void onReceivedError(WebView view, int errorCode, String description, String failingUrl) {
                    if (Build.VERSION.SDK_INT < 23) showLoadError();
                }
            });
        }
        root.addView(web, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        web.loadUrl(server + "/?t=" + Uri.encode(token));
    }

    private boolean handleUrl(String url) {
        if (url == null) return false;
        if (url.startsWith("teamtophone://")) {
            showSettings();
            return true;
        }
        String server = prefs().getString("server", "");
        if (server.length() > 0 && url.startsWith(server)) return false;
        if (url.startsWith("http://") || url.startsWith("https://") || url.startsWith("mailto:") || url.startsWith("tel:")) {
            try {
                startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)));
            } catch (Exception ignored) { }
            return true;
        }
        return true;
    }

    private void showLoadError() {
        if (web == null) return;
        String html = "<!DOCTYPE html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1'></head>" +
                "<body style='font-family:sans-serif;padding:28px;color:#1f2328;background:#f2f3f8'>" +
                "<h2 style='color:#4b53bc'>Sunucuya ba\u011flan\u0131lamad\u0131</h2>" +
                "<p>Bilgisayarda <b>TeamToPhone</b> program\u0131n\u0131n a\u00e7\u0131k oldu\u011fundan ve telefonun ayn\u0131 Wi-Fi a\u011f\u0131nda oldu\u011fundan emin olun.</p>" +
                "<p>Windows g\u00fcvenlik duvar\u0131 ilk \u00e7al\u0131\u015ft\u0131rmada izin istemi\u015f olabilir; \u00d6zel a\u011flar i\u00e7in izin verin.</p>" +
                "<p style='margin-top:26px'><a href='teamtophone://settings' style='color:#4b53bc;font-weight:bold'>Sunucu ayarlar\u0131n\u0131 de\u011fi\u015ftir</a></p>" +
                "</body></html>";
        web.loadDataWithBaseURL(null, html, "text/html", "utf-8", null);
    }

    @Override
    public void onBackPressed() {
        if (showingSettings) {
            String server = prefs().getString("server", "");
            String token = prefs().getString("token", "");
            if (server.length() > 0 && token.length() > 0) {
                showWeb(server, token);
                return;
            }
            super.onBackPressed();
            return;
        }
        if (web != null && web.canGoBack()) {
            web.goBack();
            return;
        }
        super.onBackPressed();
    }

    @Override
    protected void onDestroy() {
        if (web != null) {
            try { web.destroy(); } catch (Throwable ignored) { }
            web = null;
        }
        super.onDestroy();
    }
}
