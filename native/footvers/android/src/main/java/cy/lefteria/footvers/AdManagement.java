package cy.lefteria.footvers;

import android.os.SystemClock;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.IOException;
import java.math.BigDecimal;
import java.math.RoundingMode;
import java.text.NumberFormat;
import java.time.Instant;
import java.util.Currency;
import java.util.UUID;

import static cy.lefteria.footvers.BusinessInsights.count;
import static cy.lefteria.footvers.BusinessInsights.metric;
import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.GREEK;

/** Owner-only controls for a single paid run. The signed quote and its owner's controls have separate versions. */
final class AdManagement {
    private static final String TITLE = "Διαχείριση διαφήμισης";
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final World world;
    private final UUID business, campaign;
    private final Runnable parent;
    private final NumberFormat euro = NumberFormat.getCurrencyInstance(GREEK);
    private final NumberFormat number = NumberFormat.getIntegerInstance(GREEK);

    AdManagement(CommunityActivity page, UUID business, UUID campaign, Runnable parent) {
        this.page = page;
        this.business = business;
        this.campaign = campaign;
        this.parent = parent;
        screen = new ProfilePages(page);
        world = new World(page);
        euro.setCurrency(Currency.getInstance("EUR"));
        euro.setRoundingMode(RoundingMode.HALF_UP);
    }

    static final class Report {
        final UUID business, campaign, replacement;
        final String label, state;
        final boolean boost, pause, resume, stop, changeBudget;
        final int revision, controlRevision, days;
        final Integer budget, lower, upper;
        final long spend, reach, interactions;
        final BigDecimal cost;
        final Instant expiry;
        final WorldCatalog.Clock clock = new WorldCatalog.Clock();

        Report(UUID business, UUID campaign, String token) throws Exception {
            this.business = business;
            this.campaign = campaign;
            JSONObject data = ClubApi.world("/ad-report", ids(), token, clock);
            clock.validate();
            if (!business.equals(PostComments.uuid(data.get("business_id")))
                    || !campaign.equals(PostComments.uuid(data.get("campaign_id")))) throw new ClubApi.Denied();
            revision = positive(data, "revision");
            controlRevision = positive(data, "control_revision");
            days = positive(data, "days");
            boost = switch (data.getString("kind")) {
                case "ad" -> false;
                case "boost" -> true;
                default -> throw new IOException();
            };
            label = data.getString("label");
            state = data.getString("state");
            switch (state) {
                case "pending", "quoted", "active", "paused", "held", "expired", "stopped",
                        "replaced", "rejected", "revoked", "reversed" -> {}
                default -> throw new IOException();
            }
            expiry = data.isNull("expires_at") ? null : WorldCatalog.time(data, "expires_at");
            budget = data.isNull("budget_cents") ? null : positive(data, "budget_cents");
            lower = data.isNull("estimated_lower") ? null : Math.toIntExact(count(data, "estimated_lower"));
            upper = data.isNull("estimated_upper") ? null : Math.toIntExact(count(data, "estimated_upper"));
            if (days > 90 || budget != null && budget > 10_000_000 || (lower == null) != (upper == null)
                    || lower != null && upper < lower) throw new IOException();
            spend = count(data, "spend_cents");
            reach = count(data, "reach");
            interactions = count(data, "interactions");
            if (data.isNull("cost_per_interaction_cents") || spend == 0 || interactions == 0) cost = null;
            else {
                if (!(data.get("cost_per_interaction_cents") instanceof Number value)) throw new IOException();
                cost = new BigDecimal(value.toString());
                if (cost.signum() < 0) throw new IOException();
            }
            pause = flag(data, "can_pause");
            resume = flag(data, "can_resume");
            stop = flag(data, "can_stop");
            changeBudget = flag(data, "can_change_budget");
            replacement = data.isNull("replacement_id") ? null : PostComments.uuid(data.get("replacement_id"));
            if (campaign.equals(replacement) || pause && resume || resume && !state.equals("paused"))
                throw new IOException();
        }

        private static int positive(JSONObject data, String name) throws Exception {
            if (!(data.get(name) instanceof Integer value) || value <= 0) throw new IOException();
            return value;
        }

        private static boolean flag(JSONObject data, String name) throws Exception {
            if (!(data.get(name) instanceof Boolean value)) throw new IOException();
            return value;
        }

        private JSONObject ids() throws Exception {
            return new JSONObject().put("business_id", business.toString()).put("campaign_id", campaign.toString());
        }

        JSONObject versioned() throws Exception {
            return ids().put("revision", revision).put("control_revision", controlRevision);
        }

        String status() {
            return switch (state) {
                case "paused" -> "Σε παύση από εσένα";
                case "held" -> "Προσωρινά σε αναστολή";
                case "stopped" -> "Οριστική διακοπή";
                case "replaced" -> "Αντικαταστάθηκε";
                default -> WorldCatalog.state(state);
            };
        }

