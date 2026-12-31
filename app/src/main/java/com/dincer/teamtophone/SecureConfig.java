package com.dincer.teamtophone;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

final class SecureConfig {
    private static final String PREFS = "teamtophone_private_config";
    private static final String ALIAS = "TeamToPhoneInviteKeyV1";
    private static final String INVITE = "invite_gcm";
    private static final String DEVICE_ID = "device_id";
    private final Context appContext;

    SecureConfig(Context context) { appContext = context.getApplicationContext(); }

    synchronized void saveInvite(String invite) throws Exception {
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        // Android Keystore keys with randomizedEncryptionRequired=true must generate the IV.
        // Supplying our own GCM IV causes: "Caller-provided IV not permitted".
        cipher.init(Cipher.ENCRYPT_MODE, getOrCreateKey());
        byte[] iv = cipher.getIV();
        if (iv == null || iv.length != 12) {
            throw new SecurityException("Android Keystore did not provide a valid AES-GCM IV.");
        }
        byte[] encrypted = cipher.doFinal(invite.getBytes(StandardCharsets.UTF_8));
        byte[] combined = new byte[iv.length + encrypted.length];
        System.arraycopy(iv, 0, combined, 0, iv.length);
        System.arraycopy(encrypted, 0, combined, iv.length, encrypted.length);
        prefs().edit().putString(INVITE, Base64.encodeToString(combined, Base64.NO_WRAP)).apply();
        java.util.Arrays.fill(combined, (byte) 0);
        java.util.Arrays.fill(encrypted, (byte) 0);
    }

    synchronized String loadInvite() throws Exception {
        String stored = prefs().getString(INVITE, null);
        if (stored == null || stored.isEmpty()) return null;
        byte[] combined = Base64.decode(stored, Base64.NO_WRAP);
        if (combined.length < 29) throw new SecurityException("Saved invite is incomplete.");
        byte[] iv = java.util.Arrays.copyOfRange(combined, 0, 12);
        byte[] encrypted = java.util.Arrays.copyOfRange(combined, 12, combined.length);
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, getOrCreateKey(), new GCMParameterSpec(128, iv));
        byte[] clear = cipher.doFinal(encrypted);
        String result = new String(clear, StandardCharsets.UTF_8);
        java.util.Arrays.fill(combined, (byte) 0);
        java.util.Arrays.fill(encrypted, (byte) 0);
        java.util.Arrays.fill(clear, (byte) 0);
        return result;
    }

    synchronized String getOrCreateDeviceId() {
        String existing = prefs().getString(DEVICE_ID, null);
        if (existing != null && existing.length() >= 12) return existing;
        String created = RelayCrypto.encodeBase64Url(RelayCrypto.randomBytes(16));
        prefs().edit().putString(DEVICE_ID, created).apply();
        return created;
    }

    private SecretKey getOrCreateKey() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.containsAlias(ALIAS))
            return ((KeyStore.SecretKeyEntry) store.getEntry(ALIAS, null)).getSecretKey();
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setRandomizedEncryptionRequired(true)
                .build());
        return generator.generateKey();
    }

    private SharedPreferences prefs() {
        return appContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
    }
}
