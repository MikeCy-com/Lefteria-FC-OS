package cy.lefteria.footvers;

import java.io.IOException;
import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.SubscriptionOrderPolicy.Order;
import static cy.lefteria.footvers.SubscriptionOrderPolicy.HistoryFilter;
import static cy.lefteria.footvers.SubscriptionPlanPolicy.Plan;

public final class SubscriptionOrderChecks {
    private static final String P = "3a7d6ae4-0640-4e31-b492-73aac71a9da0";
    private static final String K = "30fa443b-6105-464d-b019-44db8227659b";
    private static final Instant NOW = Instant.parse("2026-12-29T12:00:00Z");
    private static final String START = "2026-12-29T11:00:00.123456Z", END = "2026-12-30T11:00:00.123456+00:00";
    private static final String TERM = "2027-01-28T11:10:00Z";
    private static int checked;
    private interface Read { void run() throws IOException; }
    private static void rejects(Read read) {
        try { read.run(); throw new AssertionError("Invalid input accepted at " + checked); }
        catch (IOException expected) { checked++; }
    }
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError("Check " + checked);
        checked++;
    }
    private static Plan plan(int revision, int cents) throws IOException {
        return new Plan(P, revision, "Ακαδημία FC", 30, cents, false);
    }
    private static Order row(String key, String status, String until, boolean unread) throws IOException {
        return new Order(key, plan(2, 1999), "card", status, START, END, until, unread);
    }
    private static SubscriptionOrderPolicy history(Order row, Instant now) throws IOException {
        return new SubscriptionOrderPolicy(false, false, false, row.unread ? 1 : 0, List.of(row), now);
    }

    public static void main(String[] args) throws IOException {
        Plan terms = plan(2, 1999);
        var catalog = new SubscriptionPlanPolicy(false, List.of(terms));
        var empty = new SubscriptionOrderPolicy(true, false, true, 0, List.of(), NOW);
        var request = empty.request(catalog, terms, "card");
        check(request != null && request.status.equals("new") && request.previous == null);
        check(!request.id.equals(empty.request(catalog, terms, "card").id));
        check(empty.request(catalog, terms, "bank_transfer") == null);
        check(empty.request(catalog, terms, "cash") == null);
        check(empty.request(catalog, plan(3, 1999), "card") == null);
        check(empty.request(catalog, plan(2, 1998), "card") == null);
        check(!empty.allows(request, null));
        check(!request.confirms(empty));
        Order pending = row(request.id, "pending", null, true);
        var booked = history(pending, NOW);
        Order earlier = row(K,"reversed",TERM,false);
        var mixed = new SubscriptionOrderPolicy(false,false,false,1,List.of(earlier,pending),NOW);
        check(mixed.currentOrder()==pending && mixed.history(HistoryFilter.ALL).equals(List.of(earlier)));
        check(mixed.history(HistoryFilter.REVERSED).equals(List.of(earlier)) && mixed.history(HistoryFilter.UNREAD).isEmpty());
        check(mixed.history(HistoryFilter.FINISHED).isEmpty() && mixed.history(HistoryFilter.CANCELLED).isEmpty());
        check(mixed.unread==1 && mixed.allows(mixed.update(pending,"cancel"),null));
        var cancelled = history(row(K,"cancelled",null,true),NOW);
        check(cancelled.currentOrder()==null && cancelled.history(HistoryFilter.UNREAD).equals(cancelled.history(HistoryFilter.CANCELLED)));
        check(cancelled.history(HistoryFilter.ALL).size()==1 && cancelled.history(HistoryFilter.REVERSED).isEmpty());
        for (String status:List.of("active","verifying","expiring")) {
            String until=status.equals("expiring") ? "2026-12-30T12:00:00Z" : TERM;
            var inbox=history(row(K,status,until,false),NOW);
            check(inbox.currentOrder().id.equals(K) && inbox.history(HistoryFilter.ALL).isEmpty());
        }
        check(booked.transition.equals(Instant.parse(END)) && booked.unread == 1 && request.confirms(booked));
        check(!booked.allows(request, catalog));
        check(booked.update(pending, "request") == null && booked.update(pending, "wrong") == null);
        check(!request.confirms(history(row(K, "pending", null, true), NOW)));
        for (Order other : List.of(
                new Order(request.id, plan(2, 2000), "card", "pending", START, END, null, true),
                new Order(request.id, plan(3, 1999), "card", "pending", START, END, null, true),
                new Order(request.id, terms, "bank_transfer", "pending", START, END, null, true),
                row(request.id, "cancelled", null, true))) check(!request.confirms(history(other, NOW)));
        // Pause or disabled methods must not remove read/cancel for an old quote.
        var cancel = booked.update(pending, "cancel");
        var read = booked.update(pending, "read");
        check(booked.allows(cancel, null) && booked.allows(read, null));
        check(!cancel.confirms(booked) && !read.confirms(booked));
        Order closed = row(request.id, "cancelled", null, false);
        var receipt = history(closed, NOW);
        check(cancel.confirms(receipt) && !read.confirms(receipt));
        check(!receipt.allows(cancel, null) && receipt.update(closed, "cancel") == null);
        check(receipt.update(closed, "read") == null && receipt.update(pending, "read") == null);
        check(read.confirms(history(row(request.id, "pending", null, false), NOW)));
        check(!read.confirms(history(new Order(request.id, terms, "card", "pending",
                "2026-12-29T11:01:00Z", "2026-12-30T11:01:00Z", null, false), NOW)));
        Order active = row(K, "active", TERM, true);
        var paid = history(active, NOW);
        Instant boundary = Instant.parse(TERM).minusSeconds(3 * 86_400L);
        check(paid.transition.equals(boundary) && paid.update(active, "cancel") == null);
        check(!paid.update(active, "read").confirms(history(row(K, "reversed", TERM, false), NOW)));
        check(history(row(K, "verifying", TERM, false), NOW).transition.equals(Instant.parse(TERM)));
        check(history(row(K, "expiring", TERM, true), boundary).transition.equals(Instant.parse(TERM)));
        check(history(row(K, "ended", TERM, true), Instant.parse(TERM)).transition == null);
        check(history(row(K, "reversed", TERM, true), Instant.parse(TERM)).transition == null);
        check(history(row(K, "expired", null, true), Instant.parse(END)).transition == null);
        rejects(() -> history(pending, Instant.parse(END)));
        rejects(() -> history(active, boundary));
        rejects(() -> history(row(K, "verifying", TERM, false), Instant.parse(TERM)));
        rejects(() -> history(row(K, "expired", null, false), NOW));
        rejects(() -> history(row(K, "expiring", TERM, true), NOW));
        rejects(() -> history(row(K, "ended", TERM, true), NOW));
        rejects(() -> row(K, "paid", TERM, true));
        rejects(() -> row(K, "active", null, false));
        rejects(() -> row(K, "pending", TERM, true));
        rejects(() -> row("bad-id", "pending", null, false));
        rejects(() -> new Order(K, terms, "cash", "pending", START, END, null, true));
        rejects(() -> new Order(K, terms, "card", "pending", START, END, null, 1));
        rejects(() -> new Order(K, terms, "card", "pending", START, TERM, null, true));
        rejects(() -> new Order(K, terms, "card", "pending", START, "2026-12-30T13:00:00.123456+02:00", null, true));
        rejects(() -> new SubscriptionOrderPolicy(true, false, false, 0, List.of(), NOW));
        rejects(() -> new SubscriptionOrderPolicy(true, true, false, 1, List.of(pending), NOW));
        rejects(() -> new SubscriptionOrderPolicy(false, true, false, 0, List.of(pending), NOW));
        rejects(() -> new SubscriptionOrderPolicy(false, true, false, 2, List.of(pending, active), NOW));
        rejects(() -> new SubscriptionOrderPolicy(false, true, false, 0, List.of(closed, closed), NOW));
        ArrayList<Order> rows = new ArrayList<>();
        for (int i = 0; i < 21; i++) rows.add(row(UUID.randomUUID().toString(), "cancelled", null, false));
        rejects(() -> new SubscriptionOrderPolicy(false, true, false, 0, rows, NOW));
        System.out.println("Subscription order checks passed: " + checked);
    }
}
