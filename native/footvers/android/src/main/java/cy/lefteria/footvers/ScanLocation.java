package cy.lefteria.footvers;

import java.util.Arrays;

/** One foreground camera session. Sensor and GPS times are elapsed-realtime nanoseconds.
 * Use one wall-clock origin for all six wire timestamps, regardless of callback order. */
final class ScanLocation {
    private static final long MS = 1_000_000L;
    private static final long CAPTURE = 180_000 * MS, SUBMIT = 600_000 * MS;
    enum Signal { WAIT, INACCURATE, OUTSIDE, FAR, READY }
    enum Spacing { FIRST, CLOSE, LINE, SUITABLE }

    record Reading(double latitude, double longitude, double accuracy, long time) {
        double east() { return LimassolGeometry.east(longitude); }
        double north() { return LimassolGeometry.north(latitude); }
        @Override public String toString() { return "Private scan observation"; }
    }

    private final long start, epoch;
    private final Reading[] readings = new Reading[3];
    private final long[] exposures = new long[3];
    private int count;
    private boolean closed;

    ScanLocation(long start, long epoch) {
        this.start = start;
        this.epoch = epoch;
    }

    static long detailDuration(boolean allowed, long now, long readUntil, long itemUntil) {
        long end = Math.min(readUntil, itemUntil);
        return allowed && end > now ? end - now : 0;
    }

    static String tile(Object value, Object phase, Object registered) {
        if (!(value instanceof Integer index) || index < 0 || index >= 784) return "";
        String title = "Περιοχή χάρτη · κελί " + (index + 1) + "/784";
        if (!"ready".equals(phase) || !(registered instanceof Boolean placed)) return title;
        return title + (placed ? "\nΕκτίμηση θέσης 3D · ιδιωτική" : "\nΣχετικό 3D μόνο");
    }

    private long millis(long time) { return epoch + (time - start) / MS; }

    boolean clockValid(long now, long wall) {
        return now >= start && wall > 0 && Math.abs(millis(now) - wall) <= 3_000;
    }

    boolean capturing(long now) {
        return !closed && now >= start && count < 3 && now - (count == 0 ? start : exposures[0]) <= CAPTURE;
    }

    synchronized boolean fresh(long now) {
        return !closed && count == 3 && now >= exposures[2] && now - readings[0].time <= SUBMIT;
    }

    Signal signal(Reading fix, long now) {
        if (!capturing(now) || fix == null || fix.time < start || fix.time > now ||
                now - fix.time > 3_000 * MS || count > 0 &&
                millis(fix.time) <= millis(readings[count - 1].time)) return Signal.WAIT;
        if (!(fix.accuracy > 0 && fix.accuracy <= 10)) return Signal.INACCURATE;
        if (!(Math.abs(fix.east()) + fix.accuracy <= LimassolGeometry.BOUND &&
                Math.abs(fix.north()) + fix.accuracy <= LimassolGeometry.BOUND)) return Signal.OUTSIDE;
        for (int i = 0; i < count; i++)
            if (Math.hypot(fix.east() - readings[i].east(), fix.north() - readings[i].north()) > 100)
                return Signal.FAR;
        return Signal.READY;
    }

    /** Advice for the next usable fix. Never a condition for accepting a photo. */
    Spacing spacing(Reading next) {
        if (count == 0) return Spacing.FIRST;
        Reading a = readings[0], b = count == 1 ? next : readings[1];
        double abX = b.east() - a.east(), abY = b.north() - a.north();
        double error = Math.max(a.accuracy, Math.max(b.accuracy, next.accuracy));
        double minimum = Math.max(2, 3 * error);
        double ab = Math.hypot(abX, abY);
        if (ab < minimum) return Spacing.CLOSE;
        if (count == 1) return Spacing.SUITABLE;
        double acX = next.east() - a.east(), acY = next.north() - a.north();
        double ac = Math.hypot(acX, acY), bc = Math.hypot(acX - abX, acY - abY);
        if (Math.min(ac, bc) < minimum) return Spacing.CLOSE;
        double altitude = Math.abs(abX * acY - abY * acX) / Math.max(ab, Math.max(ac, bc));
        return altitude > Math.max(.75, 2 * error) ? Spacing.SUITABLE : Spacing.LINE;
    }

    /** Accept only an actual, matching shutter event, total capture result and JPEG buffer. */
    boolean append(Reading fix, long requested, long shutter, long sensor, long jpeg, long now) {
        if (requested < start || shutter < requested || shutter != sensor || sensor != jpeg || shutter > now ||
                signal(fix, shutter) != Signal.READY ||
                count > 0 && millis(shutter) <= millis(exposures[count - 1])) return false;
        readings[count] = fix;
        exposures[count++] = shutter;
        return true;
    }

    int count() { return count; }
    int accuracy(int index) { return (int) Math.ceil(readings[index].accuracy); }

    synchronized String fields(long now) {
        if (!fresh(now)) throw new IllegalStateException();
        StringBuilder text = new StringBuilder("\"location_consent\":true,\"fixes\":[");
        for (int i = 0; i < 3; i++) {
            Reading fix = readings[i];
            if (i > 0) text.append(',');
            text.append("{\"latitude\":").append(fix.latitude)
                    .append(",\"longitude\":").append(fix.longitude)
                    .append(",\"accuracy_m\":").append(fix.accuracy)
                    .append(",\"observed_ms\":").append(millis(fix.time))
                    .append(",\"captured_ms\":").append(millis(exposures[i])).append('}');
        }
        return text.append("],").toString();
    }

    synchronized void clear() {
        closed = true;
        Arrays.fill(readings, null);
        Arrays.fill(exposures, 0);
        count = 0;
    }
}
