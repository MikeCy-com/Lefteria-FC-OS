package cy.lefteria.footvers;

import android.os.SystemClock;
import android.widget.Button;
import android.widget.LinearLayout;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.time.Instant;
import java.util.ArrayList;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.SubscriptionOrderPolicy.Change;
import static cy.lefteria.footvers.SubscriptionOrderPolicy.Order;
import static cy.lefteria.footvers.SubscriptionOrderPolicy.HistoryFilter;
import static cy.lefteria.footvers.SubscriptionPlanPolicy.Plan;

/** Authenticated, local to the current fan screen. Never a system or push notification. */
final class SubscriptionOrders {
    private static final String LINK = "Συνδρομές και ειδοποιήσεις";
    private static final int MINT = 0xff6ff4c4;

    static final class Inbox {
        final SubscriptionOrderPolicy history;
        final long until;
        Inbox(SubscriptionOrderPolicy history, WorldCatalog.Clock clock) {
            this.history = history;
            until = history.transition == null ? clock.snapshotEnd()
                    : Math.min(clock.snapshotEnd(), clock.deadline(history.transition));
        }
    }

    static Inbox fetch(String token, Change change) throws Exception {
        WorldCatalog.Clock clock = new WorldCatalog.Clock();
        JSONObject body = ClubApi.subscriptionOrders(change, token, clock);
        clock.validate();
        JSONArray rows = body.getJSONArray("orders");
        if (rows.length() > SubscriptionOrderPolicy.LIMIT) throw new IOException();
        ArrayList<Order> parsed = new ArrayList<>();
        for (int i = 0; i < rows.length(); i++) {
            JSONObject row = rows.getJSONObject(i);
            Plan terms = new Plan(row.get("plan_id"), row.get("revision"), row.get("name"),
                    row.get("duration_days"), row.get("amount_cents"), false);
            parsed.add(new Order(row.get("order_id"), terms, row.get("method"), row.get("status"),
                    row.get("created_at"), row.get("expires_at"), row.isNull("paid_until") ? null : row.get("paid_until"),
                    row.get("unread")));
        }
        SubscriptionOrderPolicy history = new SubscriptionOrderPolicy(body.get("can_request"),
                body.get("bank_transfer"), body.get("card"), body.get("unread_count"), parsed, clock.current());
        if (change != null && !change.confirms(history)) throw new ClubApi.Changed();
        return new Inbox(history, clock);
    }

    // Only the count remains on the owner's card. Do not block card controls
    // or convey "no unread" when the separate lookup was unavailable.
    static void ownerLink(CommunityActivity page) {
        Button link = page.action(LINK, () -> new SubscriptionPlans(page).open());
        page.fields.addView(link);
        AtomicBoolean attached = new AtomicBoolean(true);
        link.addOnAttachStateChangeListener(new android.view.View.OnAttachStateChangeListener() {
            @Override public void onViewAttachedToWindow(android.view.View view) {}
            @Override public void onViewDetachedFromWindow(android.view.View view) { attached.set(false); }
        });
        link.post(() -> updateBadge(page, link, attached));
    }

    private static void updateBadge(CommunityActivity page, Button link, AtomicBoolean attached) {
        if (!attached.get() || !link.isAttachedToWindow() || page.isFinishing() || page.isDestroyed()) return;
        link.setText(LINK);
        page.queue.execute(() -> {
            if (!attached.get() || !page.sameAccount()) return;
            try {
                Inbox inbox = fetch(page.token, null);
                int count = inbox.history.unread;
                long end = inbox.until;
                page.runOnUiThread(() -> badge(page, link, attached, count, end));
            } catch (ClubApi.SessionExpired expired) {
                page.runOnUiThread(() -> {
                    if (attached.get() && link.isAttachedToWindow() && page.sameAccount()) page.failed(expired);
                });
            } catch (Exception unavailable) {
                // Navigation and a manual refresh stay available.
            }
        });
    }

    private static void badge(CommunityActivity page, Button link, AtomicBoolean attached, int count, long end) {
        if (!attached.get() || !link.isAttachedToWindow() || page.isFinishing() || page.isDestroyed()) return;
        if (!page.sameAccount()) { link.setText(LINK); page.finish(); return; }
        long left = end - SystemClock.elapsedRealtime();
        if (left <= 0) { updateBadge(page, link, attached); return; }
        if (count > 0) link.setText(LINK + " · Αδιάβαστες: " + count);
        page.timer.postDelayed(() -> badge(page, link, attached, count, end), Math.min(1_000L, left));
    }

