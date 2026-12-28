package cy.lefteria.footvers;

import java.nio.charset.StandardCharsets;
import java.util.UUID;
import java.util.List;
import static cy.lefteria.footvers.ScanLocation.*;

/** Pure decision checks. No mobile services, private media or billing required. */
public final class WorldPolicyChecks {
    private static int checked;

    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError();
        checked++;
    }

    private static void offers() {
        UUID page = UUID.randomUUID(), listing = UUID.randomUUID(), ad = UUID.randomUUID(), delivery = UUID.randomUUID();
        BoardLayout.Offer good = new BoardLayout.Offer(page, 2, listing, 3, ad, 4, delivery, "A", 500);
        expect(good.matches(good, 499));
        expect(!good.matches(good, 500));
        expect(!good.matches(null, 100));
        expect(!good.matches(new BoardLayout.Offer(page, 3, listing, 3, ad, 4, delivery, "A", 500), 100));
        expect(!good.matches(new BoardLayout.Offer(page, 2, listing, 4, ad, 4, delivery, "A", 500), 100));
        expect(!good.matches(new BoardLayout.Offer(page, 2, listing, 3, ad, 5, delivery, "A", 500), 100));
        expect(!good.matches(new BoardLayout.Offer(page, 2, listing, 3, ad, 4, UUID.randomUUID(), "A", 500), 100));
        expect(!good.matches(new BoardLayout.Offer(page, 2, listing, 3, ad, 4, delivery, "B", 500), 100));
        expect(!new BoardLayout.Offer(page, 2, listing, 3, ad, 4, null, "A", 500).current(100));
        expect(!new BoardLayout.Offer(page, 2, null, 3, ad, 4, delivery, "A", 500).current(100));
        expect(!new BoardLayout.Offer(page, 2, listing, 3, ad, 4, new UUID(0,0), "A", 500).current(100));
        expect(!new BoardLayout.Offer(page, 2, listing, 3, ad, 4, delivery, "   ", 500).current(100));
    }

    private static void cycling() {
        BoardLayout.Offer first = new BoardLayout.Offer(UUID.randomUUID(), 1, UUID.randomUUID(), 2,
                UUID.randomUUID(), 3, UUID.randomUUID(), "A", 500);
        BoardLayout.Offer expired = new BoardLayout.Offer(UUID.randomUUID(), 1, UUID.randomUUID(), 2,
                UUID.randomUUID(), 3, UUID.randomUUID(), "B", 400);
        BoardLayout.Offer second = new BoardLayout.Offer(UUID.randomUUID(), 1, UUID.randomUUID(), 2,
                UUID.randomUUID(), 3, UUID.randomUUID(), "C", 600);
        List<BoardLayout.Offer> offers = List.of(first, expired, second);
        expect(BoardLayout.step(offers, null, 1, 400) == 0);
        expect(BoardLayout.step(offers, first, 1, 400) == 2);
        expect(BoardLayout.step(offers, first, -1, 400) == 2);
        expect(BoardLayout.step(offers, second, 1, 400) == 0);
        expect(BoardLayout.step(offers, first, 1, 500) == -1);
        expect(BoardLayout.step(offers, null, 1, 600) == -1);
        expect(BoardLayout.step(List.of(), null, 1, 400) == -1);
        expect(BoardLayout.step(offers, second, 0, 400) == -1);
        BoardLayout.Offer replacement = new BoardLayout.Offer(first.page(), 1, first.listing(), 2,
                first.ad(), 3, UUID.randomUUID(), "A", 500);
        expect(BoardLayout.step(List.of(replacement, second), first, 1, 400) == -1);
    }

    private static void positions() {
        BoardLayout slots = new BoardLayout();
        slots.start(360, 390, 1);
        BoardLayout.Box center = slots.place(180, 190, 170, 80, true);
        expect(center.covers(center.centerX(), center.centerY()));
        expect(!center.covers(180, 190));
        expect(slots.place(180, 190, 170, 80, true) == null);
        expect(slots.place(350, 25, 170, 80, true) == null);
        expect(slots.place(-1, 200, 170, 80, true) == null);
        expect(slots.place(20, 200, 170, 47, true) == null);
        BoardLayout.Box edge = slots.place(355, 370, 165, 80, true);
        expect(edge.right() <= 360 && !edge.overlaps(center));
        slots.start(320, 290, 1);
        expect(slots.place(140, 50, 180, 80, true) != null);
    }

    private static void scans() {
        expect(!ScanProcessing.offered(false, true));
        expect(!ScanProcessing.offered(true, "true"));
        expect(!ScanProcessing.offered(true, null));
        expect(ScanProcessing.offered(true, true));
        ScanProcessing.Choice legacy = new ScanProcessing.Choice(false);
        expect(!legacy.confirm(true));
        expect(!legacy.allowed(true, true));
        expect(legacy.confirm(false) && legacy.allowed(true, false));
        expect(!new String(legacy.prefix(), StandardCharsets.US_ASCII).contains("reconstruct"));
        ScanProcessing.Choice requested = new ScanProcessing.Choice(true);
        expect(requested.confirm(true));
        String first = new String(requested.prefix(), StandardCharsets.US_ASCII);
        expect(first.contains("\"reconstruct\":true,") && first.endsWith("\"frames\":["));
        expect(!requested.allowed(false, true) && !requested.allowed(true, false));
        expect(requested.allowed(true, true));
        expect(!requested.confirm(false) && requested.confirm(true));
        expect(first.equals(new String(requested.prefix(), StandardCharsets.US_ASCII)));
        expect(ScanProcessing.label(null, null).isEmpty());
        for (String stage : new String[]{"queued", "processing", "insufficient", "failed"}) {
            expect(!ScanProcessing.label(stage, null).isEmpty());
            expect(!ScanProcessing.label(stage, 400).contains("400"));
        }
        expect(ScanProcessing.label("ready", 32).contains("32"));
        expect(ScanProcessing.label("ready", 4096).contains("4096"));
        expect(!ScanProcessing.label("ready", 31).contains("31"));
        expect(!ScanProcessing.label("ready", 4097).contains("4097"));
        expect(!ScanProcessing.label("ready", null).contains("Έτοιμο"));
        expect(!ScanProcessing.label("unexpected", null).contains("unexpected"));
    }

    private static final long ORIGIN = 55_000_000_000L;
    private static final long EPOCH = 1_798_000_000_000L;

    private static long time(long ms) { return ORIGIN + ms * 1_000_000L; }

    private static Reading at(double east, double north, double accuracy, long ms) {
        return new Reading(34.7013 + north / 110940, 33.023 + east / 91620, accuracy, time(ms));
    }

    private static boolean expose(ScanLocation session, Reading fix, long captureMs) {
        long stamp = time(captureMs);
        return session.append(fix, stamp - 1, stamp, stamp, stamp, stamp + 1);
    }

    private static void rejects(Runnable attempt) {
        try { attempt.run(); throw new AssertionError(); }
        catch (IllegalStateException expected) { checked++; }
    }

    private static void spacingAdvice() {
        ScanLocation session = new ScanLocation(ORIGIN, EPOCH);
        Reading first = at(0, 0, 1, 100), second = at(18, 0, 1, 200);
        expect(session.spacing(first) == Spacing.FIRST);
        expect(expose(session, first, 100));
        expect(session.spacing(at(11.9, 0, 4, 200)) == Spacing.CLOSE);
        expect(session.spacing(at(12.1, 0, 4, 200)) == Spacing.SUITABLE);
        expect(expose(session, second, 200));
        // A poorer third reading also affects the required separation of the first pair.
        expect(session.spacing(at(36, 30, 8, 300)) == Spacing.CLOSE);
        expect(session.spacing(at(18, 2, 1, 300)) == Spacing.CLOSE);
        expect(session.spacing(at(1, 1, 1, 300)) == Spacing.CLOSE);
        expect(session.spacing(at(36, 3.8, 1, 300)) == Spacing.LINE);
        expect(session.spacing(at(36, -4.2, 1, 300)) == Spacing.SUITABLE);
        Reading straight = at(36, 0, 1, 300);
        expect(session.spacing(straight) == Spacing.LINE);
        expect(session.signal(straight, time(300)) == Signal.READY && expose(session, straight, 300));
        ScanLocation shortArc = new ScanLocation(ORIGIN, EPOCH);
        expect(expose(shortArc, at(0, 0, .1, 100), 100));
        Reading nearby = at(1.9, 0, .1, 200);
        expect(shortArc.spacing(nearby) == Spacing.CLOSE);
        expect(shortArc.signal(nearby, time(200)) == Signal.READY && expose(shortArc, nearby, 200));
        ScanLocation narrow = new ScanLocation(ORIGIN, EPOCH);
        expect(expose(narrow, at(0, 0, .1, 100), 100));
        expect(expose(narrow, at(10, 0, .1, 200), 200));
        expect(narrow.spacing(at(5, .74, .1, 300)) == Spacing.LINE);
        expect(narrow.spacing(at(5, .76, .1, 300)) == Spacing.SUITABLE);
    }

    private static void locations() {
        expect(detailDuration(true, 5_000, 30_000, 86_400_000) == 25_000);
        expect(detailDuration(true, 5_000, 30_000, 5_100) == 100);
        expect(detailDuration(false, 5_000, 30_000, 5_100) == 0);
        expect(detailDuration(true, 30_000, 30_000, 86_400_000) == 0);
        expect(detailDuration(true, 6_000, 30_000, 5_100) == 0);
        expect(tile(0, "queued", true).endsWith("1/784"));
        expect(tile(783, "ready", true).contains("Εκτίμηση θέσης 3D"));
        expect(tile(783, "ready", false).contains("Σχετικό 3D μόνο"));
        expect(tile(783, "ready", null).endsWith("784/784"));
        for (Object bad : new Object[]{null, -1, 784, "3", 3.1}) expect(tile(bad, "ready", true).isEmpty());

        ScanLocation session = new ScanLocation(ORIGIN, EPOCH);
        Reading first = at(0, 0, 10, 500);
        expect(!first.toString().contains("34.7013"));
        expect(session.clockValid(time(2_000), EPOCH + 2_000));
        expect(!session.clockValid(time(2_000), EPOCH + 6_000));
        expect(!session.clockValid(time(-1), EPOCH - 1));
        expect(session.signal(first, time(3_500)) == Signal.READY);
        expect(session.signal(first, time(3_500) + 1) == Signal.WAIT);
        expect(session.signal(first, time(500) - 1) == Signal.WAIT);
        expect(session.signal(at(0, 0, 1, -1), time(500)) == Signal.WAIT);
        for (double bad : new double[]{0, -1, Double.NaN, Double.POSITIVE_INFINITY, 10.001})
            expect(session.signal(at(0, 0, bad, 500), time(500)) == Signal.INACCURATE);
        for (double bad : new double[]{-691, 691, Double.NaN, Double.POSITIVE_INFINITY}) {
            expect(session.signal(at(bad, 0, 10, 500), time(500)) == Signal.OUTSIDE);
            expect(session.signal(at(0, bad, 10, 500), time(500)) == Signal.OUTSIDE);
        }
        expect(session.signal(at(-689, 689, 10, 500), time(500)) == Signal.READY);

        long sensor = time(2_000);
        expect(!session.append(first, sensor + 1, sensor, sensor, sensor, sensor + 20));
        expect(!session.append(first, sensor - 1, sensor, sensor + 1, sensor, sensor + 20));
        expect(!session.append(first, sensor - 1, sensor, sensor, sensor + 1, sensor + 20));
        expect(!session.append(first, sensor - 1, sensor, sensor, sensor, sensor - 1));
        expect(!expose(session, first, 3_501));
        expect(!expose(session, first, 499));
        expect(session.count() == 0);
        // JPEG arrives later. Wire time remains the sensor exposure, never the callback.
        expect(session.append(first, sensor - 1, sensor, sensor, sensor, time(7_000)));
        expect(!expose(session, first, 2_100));
        expect(!expose(session, at(10, 5, 2, 1_900), 2_000));
        expect(!expose(session, at(98, 50, 2, 3_000), 3_000));
        expect(expose(session, at(40, 0, 5, 3_000), 3_000));
        expect(!expose(session, at(-62, 0, 2, 4_000), 4_200)); // too far from second
        expect(!expose(session, at(102, 0, 2, 4_000), 4_200)); // too far from first
        expect(!expose(session, at(50, 0, 2, 182_000), 182_001));
        expect(!session.fresh(time(4_000)));
        rejects(() -> session.fields(time(4_000)));
        expect(expose(session, at(50, 0, 2, 181_990), 182_000));
        expect(!expose(session, at(60, 0, 2, 182_000), 182_001));
        expect(session.count() == 3 && session.accuracy(0) == 10);
        expect(session.fresh(time(600_500)));
        expect(!session.fresh(time(600_500) + 1));
        expect(!session.fresh(time(181_999)));

        ScanProcessing.Choice choice = new ScanProcessing.Choice(true, session);
        expect(!choice.confirm(false));
        rejects(() -> choice.prefix(time(200_000)));
        expect(choice.confirm(true));
        String wire = new String(choice.prefix(time(200_000)), StandardCharsets.US_ASCII);
        expect(wire.contains("\"reconstruct\":true,\"location_consent\":true,\"fixes\":["));
        expect(wire.contains("\"latitude\":34.7013,\"longitude\":33.023,\"accuracy_m\":10.0"));
        expect(wire.contains("\"observed_ms\":" + (EPOCH + 500) + ",\"captured_ms\":" + (EPOCH + 2000)));
        expect(wire.indexOf(String.valueOf(EPOCH + 2_000)) < wire.indexOf(String.valueOf(EPOCH + 3_000)));
        expect(wire.endsWith("\"captured_ms\":" + (EPOCH + 182_000) + "}],\"frames\":["));
        expect(wire.equals(new String(choice.prefix(time(300_000)), StandardCharsets.US_ASCII)));
        rejects(() -> choice.prefix(time(600_501)));
        ScanProcessing.Choice gallery = new ScanProcessing.Choice(true);
        expect(gallery.confirm(false));
        expect(!choice.confirm(false));
        rejects(choice::prefix);
        expect(!new String(gallery.prefix(), StandardCharsets.US_ASCII).contains("location"));
        ScanProcessing.Choice unlocated = new ScanProcessing.Choice(true);
        expect(unlocated.confirm(true));
        String legacy = new String(unlocated.prefix(), StandardCharsets.US_ASCII);
        expect(!legacy.contains("location") && !legacy.contains("fixes") && legacy.contains("\"reconstruct\":true"));
        session.clear();
        expect(session.count() == 0 && !session.fresh(time(300_000)));
        expect(!expose(session, first, 2_000));
        rejects(() -> choice.prefix(time(300_000)));
    }

    public static void main(String[] args) {
        offers();
        cycling();
        positions();
        scans();
        spacingAdvice();
        locations();
        System.out.println("Passed " + checked + " board, consent, exposure, location, retry and private status checks.");
    }
}
