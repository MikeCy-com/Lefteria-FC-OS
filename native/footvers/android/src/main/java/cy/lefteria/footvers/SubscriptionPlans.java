package cy.lefteria.footvers;

import android.os.SystemClock;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.util.ArrayList;
import java.util.concurrent.atomic.AtomicBoolean;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.SubscriptionPlanPolicy.Plan;

/** Opened only from the owner's football card. No peer ID or purchase link. */
final class SubscriptionPlans {
    private static final int MINT = 0xff6ff4c4;
    private final CommunityActivity page;
    private final ProfilePages screen;
    private Runnable dismiss;

    SubscriptionPlans(CommunityActivity page) {
        this.page = page;
        screen = new ProfilePages(page);
    }

    private static final class Snapshot {
        final long started;
        final ProfilePages.Card access;
        final SubscriptionPlanPolicy catalog;
        final SubscriptionOrders.Inbox inbox;
        Snapshot(long started, ProfilePages.Card access, SubscriptionPlanPolicy catalog, SubscriptionOrders.Inbox inbox) {
            this.started = started;
            this.access = access;
            this.catalog = catalog;
            this.inbox = inbox;
        }
        long accessUntil() {
            return Math.min(access == null ? Long.MAX_VALUE : access.deadline,
                    inbox == null ? Long.MAX_VALUE : inbox.until);
        }
        boolean fresh() {
            return SubscriptionPlanPolicy.fresh(started, accessUntil(), SystemClock.elapsedRealtime());
        }
    }

    static SubscriptionPlanPolicy parse(JSONObject data) throws Exception {
        JSONArray rows = data.getJSONArray("plans");
        if (rows.length() > SubscriptionPlanPolicy.LIMIT) throw new IOException();
        ArrayList<Plan> plans = new ArrayList<>();
        for (int i = 0; i < rows.length(); i++) {
            JSONObject p = rows.getJSONObject(i);
            plans.add(new Plan(p.get("plan_id"), p.get("revision"), p.get("name"),
                    p.get("duration_days"), p.get("amount_cents"), p.get("interested")));
        }
        return new SubscriptionPlanPolicy(data.get("can_express_interest"), plans);
    }

    void open() { load(null, null, null, 0); }

    private void load(Snapshot previous, Plan change, SubscriptionOrderPolicy.Change order, int offset) {
        if (!page.sameAccount()) { page.finish(); return; }
        screen.begin("Συνδρομές προφίλ", page::profile, this::open);
        LinearLayout header = screen.panel(GOLD);
        header.addView(page.label("Το προφίλ σου σήμερα", 14, MINT));
        // CommunityActivity removes every profile view on pause, account
        // change or navigation. Invalidate even a queued consent action.
        AtomicBoolean attached = new AtomicBoolean(true);
        header.addOnAttachStateChangeListener(new View.OnAttachStateChangeListener() {
            @Override public void onViewAttachedToWindow(View ignored) {}
            @Override public void onViewDetachedFromWindow(View ignored) {
                attached.set(false);
                dismiss = null;
            }
        });
        screen.request(() -> {
            long start = SystemClock.elapsedRealtime();
            if (!attached.get() || previous != null && !previous.fresh()
                    || change != null && (previous == null || previous.catalog == null || !previous.catalog.allows(change))
                    || order != null && (previous == null || previous.inbox == null ||
                        !previous.inbox.history.allows(order, previous.catalog))) throw new ClubApi.Changed();
            // Always submit a confirmed change first. A failed independent
            // lookup must not remove cancellations or interest withdrawals.
            SubscriptionOrders.Inbox inbox = order == null ? null : SubscriptionOrders.fetch(page.token, order);
            if (!attached.get() || !page.sameAccount()) throw new ClubApi.Denied();
            SubscriptionPlanPolicy result;
            try { result = parse(ClubApi.subscriptionPlans(change, page.token)); }
            catch (ClubApi.SessionExpired expired) { throw expired; }
            catch (Exception unavailable) {
                if (change != null) throw unavailable;
                result = null;
            }
            if (change != null && !previous.catalog.confirms(change, result)) throw new ClubApi.Changed();
            if (!attached.get() || !page.sameAccount()) throw new ClubApi.Denied();
            if (order == null) {
                try { inbox = SubscriptionOrders.fetch(page.token, null); }
                catch (ClubApi.SessionExpired expired) { throw expired; }
                catch (Exception unavailable) { inbox = null; }
            }
            if (!attached.get() || !page.sameAccount()) throw new ClubApi.Denied();
            ProfilePages.Card access;
            try { access = new ProfilePages.Card(null, null, page.token); }
            catch (ClubApi.SessionExpired expired) { throw expired; }
            catch (Exception unavailable) {
                // A missing badge must neither imply Basic nor take away a
                // withdrawal the authenticated catalogue explicitly allowed.
                access = null;
            }
            return new Snapshot(start, access, result, inbox);
        }, data -> {
            if (!attached.get() || !data.fresh()) throw new ClubApi.Changed();
            show(data, header);
            if (order != null) page.message(switch (order.action) {
                case "request" -> "Το αίτημα καταχωρίστηκε χωρίς χρέωση.";
                case "cancel" -> "Το αίτημα ακυρώθηκε.";
                default -> "Η ειδοποίηση διαβάστηκε.";
            });
            if (change != null) page.message(change.interested ? "Το ενδιαφέρον σου αποσύρθηκε."
                    : "Το ενδιαφέρον σου καταχωρίστηκε χωρίς χρέωση.");
            if (offset > 0) page.scroll.post(() -> {
                if (attached.get() && data.fresh()) page.scroll.scrollTo(0, offset);
            });
            watch(data, attached);
        });
    }

