package cy.lefteria.footvers;

import java.util.Locale;

/** Ephemeral pair-view decisions only. Never hold a coordinate, route or member identifier. */
final class FriendMapPolicy {
    private FriendMapPolicy() {}

    enum Focus { SELF, PAIR, FRIEND }

    /** The camera measures both axes in units of viewport width. Keep enough room for both pins
     * even after tilting. With span >= 2.4 times separation, the near point grows by < 19%.
     * A zero span selects the relative fallback rather than silently clamping the camera. */
    static double pairSpan(double east, double north, int width, int height, int pad) {
        if (width <= 2 * pad || height <= 2 * pad || pad < 0) return 0;
        double horizontal = Math.abs(east) * width / (width - 2.0 * pad);
        double vertical = Math.abs(north) * width / (height - 2.0 * pad);
        double span = Math.max(220, Math.max(Math.hypot(east, north) * 2.4, Math.max(horizontal, vertical) * 1.2));
        return span <= 1360 ? span : 0;
    }

    static long until(long now, long session, long own, long peer, long observed, boolean acknowledged) {
        if (!acknowledged || observed > now + 3_000L || observed <= now - 30_000L) return 0;
        long end = Math.min(Math.min(session, own), Math.min(peer, observed + 30_000L));
        return end > now ? end : 0;
    }

    static String initials(String name) {
        String first = "", last = "";
        for (String part : name.trim().split("\\s+")) {
            int letter = part.codePoints().filter(Character::isLetter).findFirst().orElse(-1);
            if (letter < 0) continue;
            String value = new String(Character.toChars(Character.toUpperCase(letter)));
            if (first.isEmpty()) first = value;
            else last = value;
        }
        return first.isEmpty() ? "Φ" : first + last;
    }

    private static boolean valid(double lat, double lon) {
        return Math.abs(lat) <= 90 && Math.abs(lon) <= 180;
    }

    static String distance(double lat, double lon, double otherLat, double otherLon) {
        if (!valid(lat, lon) || !valid(otherLat, otherLon)) return "";
        double ns = Math.sin(Math.toRadians(otherLat - lat) / 2);
        double ew = Math.sin(Math.toRadians(otherLon - lon) / 2);
        double half = ns * ns + ew * ew * Math.cos(Math.toRadians(lat)) * Math.cos(Math.toRadians(otherLat));
        double metres = 12_742_000 * Math.asin(Math.sqrt(Math.max(0, Math.min(1, half))));
        if (metres < 10) return "< 10 μ.";
        if (metres < 995) return "≈ " + Math.round(metres / 10) * 10 + " μ.";
        return String.format(Locale.forLanguageTag("el-CY"), "≈ %.1f χλμ.", metres / 1000);
    }

    /** Separate only the labels in screen space. The actual dots stay on the projected locations. */
    record Labels(float self, float friend) {}
    static Labels labels(float self, float friend, float width, float density) {
        float pad = 22 * density, gap = 45 * density;
        float a = Math.max(pad, Math.min(width - pad, self));
        float b = Math.max(pad, Math.min(width - pad, friend));
        if (Math.abs(a - b) >= gap) return new Labels(a, b);
        float start = Math.max(pad, Math.min(width - pad - gap, (a + b - gap) / 2));
        return self <= friend ? new Labels(start, start + gap) : new Labels(start + gap, start);
    }
}
