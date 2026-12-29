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
        Snapshot(long started, ProfilePages.Card access, SubscriptionPlanPolicy catalog) {
            this.started = started;
            this.access = access;
            this.catalog = catalog;
        }
        long accessUntil() { return access == null ? Long.MAX_VALUE : access.deadline; }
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

    void open() { load(null, null, 0); }

    private void load(Snapshot previous, Plan change, int offset) {
        if (!page.sameAccount()) { page.finish(); return; }
        screen.begin("Συνδρομές προφίλ", page::profile, this::open);
        LinearLayout header = screen.panel(GOLD);
        screen.heading(header, "Ενισχυμένο προφίλ", WHITE);
        header.addView(page.label("Προσωπική ποδοσφαιρική κάρτα με θέση, αριθμό φανέλας, δυνατό πόδι και χρώμα.", 16, WHITE));
        header.addView(page.label("Δεν διατίθενται αγορές. Το ενδιαφέρον δεν επιφέρει χρέωση ή αλλαγή πρόσβασης.", 15, GOLD));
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
            if (!attached.get() || change != null && (previous == null || !previous.fresh()
                    || !previous.catalog.allows(change))) throw new ClubApi.Changed();
            SubscriptionPlanPolicy result = parse(ClubApi.subscriptionPlans(change, page.token));
            if (!attached.get() || !page.sameAccount()) throw new ClubApi.Denied();
            if (change != null && !previous.catalog.confirms(change, result)) throw new ClubApi.Changed();
            ProfilePages.Card access;
            try { access = new ProfilePages.Card(null, null, page.token); }
            catch (ClubApi.SessionExpired expired) { throw expired; }
            catch (Exception unavailable) {
                // A missing badge must neither imply Basic nor take away a
                // withdrawal the authenticated catalogue explicitly allowed.
                access = null;
            }
            return new Snapshot(start, access, result);
        }, data -> {
            if (!attached.get() || !data.fresh()) throw new ClubApi.Changed();
            show(data);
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
            load(null, null, page.scroll.getScrollY());
            return;
        }
        long end = Math.min(data.started + SubscriptionPlanPolicy.LIFETIME_MS, data.accessUntil());
        page.timer.postDelayed(() -> watch(data, attached), Math.min(1_000L,
                Math.max(1L, end - SystemClock.elapsedRealtime())));
    }

    private void show(Snapshot current) {
        ProfilePages.Card access = current.access;
        String status = access == null ? "Η κατάσταση του προφίλ δεν είναι διαθέσιμη." : switch (access.source) {
            case "player" -> "Ενισχυμένο · Δωρεάν όσο είσαι ενεργός παίκτης";
            case "paid" -> "Ενισχυμένο · Πληρωμένο έως " + ProfilePages.UNTIL.format(access.paidUntil) + " ώρα Κύπρου";
            default -> "Βασικό · Δωρεάν";
        };
        LinearLayout now = screen.panel(MINT);
        now.addView(page.label("Το προφίλ σου σήμερα", 14, MINT));
        screen.heading(now, status, WHITE);
        SubscriptionPlanPolicy catalog = current.catalog;
        if (catalog.plans.isEmpty()) {
            page.paragraph("Δεν υπάρχουν δημοσιευμένα πλάνα αυτή τη στιγμή.");
        } else {
            screen.heading(page.fields, "Διαθέσιμα πλάνα", WHITE);
            page.paragraph("Η τιμή αφορά όλη τη διάρκεια. Η ομάδα βλέπει μόνο το πλήθος δηλώσεων ανά πλάνο.");
            if (!catalog.canExpress)
                page.paragraph("Για νέα δήλωση χρειάζεται επιλέξιμος ενήλικος λογαριασμός. Μπορείς να αποσύρεις προηγούμενες δηλώσεις.");
            for (Plan plan : catalog.plans) {
                LinearLayout card = screen.panel(plan.interested ? MINT : GOLD);
                screen.heading(card, plan.name, WHITE);
                card.addView(page.label(plan.price() + " · " + plan.duration(), 18, GOLD));
                if (plan.interested) card.addView(page.label("Έχεις δηλώσει ενδιαφέρον", 15, MINT));
                if (catalog.allows(plan)) {
                    LinearLayout actions = page.column();
                    actions.setPadding(0, 0, 0, 0);
                    card.addView(actions);
                    action(current, plan, actions);
                }
            }
        }
        page.button("Ανανέωση πλάνων", this::open);
    }

    private void action(Snapshot current, Plan plan, LinearLayout actions) {
        actions.removeAllViews();
        String label = plan.interested ? "Απόσυρση ενδιαφέροντος" : "Με ενδιαφέρει";
        Button button = page.action(label, () -> {
            if (!current.fresh()) { open(); return; }
            if (dismiss != null) dismiss.run();
            dismiss = () -> action(current, plan, actions);
            actions.removeAllViews();
            String question = plan.interested ? "Να αποσύρεις το ενδιαφέρον σου για το πλάνο «" + plan.name + "»;"
                    : "Να δηλώσεις ενδιαφέρον για το πλάνο «" + plan.name + "»; Δεν ξεκινά συνδρομή και δεν θα σταλεί ειδοποίηση.";
            actions.addView(page.label(question, 16, WHITE));
            Button confirm = page.action(plan.interested ? "Επιβεβαίωση απόσυρσης" : "Επιβεβαίωση χωρίς χρέωση", () -> {
                if (page.profileView != screen || !actions.isAttachedToWindow() || !current.fresh()) return;
                load(current, plan, page.scroll.getScrollY());
            });
            confirm.setFilterTouchesWhenObscured(true);
            confirm.setTextColor(INK);
            confirm.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
            actions.addView(confirm);
            actions.addView(page.action("Ακύρωση", () -> { action(current, plan, actions); dismiss = null; }));
            confirm.requestFocus();
        });
        button.setContentDescription(label + " · " + plan.name);
        button.setFilterTouchesWhenObscured(true);
        actions.addView(button);
    }
}