    private void watch(Snapshot data, AtomicBoolean attached) {
        if (!attached.get() || page.profileView != screen || page.isFinishing() || page.isDestroyed()) return;
        if (!page.sameAccount()) { page.page("FootVers", null); page.finish(); return; }
        if (!data.fresh()) {
            // Reload by GET only. Never replay a consent action or keep an
            // open confirmation for terms that may now have changed.
            load(null, null, null, page.scroll.getScrollY());
            return;
        }
        long end = Math.min(data.started + SubscriptionPlanPolicy.LIFETIME_MS, data.accessUntil());
        page.timer.postDelayed(() -> watch(data, attached), Math.min(1_000L,
                Math.max(1L, end - SystemClock.elapsedRealtime())));
    }

    private void review(Runnable restore) {
        if (dismiss != null) dismiss.run();
        dismiss = restore;
    }

    private void show(Snapshot current, LinearLayout header) {
        ProfilePages.Card access = current.access;
        String status = access == null ? "Η κατάσταση του προφίλ δεν είναι διαθέσιμη." : switch (access.source) {
            case "player" -> "Ενισχυμένο · Δωρεάν όσο είσαι ενεργός παίκτης";
            case "paid" -> "Ενισχυμένο · Πληρωμένο έως " + ProfilePages.UNTIL.format(access.paidUntil) + " ώρα Κύπρου";
            default -> "Βασικό · Δωρεάν";
        };
        screen.heading(header, status, WHITE);
        SubscriptionOrders orders = new SubscriptionOrders(page, screen, current.inbox, current::fresh,
                change -> load(current, null, change, 0), this::review, this::open);
        orders.show();
        SubscriptionPlanPolicy catalog = current.catalog;
        if (catalog == null) {
            page.paragraph("Δεν φορτώθηκαν τα πλάνα. Δοκίμασε ξανά.");
        } else if (catalog.plans.isEmpty()) {
            page.paragraph("Δεν υπάρχουν δημοσιευμένα πλάνα αυτή τη στιγμή.");
        } else {
            screen.heading(page.fields, "Πλάνα ενισχυμένου προφίλ", WHITE);
            page.paragraph("Προσωπική ποδοσφαιρική κάρτα με θέση, αριθμό φανέλας, δυνατό πόδι και χρώμα.");
            page.paragraph("Η δήλωση ενδιαφέροντος είναι προαιρετική και ανεξάρτητη από τα αιτήματα. Δεν χρεώνεσαι μέσα στην εφαρμογή.");
            page.paragraph("Η τιμή αφορά όλη τη διάρκεια. Η ομάδα βλέπει μόνο το πλήθος δηλώσεων ανά πλάνο.");
            if (!catalog.canExpress)
                page.paragraph("Για νέα δήλωση χρειάζεται επιλέξιμος ενήλικος λογαριασμός. Μπορείς να αποσύρεις προηγούμενες δηλώσεις.");
            for (Plan plan : catalog.plans) {
                LinearLayout card = screen.panel(plan.interested ? MINT : GOLD);
                screen.heading(card, plan.name, WHITE);
                card.addView(page.label(plan.price() + " · " + plan.duration(), 18, GOLD));
                if (plan.interested) card.addView(page.label("Έχεις δηλώσει ενδιαφέρον", 15, MINT));
                if (catalog.allows(plan) || current.inbox != null && current.inbox.history.canRequest) {
                    LinearLayout actions = page.column();
                    actions.setPadding(0, 0, 0, 0);
                    card.addView(actions);
                    action(current, plan, actions, orders);
                }
            }
        }
        page.button("Ανανέωση πλάνων", this::open);
    }

    private void action(Snapshot current, Plan plan, LinearLayout actions, SubscriptionOrders orders) {
        actions.removeAllViews();
        Runnable restore = () -> action(current, plan, actions, orders);
        orders.request(current.catalog, plan, actions, restore);
        if (!current.catalog.allows(plan)) return;
        String label = plan.interested ? "Απόσυρση ενδιαφέροντος" : "Με ενδιαφέρει";
        Button button = page.action(label, () -> {
            if (!current.fresh()) { open(); return; }
            review(restore);
            actions.removeAllViews();
            String question = plan.interested ? "Να αποσύρεις το ενδιαφέρον σου για το πλάνο «" + plan.name + "»;"
                    : "Να δηλώσεις ενδιαφέρον για το πλάνο «" + plan.name + "»; Δεν ξεκινά συνδρομή και δεν θα σταλεί ειδοποίηση.";
            actions.addView(page.label(question, 16, WHITE));
            Button confirm = page.action(plan.interested ? "Επιβεβαίωση απόσυρσης" : "Επιβεβαίωση χωρίς χρέωση", () -> {
                if (page.profileView != screen || !actions.isAttachedToWindow() || !current.fresh()) return;
                load(current, plan, null, page.scroll.getScrollY());
            });
            confirm.setFilterTouchesWhenObscured(true);
            confirm.setTextColor(INK);
            confirm.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
            actions.addView(confirm);
            actions.addView(page.action("Ακύρωση", () -> { action(current, plan, actions, orders); dismiss = null; }));
            confirm.requestFocus();
        });
        button.setContentDescription(label + " · " + plan.name);
        button.setFilterTouchesWhenObscured(true);
        actions.addView(button);
    }
}
