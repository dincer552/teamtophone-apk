package com.dincer.teamtophone;

import org.junit.Test;
import static org.junit.Assert.*;

public class TeamInviteTest {
    private static final String SECRET =
            "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    private static final String PAIR_ID = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    @Test public void migratesLegacyPublicIpInviteWithoutChangingPairingIdentity() {
        TeamInvite invite = TeamInvite.parse(
                "TTP1|wss://35.208.151.239.nip.io|host-id|" + PAIR_ID + "|" + SECRET);
        assertEquals("wss://teamtophone-relay.dinceryuksek.com", invite.relayBaseUrl);
        assertEquals("host-id", invite.hostId);
        assertEquals(PAIR_ID, invite.pairId);
        assertEquals(SECRET, invite.pairSecret);
        assertEquals("wss://teamtophone-relay.dinceryuksek.com/v1/device", invite.deviceEndpoint());
        assertTrue(invite.toInviteString().startsWith(
                "TTP1|wss://teamtophone-relay.dinceryuksek.com|host-id|"));
    }

    @Test public void parsesCurrentCloudflareTunnelInvite() {
        TeamInvite invite = TeamInvite.parse(
                "TTP1|wss://teamtophone-relay.dinceryuksek.com|host-id|" + PAIR_ID + "|" + SECRET);
        assertEquals("wss://teamtophone-relay.dinceryuksek.com", invite.relayBaseUrl);
    }

    @Test public void leavesCustomWssRelayUntouched() {
        TeamInvite invite = TeamInvite.parse(
                "TTP1|wss://relay.example.net|host-id|" + PAIR_ID + "|" + SECRET);
        assertEquals("wss://relay.example.net", invite.relayBaseUrl);
    }

    @Test(expected = IllegalArgumentException.class)
    public void rejectsPlainHttpInvite() {
        TeamInvite.parse("TTP1|http://example.com|host-id|" + PAIR_ID + "|" + SECRET);
    }
}
