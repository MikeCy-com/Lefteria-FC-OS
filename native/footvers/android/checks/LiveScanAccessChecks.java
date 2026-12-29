package cy.lefteria.footvers;

import static cy.lefteria.footvers.LiveScanAccess.*;

/** Deterministic GL, GPS, delayed response and watchdog interleavings. */
public final class LiveScanAccessChecks {
    private static int checked;
    private static final long START = 100 * SECOND;
    private static final long FIX = START + SECOND;
    private static final float[] CLOUD = { 1, 0, -2, .5f, 1, 0 };

    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Live scan check " + (checked + 1));
        checked++;
    }

    private static LiveScanAccess open() {
        return new LiveScanAccess(START, START + 25 * SECOND);
    }

    private static void gps(LiveScanAccess state, double east, double north, double accuracy, long time, long now) {
        state.observe(34.7013 + north / 110940, 33.023 + east / 91620, accuracy, time, now);
    }

    private static LiveScanAccess tracking() {
        LiveScanAccess state = open();
        expect(!state.startCamera(START));
        gps(state, 0, 0, 4.5, FIX, FIX);
        expect(state.startCamera(FIX));
        state.frame(FIX, true, true, 1, true, FIX);
        state.model(CLOUD, FIX);
        expect(state.showing(CLOUD, FIX));
        return state;
    }

    private static void area() {
        LiveScanAccess state = open();
        expect(state.snapshot(START).cell() == -1);
        for (double bad : new double[]{0, -1, 10.1, Double.NaN, Double.POSITIVE_INFINITY}) {
            gps(state, 1, 2, bad, FIX, FIX);
            expect(state.snapshot(FIX).signal() == Signal.INACCURATE);
        }
        for (double bad : new double[]{-691, 691, Double.NaN, Double.POSITIVE_INFINITY}) {
            gps(state, bad, 0, 10, FIX, FIX);
            expect(state.snapshot(FIX).signal() == Signal.OUTSIDE);
            gps(state, 0, bad, 10, FIX, FIX);
            expect(state.snapshot(FIX).signal() == Signal.OUTSIDE);
        }
        gps(state, 0, 0, 1, START - 1, FIX);
        gps(state, 0, 0, 1, FIX + 1, FIX);
        expect(state.snapshot(FIX).cell() == -1);
        gps(state, -689, -689, 10, FIX, FIX);
        expect(state.showing(0, FIX) && state.snapshot(FIX).accuracy() == 10);
        gps(state, 689, 689, 10, FIX + 1, FIX + 1);
        expect(state.showing(783, FIX + 1) && !state.showing(0, FIX + 1));
        gps(state, 0, 0, 4.1, FIX + 2, FIX + 2);
        expect(state.snapshot(FIX + 2).accuracy() == 5 && state.showing(406, FIX + 2));
        gps(state, 51, 0, 3, FIX + 3, FIX + 3);
        expect(state.showing(407, FIX + 3));
        gps(state, 0, 51, 3, FIX + 4, FIX + 4);
        expect(state.showing(434, FIX + 4));
        gps(state, 0, 0, 3, FIX + 2, FIX + 5);
        expect(state.showing(434, FIX + 5)); // Late older fix cannot move the map.
        expect(!state.snapshot(FIX + 5).toString().contains("434"));
        gps(state, 699, 0, 3, FIX + 6, FIX + 6);
        expect(state.ended(FIX + 6) == End.GPS && !state.showing(434, FIX + 6));
    }

    private static void clocks() {
        LiveScanAccess state = open();
        expect(!state.startCamera(START));
        gps(state, 0, 0, 11, START, START);
        expect(!state.startCamera(START));
        gps(state, 699, 0, 3, START, START);
        expect(!state.startCamera(START));
        gps(state, 0, 0, 3, FIX, FIX);
        expect(state.startCamera(FIX) && !state.startCamera(FIX));
        state.frame(START, true, true, 1, true, FIX);
        expect(!state.located(START, FIX) && !state.snapshot(FIX).tracking());
        expect(!state.located(FIX - 1, FIX));
        expect(!state.located(FIX + 1, FIX));
        expect(state.located(FIX, FIX));
        state.frame(FIX, true, true, 0, false, FIX);
        long late = FIX + SECOND;
        gps(state, 51, 0, 4, late, late);
        expect(state.located(late - 1, late)); // GPS callback overtook a frame.
        state.frame(late - 1, true, true, 7, false, late);
        expect(state.snapshot(late).paired() && state.snapshot(late).count() == 7);
        expect(!state.located(FIX - 1, late));
        state.frame(late - 1, false, false, 0, false, late + 1);
        state.frame(FIX, false, false, 0, false, late + 2);
        expect(state.snapshot(late + 2).count() == 7);
        expect(state.ended(late + SECOND) == End.STALLED);

        LiveScanAccess slow = open();
        gps(slow, 0, 0, 1, START, START);
        expect(slow.startCamera(START));
        for (int i = 1; i <= 10; i++) {
            long now = START + i * SECOND;
            gps(slow, 0, 0, 1, now, now);
        }
        expect(slow.ended(START + 10 * SECOND + 1) == End.STALLED);
        LiveScanAccess expired = open();
        gps(expired, 0, 0, 4, FIX, FIX + 3 * SECOND + 1);
        expect(expired.snapshot(FIX + 3 * SECOND + 1).cell() == -1);
        gps(expired, 0, 0, 4, FIX + 4 * SECOND, FIX + 4 * SECOND);
        expect(expired.active(FIX + 7 * SECOND));
        expect(expired.ended(FIX + 7 * SECOND + 1) == End.GPS);
        LiveScanAccess waiting = new LiveScanAccess(START, START + 50 * SECOND);
        expect(waiting.ended(START + 45 * SECOND + 1) == End.GPS);
    }

    private static void independentLimits() {
        for (boolean tracking : new boolean[]{true, false}) {
            LiveScanAccess session = open();
            gps(session, 0, 0, 2, START, START);
            expect(session.startCamera(START));
            int limit = tracking ? 180 : 18;
            for (int i = 0; i < limit; i++) {
                long now = START + i * SECOND;
                if (session.needsRefresh(now)) expect(session.renew(now + 25 * SECOND, now));
                gps(session, 0, 0, 2, now, now);
                session.frame(now, tracking, true, 1, false, now);
            }
            long cutoff = START + limit * SECOND;
            expect(session.active(cutoff - 1));
            expect(session.ended(cutoff) == (tracking ? End.TIME_LIMIT : End.TRACKING));
            expect(session.snapshot(cutoff) == null && !session.renew(cutoff + SECOND, cutoff));
        }
    }

    private static void stopAndReset() {
        LiveScanAccess old = tracking();
        expect(old.snapshot(FIX).depth() && old.showing(406, FIX));
        old.close(End.STOPPED);
        old.frame(FIX + 1, true, true, 42, true, FIX + 1);
        old.model(CLOUD, FIX + 2);
        gps(old, 0, 0, 2, FIX + 2, FIX + 2);
        expect(!old.renew(FIX + SECOND, FIX + 2));
        expect(!old.showing(CLOUD, FIX + 2) && !old.showing(406, FIX + 2));
        expect(old.snapshot(FIX + 3) == null && old.ended(FIX + 3) == End.STOPPED);
        LiveScanAccess next = open();
        expect(next.snapshot(START).model() == null && next.snapshot(START).cell() == -1);
        expect(!next.needsRefresh(START) && next.needsRefresh(START + 12 * SECOND));
        expect(next.renew(START + 38 * SECOND, START + 13 * SECOND));
        expect(next.active(START + 26 * SECOND));
        expect(!next.renew(START + 50 * SECOND, START + 38 * SECOND));
        expect(next.ended(START + 38 * SECOND) == End.EXPIRED);

        LiveScanAccess lost = tracking();
        lost.frame(FIX + 1, false, true, 1, true, FIX + 1);
        expect(lost.ended(FIX + 1) == End.TRACKING && !lost.showing(CLOUD, FIX + 1));
        LiveScanAccess poor = tracking();
        gps(poor, 0, 0, 11, FIX + 1, FIX + 1);
        expect(poor.ended(FIX + 1) == End.GPS && poor.snapshot(FIX + 1) == null);
        LiveScanAccess missing = tracking();
        missing.frame(FIX + 1, true, false, 2, false, FIX + 1);
        expect(missing.ended(FIX + 1) == End.GPS);
        LiveScanAccess active = tracking();
        active.frame(FIX + SECOND, true, true, 1, false, FIX + SECOND);
        expect(!active.showing(CLOUD, FIX + SECOND + 1));
        expect(active.snapshot(FIX + SECOND + 1).model() == null);
        active.model(new float[2401 * 6], FIX + SECOND + 1);
        expect(active.snapshot(FIX + SECOND + 1).model() == null);
        active.model(CLOUD, FIX + SECOND + 1);
        expect(active.showing(CLOUD, FIX + SECOND + 1));
        active.model(new float[0], FIX + SECOND + 1);
        expect(!active.showing(CLOUD, FIX + SECOND + 1));
    }

    public static void main(String[] args) {
        area();
        clocks();
        independentLimits();
        stopAndReset();
        System.out.println("Passed " + checked + " live scan location, frame, access and reset checks.");
    }
}
