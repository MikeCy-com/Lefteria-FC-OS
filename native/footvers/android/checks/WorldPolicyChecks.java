package cy.lefteria.footvers;

import java.nio.charset.StandardCharsets;
import java.util.UUID;
import java.util.List;

/** Pure decision checks. No mobile services, private media or billing required. */
public final class WorldPolicyChecks {
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError();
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

    public static void main(String[] args) {
        offers();
        cycling();
        positions();
        scans();
        System.out.println("Board validity, decluttering, consent, retry and private status checks passed");
    }
}
