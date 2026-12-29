package cy.lefteria.footvers;

import java.io.IOException;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.SubscriptionPlanPolicy.Plan;

public final class SubscriptionPlanChecks {
    static final String A = "f027b929-5a3b-4fcc-96fa-68a5ba29b43d";
    static final String B = "20c4c853-9f4f-4bef-9c6c-17691b392620";
    private static int checked;
    private interface Read { void run() throws IOException; }
    private static void rejects(Read read) {
        try { read.run(); throw new AssertionError("Rejected value accepted at " + checked); }
        catch (IOException expected) { checked++; }
    }
    private static void expect(boolean accepted) {
        if (!accepted) throw new AssertionError("Check " + checked);
        checked++;
    }
    private static Plan plan(String id, int rev, int cents, boolean interested) throws IOException {
        return new Plan(id, rev, "Πλάνο FC +", 30, cents, interested);
    }
    public static void main(String[] args) throws IOException {
        Plan first = plan(A, 2, 1499, false), opted = plan(A, 2, 1499, true);
        Plan other = plan(B, 3, 1999, true);
        SubscriptionPlanPolicy open = new SubscriptionPlanPolicy(true, List.of(first, other));
        SubscriptionPlanPolicy both = new SubscriptionPlanPolicy(true, List.of(opted, other));
        SubscriptionPlanPolicy closed = new SubscriptionPlanPolicy(false, List.of(first, other));
        expect(open.allows(first) && open.allows(other));
        expect(!closed.allows(first) && closed.allows(other));
        expect(!open.allows(plan(A, 2, 1499, false))); // Detached row
        expect(open.confirms(first, both) && open.confirms(first, both)); // Repeat receipt
        expect(!open.confirms(first, open) && !open.confirms(first, null));
        expect(!open.confirms(first, new SubscriptionPlanPolicy(true, List.of(other))));
        expect(!open.confirms(first, new SubscriptionPlanPolicy(true, List.of(plan(A, 3, 1499, true)))));
        expect(!open.confirms(first, new SubscriptionPlanPolicy(true, List.of(plan(A, 2, 1599, true)))));
        expect(!open.confirms(first, new SubscriptionPlanPolicy(true, List.of(new Plan(A, 2, "Νέο", 30, 1499, true)))));
        expect(!open.confirms(first, new SubscriptionPlanPolicy(true, List.of(new Plan(A, 2, first.name, 31, 1499, true)))));
        expect(closed.confirms(other, new SubscriptionPlanPolicy(false, List.of(first, plan(B, 3, 1999, false)))));
        expect(!closed.confirms(first, both));
        expect(first.price().contains("€") && first.duration().equals("30 ημέρες"));
        expect(new Plan(A, 2, "ΜΑΤΣ-Α", 1, 1, false).duration().equals("1 ημέρα"));
        expect(new Plan(A, 2, "ΰΐ ΊΆ", 366, 1_000_000, true).interested);
        rejects(() -> new SubscriptionPlanPolicy("true", List.of()));
        rejects(() -> new SubscriptionPlanPolicy(true, List.of(first, opted)));
        rejects(() -> new SubscriptionPlanPolicy(true, List.of(other, first)));
        rejects(() -> new SubscriptionPlanPolicy(true, List.of(first, new Plan(B, 2, "FC", 29, 3000, false))));
        ArrayList<Plan> many = new ArrayList<>();
        for (int i = 0; i < 25; i++) many.add(plan(UUID.randomUUID().toString(), 2, 500, false));
        expect(new SubscriptionPlanPolicy(true, many).plans.size() == 25);
        many.add(other);
        rejects(() -> new SubscriptionPlanPolicy(true, many));
        for (String name : new String[]{"", "A", "A  B", " A", "FC ", "ABC\n", "GH#", "123", "+-", "Δοκ€",
                "Α\u0301λφα", "A\u202eB", "a".repeat(49), "сlub", "Α\u03a2"}) {
            rejects(() -> new Plan(A, 2, name, 30, 999, false));
        }
        for (String id : new String[]{"not-uuid", A.toUpperCase(java.util.Locale.ROOT), new UUID(0, 0).toString()})
            rejects(() -> plan(id, 2, 1000, false));
        rejects(() -> new Plan(A, 1, "FC", 30, 999, false));
        rejects(() -> new Plan(A, "2", "FC", 30, 999, false));
        rejects(() -> new Plan(A, 2, "FC", 30, 999.5, false));
        rejects(() -> new Plan(A, 2, "FC", 30, 999, 1));
        for (int days : new int[]{0, 367}) rejects(() -> new Plan(A, 2, "FC", days, 999, false));
        for (int cents : new int[]{0, 1_000_001}) rejects(() -> plan(A, 2, cents, false));
        expect(SubscriptionPlanPolicy.fresh(100, 50_000, 25_099));
        expect(!SubscriptionPlanPolicy.fresh(100, 50_000, 25_100));
        expect(!SubscriptionPlanPolicy.fresh(100, 200, 200));
        expect(!SubscriptionPlanPolicy.fresh(100, 200, 99));
        System.out.println("FootVers · " + checked + " subscription plan checks passed");
    }
}