        String replacementTerms() {
            return "Το νέο αίτημα κρατά " + (boost ? "την ίδια ανάρτηση" : "το ίδιο κείμενο")
                    + ", το ίδιο κοινό και την ίδια διάρκεια (" + days + " ημ.).";
        }
    }

    private record Loaded(Report report, Exception issue) {}
    private record Outcome(UUID id, String notice) {}

    void open(Runnable fallback) { load("", fallback); }

    private void refresh() { load("", null); }

    private void load(String notice, Runnable fallback) {
        Runnable retry = () -> open(fallback);
        screen.begin(TITLE, parent, retry);
        screen.request(() -> {
            try { return new Loaded(new Report(business, campaign, page.token), null); }
            catch (ClubApi.SessionExpired session) { throw session; }
            catch (Exception failure) { return new Loaded(null, failure); }
        }, result -> {
            if (result.issue != null) {
                screen.unavailable(result.issue);
                // Only a lapsed owner arriving from an open World placement has this older withdrawal route.
                if (fallback != null && !page.isFinishing()) {
                    page.paragraph("Αν θέλεις μόνο να σταματήσεις τη διαφήμιση, μπορείς να την αποσύρεις οριστικά.");
                    page.button("Οριστική απόσυρση", fallback);
                }
                return;
            }
            render(result.report);
            if (!notice.isEmpty()) page.message(notice);
        });
    }

    private String money(long cents) { return euro.format(BigDecimal.valueOf(cents, 2)); }

    private String cost(Report report) {
        if (report.cost == null) return "—";
        if (report.cost.compareTo(BigDecimal.ONE) < 0) return "< " + money(1);
        return euro.format(report.cost.movePointLeft(2));
    }

    private String comparison(Report report) {
        if (report.lower == null) return "Δεν υπάρχει αποθηκευμένη εκτίμηση για αυτή τη διαφήμιση.";
        if (report.state.equals("pending") || report.state.equals("quoted")) return "Η προβολή δεν έχει ξεκινήσει.";
        if (report.reach == 0) return "Δεν έχουν καταγραφεί ακόμα προβολές.";
        if (report.reach < report.lower) return "Κάτω από το αρχικό εύρος εκτίμησης";
        if (report.reach > report.upper) return "Πάνω από το αρχικό εύρος εκτίμησης";
        return "Μέσα στο αρχικό εύρος εκτίμησης";
    }

    private void render(Report report) {
        LinearLayout header = screen.panel(GOLD);
        String kind = report.boost ? "Προώθηση ανάρτησης" : "Διαφήμιση";
        header.addView(page.label(kind + " · " + campaign.toString().substring(0, 8), 14, GOLD));
        screen.heading(header, report.label.isEmpty() ? kind : report.label, WHITE);
        TextView state = page.label(report.status(), 17, GOLD);
        state.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        header.addView(state);
        String date = report.expiry == null ? "" : " · Αρχική λήξη " + WorldCatalog.local(report.expiry);
        header.addView(page.label(report.days + " ημ." + date, 15, WHITE));
        if (report.budget != null) metric(page, header, "Προϋπολογισμός", money(report.budget));
        if (report.state.equals("held") || report.state.equals("paused") && !report.resume)
            header.addView(page.label("Η προβολή δεν είναι διαθέσιμη αυτή τη στιγμή. Ανανέωσε για να ελέγξεις αν μπορεί να συνεχιστεί.", 15, WHITE));
        if (report.pause || report.resume)
            header.addView(page.label("Η παύση δεν παρατείνει τη διάρκεια και δεν επιστρέφει χρήματα.", 15, WHITE));
        if (report.pause) screen.primary(header, "Παύση διαφήμισης", () -> change(report, "pause"));
        if (report.resume) screen.primary(header, "Συνέχιση διαφήμισης", () -> change(report, "resume"));
        header.addView(page.action("Ανανέωση", this::refresh));
        if (report.state.equals("active")) {
            // A private report is a snapshot, not continuing proof of paid delivery.
            long end = report.clock.snapshotEnd();
            if (report.expiry != null) end = Math.min(end, report.clock.deadline(report.expiry));
            page.timer.postDelayed(() -> state.setText("Ανανέωσε για την τρέχουσα κατάσταση."),
                    Math.max(0, end - SystemClock.elapsedRealtime()));
        }
        if (report.expiry != null && report.stop) {
            long remaining = report.clock.deadline(report.expiry) - SystemClock.elapsedRealtime();
            page.whenIdle(Math.max(0, remaining) + 2_000L, this::refresh);
        }

        LinearLayout totals = screen.panel(WHITE);
        screen.heading(totals, "Συνολική απόδοση", WHITE);
        totals.addView(page.label("Από την αρχή αυτής της διαφήμισης", 15, GOLD));
        metric(page, totals, "Πραγματική απήχηση", number.format(report.reach));
        metric(page, totals, "Αρχική εκτίμηση", report.lower == null ? "—"
                : number.format(report.lower) + "–" + number.format(report.upper));
        totals.addView(page.label(comparison(report), 15, GOLD));
        totals.addView(page.label("Η εκτίμηση αφορά όλη τη διάρκεια. Η πραγματική απήχηση μετρά κάθε θεατή μία φορά.", 14, WHITE));
        metric(page, totals, "Καθαρή δαπάνη", money(report.spend));
        metric(page, totals, "Αλληλεπιδράσεις", number.format(report.interactions));
        metric(page, totals, "Κόστος ανά αλληλεπίδραση", cost(report));
        totals.addView(page.label("Η δαπάνη δείχνει την επιβεβαιωμένη προπληρωμή μετά από τυχόν επιστροφές. " +
                "Τη διαιρούμε με το σύνολο των αλληλεπιδράσεων. Μετρούν κλικ, «Μου αρέσει», σχόλια, αποθηκεύσεις, " +
                "αναδημοσιεύσεις, κοινοποιήσεις και νέοι ακόλουθοι." +
                (report.cost == null ? " Χρειάζονται δαπάνη και αλληλεπιδράσεις για να εμφανιστεί κόστος." : ""), 14, WHITE));
        controls(report);
    }

