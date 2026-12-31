package com.dincer.teamtophone;

import org.json.JSONObject;
import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.spec.IvParameterSpec;
import javax.crypto.spec.SecretKeySpec;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Base64;

final class RelayCrypto {
    private static final SecureRandom RANDOM = new SecureRandom();
    private RelayCrypto() { }

    static byte[] decodeBase64Url(String value) {
        if (value == null) throw new IllegalArgumentException("Base64URL değeri eksik.");
        return Base64.getUrlDecoder().decode(value);
    }
    static String encodeBase64Url(byte[] value) {
        return Base64.getUrlEncoder().withoutPadding().encodeToString(value);
    }
    static byte[] randomBytes(int count) {
        byte[] value = new byte[count];
        RANDOM.nextBytes(value);
        return value;
    }
    static String createProof(String secret, String message) throws Exception {
        byte[] key = decodeBase64Url(secret);
        if (key.length != 32) throw new IllegalArgumentException("Pair secret must be 32 bytes.");
        return encodeBase64Url(hmacSha256(key, message.getBytes(StandardCharsets.UTF_8)));
    }
    static boolean verifyProof(String secret, String message, String proof) {
        try {
            return MessageDigest.isEqual(decodeBase64Url(createProof(secret, message)),
                    decodeBase64Url(proof));
        } catch (Exception ignored) { return false; }
    }
    static JSONObject encryptEnvelope(String plaintext, String pairId, String deviceId,
                                      String pairSecret) throws Exception {
        byte[] secret = decodeBase64Url(pairSecret);
        if (secret.length != 32) throw new IllegalArgumentException("Pair secret must be 32 bytes.");
        byte[][] keys = deriveKeys(secret, pairId, deviceId);
        byte[] iv = randomBytes(16);
        Cipher aes = Cipher.getInstance("AES/CBC/PKCS5Padding");
        aes.init(Cipher.ENCRYPT_MODE, new SecretKeySpec(keys[0], "AES"), new IvParameterSpec(iv));
        byte[] cipherText = aes.doFinal(plaintext.getBytes(StandardCharsets.UTF_8));
        String ivText = encodeBase64Url(iv);
        String dataText = encodeBase64Url(cipherText);
        String macInput = "TTP1\\n" + pairId + "\\n" + deviceId + "\\n" + ivText + "\\n" + dataText;
        String macText = encodeBase64Url(hmacSha256(keys[1], macInput.getBytes(StandardCharsets.UTF_8)));
        JSONObject envelope = new JSONObject();
        envelope.put("v", 1);
        envelope.put("pairId", pairId);
        envelope.put("deviceId", deviceId);
        envelope.put("iv", ivText);
        envelope.put("data", dataText);
        envelope.put("mac", macText);
        clear(secret, keys[0], keys[1]);
        return envelope;
    }
    static String decryptEnvelope(JSONObject envelope, String pairId, String deviceId,
                                  String pairSecret) throws Exception {
        if (envelope == null || envelope.optInt("v", -1) != 1 ||
                !pairId.equals(envelope.optString("pairId")) ||
                !deviceId.equals(envelope.optString("deviceId")))
            throw new SecurityException("Relay envelope identity mismatch.");
        String ivText = envelope.getString("iv");
        String dataText = envelope.getString("data");
        String macText = envelope.getString("mac");
        byte[] secret = decodeBase64Url(pairSecret);
        if (secret.length != 32) throw new SecurityException("Invalid pair secret.");
        byte[][] keys = deriveKeys(secret, pairId, deviceId);
        String macInput = "TTP1\\n" + pairId + "\\n" + deviceId + "\\n" + ivText + "\\n" + dataText;
        byte[] expected = hmacSha256(keys[1], macInput.getBytes(StandardCharsets.UTF_8));
        byte[] actual = decodeBase64Url(macText);
        if (!MessageDigest.isEqual(expected, actual)) {
            clear(secret, keys[0], keys[1]);
            throw new SecurityException("Relay envelope authentication failed.");
        }
        byte[] iv = decodeBase64Url(ivText);
        byte[] cipherText = decodeBase64Url(dataText);
        if (iv.length != 16) throw new SecurityException("Invalid envelope IV.");
        Cipher aes = Cipher.getInstance("AES/CBC/PKCS5Padding");
        aes.init(Cipher.DECRYPT_MODE, new SecretKeySpec(keys[0], "AES"), new IvParameterSpec(iv));
        byte[] clearText = aes.doFinal(cipherText);
        clear(secret, keys[0], keys[1]);
        return new String(clearText, StandardCharsets.UTF_8);
    }
    private static byte[][] deriveKeys(byte[] secret, String pairId, String deviceId) throws Exception {
        byte[] salt = ("TeamToPhone|E2E|v1|" + pairId + "|" + deviceId).getBytes(StandardCharsets.UTF_8);
        byte[] info = "AES-256-CBC+HMAC-SHA256".getBytes(StandardCharsets.UTF_8);
        byte[] prk = hmacSha256(salt, secret);
        byte[] block1 = new byte[info.length + 1];
        System.arraycopy(info, 0, block1, 0, info.length);
        block1[block1.length - 1] = 1;
        byte[] encKey = hmacSha256(prk, block1);
        byte[] block2 = new byte[encKey.length + info.length + 1];
        System.arraycopy(encKey, 0, block2, 0, encKey.length);
        System.arraycopy(info, 0, block2, encKey.length, info.length);
        block2[block2.length - 1] = 2;
        byte[] macKey = hmacSha256(prk, block2);
        clear(prk);
        return new byte[][] { encKey, macKey };
    }
    private static byte[] hmacSha256(byte[] key, byte[] value) throws Exception {
        Mac mac = Mac.getInstance("HmacSHA256");
        mac.init(new SecretKeySpec(key, "HmacSHA256"));
        return mac.doFinal(value);
    }
    private static void clear(byte[]... values) {
        for (byte[] value : values) if (value != null)
            java.util.Arrays.fill(value, (byte) 0);
    }
}
