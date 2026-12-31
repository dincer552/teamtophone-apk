package com.dincer.teamtophone;

import org.json.JSONObject;
import org.junit.Test;
import static org.junit.Assert.*;

public class RelayCryptoTest {
    @Test public void deviceProofMatchesHostProtocolVector() throws Exception {
        String secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
        String value = "TTP1|device-connect|host-test|aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa|" +
                "device-test-0001|AAECAwQFBgcICQoLDA0ODw";
        assertEquals("Ofb8Ym6zTzz4ThqDBjOZqQI3f66cJ45kvRgN-V5WHEk",
                RelayCrypto.createProof(secret, value));
    }

    @Test public void encryptedEnvelopeRoundTripsAndRejectsTampering() throws Exception {
        String secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
        String pairId = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        String deviceId = "device-test-0001";
        String clear = "{\\"type\\":\\"request\\",\\"operation\\":\\"state.get\\"}";
        JSONObject envelope = RelayCrypto.encryptEnvelope(clear, pairId, deviceId, secret);
        assertEquals(clear, RelayCrypto.decryptEnvelope(envelope, pairId, deviceId, secret));
        envelope.put("data", envelope.getString("data") + "A");
        try {
            RelayCrypto.decryptEnvelope(envelope, pairId, deviceId, secret);
            fail("Tampered envelope must be rejected.");
        } catch (SecurityException expected) {
            assertTrue(expected.getMessage().contains("authentication"));
        }
    }
}