    private void controls(Report report) {
        if (report.replacement != null) {
            page.paragraph("Η αρχική δαπάνη και η εκτίμηση παραμένουν σε αυτή τη διαφήμιση.");
            page.button("Άνοιγμα νέας διαφήμισης", () ->
                    new AdManagement(page, business, report.replacement, parent).open(null));
        }
        if (!report.stop && !report.changeBudget) return;
        LinearLayout actions = screen.panel(WHITE);
        screen.heading(actions, "Ενέργειες", WHITE);
        if (report.changeBudget) actions.addView(page.action("Αλλαγή προϋπολογισμού", () -> budget(report)));
        if (report.stop) actions.addView(page.action("Οριστική διακοπή", () -> world.confirm(
                "Να σταματήσει οριστικά η διαφήμιση;", report.label +
                        "\n\nΔεν θα μπορείς να τη συνεχίσεις. Δεν γίνεται επιστροφή χρημάτων ή μεταφορά πίστωσης.",
                () -> change(report, "stop"))));
    }

    private void budget(Report report) {
        ProfilePages form = new ProfilePages(page);
        form.begin("Αλλαγή προϋπολογισμού", this::refresh, this::refresh);
        world.heading(report.label);
        if (report.budget != null) page.paragraph("Τρέχων προϋπολογισμός · " + money(report.budget));
        page.paragraph("Η αλλαγή σταματά αμέσως την τρέχουσα διαφήμιση. " + report.replacementTerms() + " " +
                "Χρειάζονται νέα έγκριση και ξεχωριστή πληρωμή για όλο το ποσό. Δεν γίνεται επιστροφή χρημάτων ή μεταφορά πίστωσης.");
        new AdReach(world, form, report, euro,
                (cents, estimate, end) -> change(report, "replace", cents, estimate, end)).render();
        page.button("Ακύρωση", this::refresh);
    }

    private void change(Report report, String action) { change(report, action, 0, null, Long.MAX_VALUE); }

    private void change(Report report, String action, int cents, UUID estimate, long deadline) {
        boolean replace = action.equals("replace");
        screen.begin(TITLE, parent, this::refresh);
        screen.request(() -> {
            try {
                JSONObject body = report.versioned().put("action", action);
                if (replace) {
                    if (estimate == null || deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Changed();
                    body.put("budget_cents", cents).put("estimate_id", estimate.toString());
                }
                JSONObject result = ClubApi.json(WorldCatalog.PATH + "/ad-change", "POST", body, page.token);
                UUID id = PostComments.uuid(result.get("campaign_id"));
                boolean expectedId = replace ? !campaign.equals(id) : campaign.equals(id);
                if (!Boolean.TRUE.equals(result.get("updated")) || !expectedId)
                    throw new ClubApi.Changed();
                return new Outcome(id, switch (action) {
                    case "pause" -> "Η παύση καταχωρίστηκε.";
                    case "resume" -> "Η εντολή συνέχισης καταχωρίστηκε.";
                    case "stop" -> "Η διαφήμιση σταμάτησε οριστικά.";
                    default -> "Το νέο αίτημα καταχωρίστηκε για έλεγχο. Η προηγούμενη διαφήμιση σταμάτησε.";
                });
            } catch (ClubApi.SessionExpired session) {
                throw session;
            } catch (ClubApi.Limited limited) {
                return new Outcome(campaign, "Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.");
            } catch (Exception staleOrUnknown) {
                // A failed response can follow a committed change. Never replay a mutation or assume a refund.
                return new Outcome(campaign, "Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε την τρέχουσα κατάσταση.");
            }
        }, outcome -> new AdManagement(page, business, outcome.id, parent).load(outcome.notice, null));
    }
}