    private final CommunityActivity page;
    private final ProfilePages screen;
    private final SubscriptionOrderPolicy history;
    private final BooleanSupplier fresh;
    private final Consumer<Change> send;
    private final Consumer<Runnable> review;
    private final Runnable refresh;

    SubscriptionOrders(CommunityActivity page, ProfilePages screen, Inbox inbox, BooleanSupplier fresh,
                       Consumer<Change> send, Consumer<Runnable> review, Runnable refresh) {
        this.page = page;
        this.screen = screen;
        history = inbox == null ? null : inbox.history;
        this.fresh = fresh;
        this.send = send;
        this.review = review;
        this.refresh = refresh;
    }

    private static String method(String key) { return "card".equals(key) ? "Κάρτα" : "Τραπεζική μεταφορά"; }

    private static String title(Order row) {
        return switch (row.status) {
            case "pending" -> "Αίτημα σε αναμονή";
            case "cancelled" -> "Το αίτημα ακυρώθηκε";
            case "expired" -> "Το αίτημα έληξε";
            case "verifying" -> "Η πληρωμή ελέγχεται";
            case "active" -> "Η πληρωμή επιβεβαιώθηκε";
            case "expiring" -> "Η συνδρομή λήγει σύντομα";
            case "ended" -> "Η συνδρομή έληξε";
            default -> "Η πληρωμή ανακλήθηκε";
        };
    }

    private static String details(Order row) {
        Instant date = row.paidUntil == null ? row.expires : row.paidUntil;
        String end = ProfilePages.UNTIL.format(date);
        return switch (row.status) {
            case "pending" -> "Ισχύει έως " + end + ". Μπορείς να το ακυρώσεις όσο εκκρεμεί. Η εφαρμογή δεν σε χρεώνει.";
            case "expired" -> "Έληξε στις " + end + " χωρίς ενεργοποίηση.";
            case "cancelled" -> "Δεν θα ενεργοποιηθεί συνδρομή από αυτό το αίτημα.";
            case "verifying" -> "Η πληρωμή καταγράφηκε. Ο έλεγχος πρόσβασης εκκρεμεί.";
            case "active", "expiring" -> "Λήξη περιόδου: " + end + ". Δεν υπάρχει αυτόματη ανανέωση.";
            case "ended" -> "Η πληρωμένη περίοδος έληξε στις " + end + ".";
            default -> "Η συγκεκριμένη πληρωμή δεν καλύπτει πλέον τη συνδρομή σου.";
        };
    }

    private Button guarded(LinearLayout host, String label, Runnable action) {
        Button button = page.action(label, () -> {
            if (!host.isAttachedToWindow() || page.profileView != screen) return;
            if (!fresh.getAsBoolean()) { refresh.run(); return; }
            action.run();
        });
        button.setFilterTouchesWhenObscured(true);
        host.addView(button);
        return button;
    }

    void show() {
        screen.heading(page.fields, "Ειδοποιήσεις και αιτήματα", WHITE);
        if (history == null) {
            page.paragraph("Δεν φορτώθηκαν οι ειδοποιήσεις σου. Ανανέωσε για να ελέγξεις τα αιτήματά σου.");
        } else {
            page.fields.addView(page.label(history.unread > 0 ? "Αδιάβαστες: " + history.unread
                    : "Δεν έχεις νέες ειδοποιήσεις.", 17, GOLD));
            Order current = history.currentOrder();
            if (current != null) {
                screen.heading(page.fields, "Τρέχον αίτημα ή συνδρομή", WHITE);
                entry(page.fields, current);
            }
            int older = history.history(HistoryFilter.ALL).size();
            if (older > 0) {
                screen.heading(page.fields, "Παλαιότερα αιτήματα (" + older + ")", WHITE);
                LinearLayout archive = page.column();
                archive.setPadding(0, 0, 0, 0);
                page.fields.addView(archive);
                showHistory(archive, HistoryFilter.UNREAD);
            } else if (current == null) {
                page.paragraph("Δεν έχεις υποβάλει ακόμη αίτημα.");
            }
            page.fields.addView(page.label("Τα 20 πιο πρόσφατα αιτήματα. Οι ώρες είναι Κύπρου.", 14, WHITE));
        }
        page.button("Ανανέωση ειδοποιήσεων", refresh);
    }

