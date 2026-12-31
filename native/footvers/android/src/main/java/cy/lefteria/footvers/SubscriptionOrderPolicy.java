package cy.lefteria.footvers;

import java.io.IOException;
import java.time.Instant;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Objects;
import java.util.UUID;

import static cy.lefteria.footvers.SubscriptionPlanPolicy.Plan;

/** Historical quotes are independent of today's catalogue and never confer access. */
final class SubscriptionOrderPolicy {
    static final int LIMIT = 20;
    private static final long THREE_DAYS = 3 * 86_400L;

    static final class Order {
        final String id, method, status;
        final Plan terms;
        final Instant created, expires, paidUntil;
        final boolean unread;

        Order(Object key, Plan quote, Object payment, Object state, Object start, Object end,
              Object paid, Object notice) throws IOException {
            if (!(key instanceof String uuid) || uuid.length() != 36 || quote == null ||
                    !(payment instanceof String type) || !("bank_transfer".equals(type) || "card".equals(type)) ||
                    !(state instanceof String value) || !(notice instanceof Boolean flag)) throw new IOException();
            try {
                UUID parsed = UUID.fromString(uuid);
                if (!parsed.toString().equals(uuid) || parsed.equals(new UUID(0, 0))) throw new IOException();
            } catch (IllegalArgumentException invalid) { throw new IOException(); }
            id = uuid;
            terms = quote;
            method = type;
            status = value;
            created = utc(start);
            expires = utc(end);
            paidUntil = paid == null ? null : utc(paid);
            unread = flag;
            boolean settled = switch (value) {
                case "pending", "cancelled", "expired" -> false;
                case "verifying", "active", "expiring", "ended", "reversed" -> true;
                default -> throw new IOException();
            };
            if (!created.plusSeconds(86_400).equals(expires) || settled != (paidUntil != null)
                    || settled && !paidUntil.isAfter(created)) throw new IOException();
        }

        private static Instant utc(Object input) throws IOException {
            if (!(input instanceof String raw) || raw.length() < 20 || raw.length() > 35
                    || !(raw.endsWith("Z") || raw.endsWith("+00:00"))) throw new IOException();
            try { return java.time.OffsetDateTime.parse(raw).toInstant(); }
            catch (DateTimeParseException invalid) { throw new IOException(); }
        }

        boolean current() {
            return switch (status) {
                case "pending", "verifying", "active", "expiring" -> true;
                default -> false;
            };
        }

        // Refetch at the next state transition. No local expiry guesses or local access grants.
        Instant transition() {
            return switch (status) {
                case "pending" -> expires;
                case "active" -> paidUntil.minusSeconds(THREE_DAYS);
                case "verifying", "expiring" -> paidUntil;
                default -> null;
            };
        }

        void validate(Instant now) throws IOException {
            Instant edge = transition();
            if (created.isAfter(now) || edge != null && !edge.isAfter(now)
                    || "expired".equals(status) && expires.isAfter(now)
                    || "ended".equals(status) && paidUntil.isAfter(now)
                    || "expiring".equals(status) && paidUntil.minusSeconds(THREE_DAYS).isAfter(now))
                throw new IOException();
        }
    }

    final boolean canRequest, transfer, card;
    final int unread;
    final List<Order> orders;
    final Instant transition;

    SubscriptionOrderPolicy(Object allowed, Object bank, Object cards, Object unreadCount, List<Order> rows, Instant now)
            throws IOException {
        if (!(allowed instanceof Boolean enabled) || !(bank instanceof Boolean wire)
                || !(cards instanceof Boolean credit) || !(unreadCount instanceof Integer count)
                || rows == null || rows.size() > LIMIT || now == null) throw new IOException();
        HashSet<String> seen = new HashSet<>();
        int notices = 0, current = 0;
        Instant next = null;
        for (Order row : rows) {
            if (row == null || !seen.add(row.id)) throw new IOException();
            row.validate(now);
            if (row.unread) notices++;
            if (row.current()) current++;
            Instant transition = row.transition();
            if (transition != null && (next == null || transition.isBefore(next))) next = transition;
        }
        if (notices != count || current > 1 || enabled && (current != 0 || !wire && !credit)) throw new IOException();
        canRequest = enabled;
        transfer = wire;
        card = credit;
        unread = notices;
        orders = Collections.unmodifiableList(new ArrayList<>(rows));
        transition = next;
    }

    enum HistoryFilter {
        UNREAD("Αδιάβαστες ενημερώσεις"), ALL("Όλο το ιστορικό"), REVERSED("Ανακλήσεις πληρωμών"),
        CANCELLED("Ακυρωμένα αιτήματα"), FINISHED("Λήξεις");
        final String label;
        HistoryFilter(String label) { this.label=label; }
    }

    Order currentOrder() {
        for (Order row:orders) if (row.current()) return row;
        return null;
    }

    // Only completed orders participate in the filter. Keep pending actions reachable.
    List<Order> history(HistoryFilter filter) {
        List<Order> result=new ArrayList<>();
        for (Order row:orders) {
            if (row.current()) continue;
            boolean include=switch (filter) {
                case UNREAD -> row.unread;
                case ALL -> true;
                case REVERSED -> row.status.equals("reversed");
                case CANCELLED -> row.status.equals("cancelled");
                case FINISHED -> row.status.equals("ended") || row.status.equals("expired");
            };
            if (include) result.add(row);
        }
        return result;
    }

    static final class Change {
        final String action, id, method, status;
        final Plan terms;
        final Order previous;

        private Change(String action, String id, Plan terms, String method, Order previous) {
            this.action = action;
            this.id = id;
            this.terms = terms;
            this.method = method;
            this.previous = previous;
            status = previous == null ? "new" : previous.status;
        }

        boolean confirms(SubscriptionOrderPolicy receipt) {
            if (receipt == null) return false;
            for (Order row : receipt.orders) {
                if (!id.equals(row.id) || !terms.sameTerms(row.terms) || !method.equals(row.method)) continue;
                if (previous == null) return "pending".equals(row.status);
                if (!row.created.equals(previous.created) || !row.expires.equals(previous.expires)
                        || !Objects.equals(row.paidUntil, previous.paidUntil)) return false;
                return "read".equals(action) ? status.equals(row.status) && !row.unread : "cancelled".equals(row.status);
            }
            return false;
        }
    }

    boolean allows(Change change, SubscriptionPlanPolicy catalog) {
        if (change == null) return false;
        Order row = change.previous;
        if (row != null) return orders.contains(row) && ("read".equals(change.action) ? row.unread
                : "cancel".equals(change.action) && "pending".equals(row.status));
        return canRequest && catalog != null && catalog.plans.contains(change.terms)
                && ("card".equals(change.method) && card || "bank_transfer".equals(change.method) && transfer);
    }

    Change request(SubscriptionPlanPolicy catalog, Plan plan, String method) {
        Change change = new Change("request", UUID.randomUUID().toString(), plan, method, null);
        return allows(change, catalog) ? change : null;
    }

    Change update(Order row, String action) {
        Change change = new Change(action, row.id, row.terms, row.method, row);
        return allows(change, null) ? change : null;
    }
}
