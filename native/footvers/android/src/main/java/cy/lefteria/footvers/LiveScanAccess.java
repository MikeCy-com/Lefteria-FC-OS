package cy.lefteria.footvers;

/** One instance per video session. The UI, GPS and GL callback clocks are all
 * elapsed-realtime nanoseconds. Closing a session is irreversible. */
final class LiveScanAccess {
    static final long SECOND = 1_000_000_000L;
    static final int GRID = 28, CELL = 50;
    enum End { STOPPED, EXPIRED, GPS, STALLED, TRACKING, TIME_LIMIT }
    enum Signal { WAITING, INACCURATE, OUTSIDE, READY }
    record Snapshot(Signal signal, int cell, int accuracy, boolean tracking, boolean paired,
                    int count, boolean depth, float[] model) {
        @Override public String toString() { return "Private live scan"; }
    }

    private final long start;
    private long until, camera, exposure, observed, previousTime, modelTime;
    private int cell = -1, accuracy, count;
    private boolean tracking, paired, depth;
    private Signal signal = Signal.WAITING;
    private End end;
    private float[] model;

    LiveScanAccess(long start, long until) {
        this.start = start;
        this.until = until;
    }

    synchronized void close(End reason) {
        if (end == null) end = reason;
        model = null;
        cell = -1;
        signal = Signal.WAITING;
        count = accuracy = 0;
        tracking = paired = depth = false;
        until = camera = exposure = observed = previousTime = modelTime = 0;
    }

    synchronized End ended(long now) {
        if (end == null) {
            if (now - start >= 180 * SECOND) close(End.TIME_LIMIT);
            else if (now >= until) close(End.EXPIRED);
            else if (observed == 0 ? now - start > 45 * SECOND : now - observed > 3 * SECOND) close(End.GPS);
            else if (camera > 0 && !tracking && now - camera >= 18 * SECOND) close(End.TRACKING);
            else if (camera > 0 && (exposure == 0 ? now - camera > 10 * SECOND : now - exposure > SECOND))
                close(End.STALLED);
        }
        return end;
    }

    synchronized boolean active(long now) { return now >= start && ended(now) == null; }

    synchronized boolean renew(long deadline, long now) {
        if (!active(now) || deadline <= now) return false;
        until = deadline;
        return true;
    }

    synchronized boolean needsRefresh(long now) { return active(now) && until - now <= 13 * SECOND; }

    synchronized boolean startCamera(long now) {
        if (!active(now) || camera != 0 || signal != Signal.READY || now < observed) return false;
        camera = now;
        return true;
    }

    /** Retain only the current cell, precision and two timing values. If an updated
     * GPS fix overtakes a camera callback, its predecessor can still qualify that
     * exposure without retaining any earlier position or movement history. */
    synchronized void observe(double latitude, double longitude, double metres, long time, long now) {
        if (!active(now) || time < start || time <= observed || time > now || now - time > 3 * SECOND) return;
        double east = LimassolGeometry.east(longitude), north = LimassolGeometry.north(latitude);
        double bound = LimassolGeometry.BOUND;
        if (!(metres > 0 && metres <= 10)) signal = Signal.INACCURATE;
        else if (!(Math.abs(east) + metres <= bound && Math.abs(north) + metres <= bound)) signal = Signal.OUTSIDE;
        else {
            signal = Signal.READY;
            cell = (int) Math.floor((north + bound) / CELL) * GRID + (int) Math.floor((east + bound) / CELL);
            accuracy = (int) Math.ceil(metres);
            previousTime = observed;
            observed = time;
            return;
        }
        if (observed != 0) close(End.GPS);
    }

    synchronized boolean located(long stamp, long now) {
        if (!active(now) || camera == 0 || stamp < camera || stamp > now || now - stamp > SECOND) return false;
        long fix = stamp >= observed ? observed : previousTime;
        return fix > 0 && fix <= stamp && stamp - fix <= 3 * SECOND;
    }

    /** A replayed timestamp cannot keep either the watchdog or the miniature alive. */
    synchronized void frame(long stamp, boolean tracked, boolean located, int points, boolean withDepth, long now) {
        if (!active(now) || camera == 0 || stamp < camera || stamp <= exposure || stamp > now || now - stamp > SECOND) return;
        if (tracking && !tracked) { close(End.TRACKING); return; }
        exposure = stamp;
        tracking = tracked;
        boolean accepted = tracked && located && located(stamp, now);
        if (paired && !accepted) { close(End.GPS); return; }
        paired = accepted;
        count = paired ? Math.max(0, points) : 0;
        depth = paired && withDepth;
        if (count == 0) model = null;
    }

    synchronized void model(float[] points, long now) {
        if (!active(now) || !paired || count == 0 || exposure <= modelTime ||
                points == null || points.length == 0 || points.length % 6 != 0 || points.length > 2400 * 6) {
            model = null;
            return;
        }
        model = points;
        modelTime = exposure;
    }

    synchronized Snapshot snapshot(long now) {
        if (!active(now)) return null;
        if (now - modelTime > SECOND) model = null;
        return new Snapshot(signal, cell, accuracy, tracking, paired, count, depth, model);
    }

    synchronized boolean showing(float[] points, long now) {
        return active(now) && paired && model != null && model == points && now - modelTime <= SECOND;
    }

    synchronized boolean showing(int tile, long now) {
        return active(now) && signal == Signal.READY && tile == cell;
    }
}