    private void showHistory(LinearLayout host, HistoryFilter selected) {
        host.removeAllViews();
        var rows = history.history(selected);
        LinearLayout choices = page.column();
        choices.setPadding(0, 0, 0, 0);
        choices.setVisibility(android.view.View.GONE);
        String label = selected.label + " (" + rows.size() + ")";
        Button filter = guarded(host, label, () -> choices.setVisibility(
                choices.getVisibility() == android.view.View.VISIBLE ? android.view.View.GONE : android.view.View.VISIBLE));
        filter.setContentDescription("Φίλτρο ιστορικού · " + label);
        host.addView(choices);
        for (HistoryFilter option : HistoryFilter.values()) {
            if (option == selected) continue;
            int count = history.history(option).size();
            if (count > 0 || option == HistoryFilter.UNREAD)
                guarded(choices, option.label + " (" + count + ")", () -> showHistory(host, option));
        }
        if (rows.isEmpty()) host.addView(page.label("Δεν υπάρχουν αδιάβαστες ενημερώσεις στο ιστορικό.", 15, WHITE));
        for (Order row : rows) entry(host, row);
    }

    private void entry(LinearLayout parent, Order row) {
        LinearLayout card = screen.panel(parent, row.unread ? GOLD : MINT);
        if (row.unread) card.addView(page.label("Νέα ειδοποίηση", 15, GOLD));
        screen.heading(card, title(row), WHITE);
        card.addView(page.label(row.terms.name, 18, MINT));
        card.addView(page.label(row.terms.price() + " · " + row.terms.duration() + " · " + method(row.method), 16, WHITE));
        card.addView(page.label(details(row), 16, WHITE));
        card.addView(page.label("Αίτημα στις " + ProfilePages.UNTIL.format(row.created), 14, WHITE));
        if (row.unread) {
            guarded(card, "Σήμανση ως διαβασμένη", () -> send.accept(history.update(row, "read")))
                    .setContentDescription("Σήμανση ως διαβασμένη · " + row.terms.name + " · " + title(row));
        }
        if ("pending".equals(row.status)) {
            LinearLayout actions = page.column();
            actions.setPadding(0, 0, 0, 0);
            card.addView(actions);
            cancel(row, actions);
        }
    }

    private void cancel(Order row, LinearLayout host) {
        host.removeAllViews();
        guarded(host, "Ακύρωση αιτήματος", () -> {
            Runnable restore = () -> cancel(row, host);
            review.accept(restore);
            host.removeAllViews();
            host.addView(page.label("Να ακυρώσεις το αίτημα για το πλάνο «" + row.terms.name + "»;", 16, WHITE));
            guarded(host, "Επιβεβαίωση ακύρωσης", () -> send.accept(history.update(row, "cancel")));
            guarded(host, "Διατήρηση αιτήματος", restore);
        });
    }

    void request(SubscriptionPlanPolicy catalog, Plan row, LinearLayout host, Runnable restore) {
        if (history == null || !history.canRequest) return;
        guarded(host, "Αίτημα συνδρομής", () -> {
            review.accept(restore);
            host.removeAllViews();
            host.addView(page.label("Επίλεξε τρόπο πληρωμής για το αίτημα. Δεν θα ζητηθούν στοιχεία πληρωμής.", 16, WHITE));
            if (history.transfer) option(catalog, row, host, restore, "bank_transfer");
            if (history.card) option(catalog, row, host, restore, "card");
            guarded(host, "Πίσω", restore);
        }).setContentDescription("Αίτημα συνδρομής · " + row.name);
    }

    private void option(SubscriptionPlanPolicy catalog, Plan row, LinearLayout host, Runnable restore, String key) {
        guarded(host, method(key), () -> {
            Change quote = history.request(catalog, row, key);
            if (quote == null) { refresh.run(); return; }
            host.removeAllViews();
            host.addView(page.label(row.name + " · " + row.price() + " · " + row.duration() + " · " + method(key), 17, MINT));
            host.addView(page.label("Η τιμή και η διάρκεια ισχύουν για 24 ώρες. Μπορείς να ακυρώσεις όσο το αίτημα εκκρεμεί. "
                    + "Δεν γίνεται χρέωση, ενεργοποίηση ή αυτόματη ανανέωση με το αίτημα.", 16, WHITE));
            Button sendNow = guarded(host, "Υποβολή χωρίς χρέωση", () -> send.accept(quote));
            sendNow.setTextColor(INK);
            sendNow.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
            guarded(host, "Πίσω", restore);
        });
    }
}
