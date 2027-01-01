package com.dincer.teamtophone;

import java.net.URI;
import java.util.regex.Pattern;

final class TeamInvite {
    private static final Pattern PAIR_ID = Pattern.compile("^[a-fA-F0-9]{32}$");
    private static final String LEGACY_RELAY_HOST = "35.208.151.239.nip.io";
    private static final String CURRENT_RELAY_BASE_URL = "wss://teamtophone-relay.dinceryuksek.com";
    final String relayBaseUrl;
    final String hostId;
    final String pairId;
    final String pairSecret;

    private TeamInvite(String relayBaseUrl, String hostId, String pairId, String pairSecret) {
        this.relayBaseUrl = relayBaseUrl;
        this.hostId = hostId;
        this.pairId = pairId;
        this.pairSecret = pairSecret;
    }

    static TeamInvite parse(String raw) {
        if (raw == null) throw new IllegalArgumentException("Eşleştirme daveti boş.");
        String[] parts = raw.trim().split("\\|", -1);
        if (parts.length != 5 || !"TTP1".equals(parts[0]))
            throw new IllegalArgumentException("Davet biçimi geçersiz. Host'tan TTP1 daveti alın.");
        String relay = parts[1].trim();
        String host = parts[2].trim();
        String pair = parts[3].trim();
        String secret = parts[4].trim();
        URI uri;
        try { uri = URI.create(relay); }
        catch (Exception ex) { throw new IllegalArgumentException("Relay adresi geçersiz."); }
        if (!"wss".equalsIgnoreCase(uri.getScheme()) || uri.getHost() == null ||
                uri.getHost().isEmpty() || (uri.getPath() != null && !uri.getPath().isEmpty() &&
                !"/".equals(uri.getPath())) || uri.getQuery() != null || uri.getFragment() != null)
            throw new IllegalArgumentException("Relay adresi yalnızca wss:// taban adresi olmalıdır.");
        if (host.isEmpty() || host.length() > 128)
            throw new IllegalArgumentException("Host kimliği geçersiz.");
        if (!PAIR_ID.matcher(pair).matches())
            throw new IllegalArgumentException("Eşleştirme kimliği geçersiz.");
        if (RelayCrypto.decodeBase64Url(secret).length != 32)
            throw new IllegalArgumentException("Eşleştirme sırrı 256 bit olmalıdır.");

        // Migrate only the retired public-IP hostname. Keep Host ID, pair ID and
        // pair secret byte-for-byte so an existing trusted phone remains paired.
        if (LEGACY_RELAY_HOST.equalsIgnoreCase(uri.getHost()) &&
                uri.getPort() == -1 && (uri.getPath() == null || uri.getPath().isEmpty() || "/".equals(uri.getPath()))) {
            relay = CURRENT_RELAY_BASE_URL;
        }

        return new TeamInvite(relay.replaceAll("/+$", ""), host, pair, secret);
    }

    String toInviteString() {
        return "TTP1|" + relayBaseUrl + "|" + hostId + "|" + pairId + "|" + pairSecret;
    }

    String deviceEndpoint() { return relayBaseUrl + "/v1/device"; }
}
