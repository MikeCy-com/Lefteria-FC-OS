package cy.lefteria.play;

/** Pure decisions shared by the debug and Play builds. */
final class PlayDecision {
    static final int UNKNOWN = -1;
    static final int CURRENT = 0;
    static final long RECHECK = 6 * 60 * 60 * 1000L;
    static final long SNOOZE = 24 * 60 * 60 * 1000L;

    private PlayDecision() {}

    static boolean product(String id) {
        return "cy.lefteria.footvers".equals(id) || "cy.lefteria.os".equals(id);
    }

    static int offered(String expected, String reported, int installed, int available,
                       boolean updateAvailable, boolean noUpdate) {
        if (!product(expected) || !expected.equals(reported) || installed <= 0 || updateAvailable == noUpdate)
            return UNKNOWN;
        if (noUpdate) return CURRENT;
        return available > installed && available <= 2_100_000_000 ? available : UNKNOWN;
    }

    static boolean show(int version, int dismissed, long dismissedAt, long now) {
        return version > 0 && (version != dismissed || dismissedAt <= 0 || dismissedAt > now ||
                now - dismissedAt >= SNOOZE);
    }

    static boolean due(long previous, long now, boolean manual) {
        return manual || previous < 0 || now < previous || now - previous >= RECHECK;
    }
}
