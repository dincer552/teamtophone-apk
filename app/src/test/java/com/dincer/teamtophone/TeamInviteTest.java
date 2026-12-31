package com.dincer.teamtophone;

import org.junit.Test;
import static org.junit.Assert.*;

public class TeamInviteTest {
    @Test public void parsesHostPairInvite() {
        TeamInvite invite = TeamInvite.parse(
                "TTP1|wss://35.208.151.239.nip.io|host-id|aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa|" +
                "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8");
        assertEquals("wss://35.208.151.239.nip.io", invite.relayBaseUrl);
        assertEquals("host-id", invite.hostId);
        assertEquals("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", invite.pairId);
        assertEquals("wss://35.208.151.239.nip.io/v1/device", invite.deviceEndpoint());
    }

    @Test(expected = IllegalArgumentException.class)
    public void rejectsPlainHttpInvite() {
        TeamInvite.parse("TTP1|http://example.com|host-id|aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa|" +
                "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdH8");
    }
}
