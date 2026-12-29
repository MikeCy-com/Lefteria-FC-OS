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

/** The owner edits the delivery limit in place. The signed quote has its own version. */
final class AdManagement {
    private static final String TITLE = "Διαχείριση διαφήμισης";
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final World world;
    private final UUID business, campaign;
    private final String name;
    private final Runnable parent;
    private final NumberFormat euro = NumberFormat.getCurrencyInstance(GREEK);
    private final NumberFormat number = NumberFormat.getIntegerInstance(GREEK);

    AdManagement(CommunityActivity page, UUID business, String name, UUID campaign, Runnable parent) {
        this.page = page;
        this.business = business;
        this.name = name;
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
        final boolean boost, pause, resume, stop, changeBudget, fundingReceived;
        final int revision, controlRevision, days;
        final Integer budget, lower, upper;
        final long spend, reach, interactions, unit, applicable;
        final AdFunds.Balance balance;
        final AdFunds.Allocation allocation;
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
                        "exhausted", "unfunded", "replaced", "rejected", "revoked", "reversed" -> {}
                default -> throw new IOException();
            }
            expiry = data.isNull("expires_at") ? null : WorldCatalog.time(data, "expires_at");
            budget = data.isNull("budget_cents") ? null : positive(data, "budget_cents");
            lower = data.isNull("estimated_lower") ? null : Math.toIntExact(count(data, "estimated_lower"));
            upper = data.isNull("estimated_upper") ? null : Math.toIntExact(count(data, "estimated_upper"));
            if (days > 90 || budget != null && budget > 10_000_000 || (lower == null) != (upper == null)
                    || lower != null && upper < lower) throw new IOException();
            spend = count(data, "spend_cents");
            unit = data.isNull("unit_cost_cents") ? 0 : AdFunds.unit(data);
            balance = AdFunds.Balance.read(data);
            allocation = unit == 0 ? null : AdFunds.Allocation.read(data, budget);
            fundingReceived = allocation != null && AdFunds.flag(data, "funding_received");
            if (allocation != null && (balance.available() == null || !data.has("funds_held")))
                throw new IOException();
            reach = count(data, "reach");
            interactions = count(data, "interactions");
            if (data.isNull("cost_per_interaction_cents") || spend == 0 || interactions == 0) cost = null;
            else {
                if (!(data.get("cost_per_interaction_cents") instanceof Number value)) throw new IOException();
                cost = new BigDecimal(value.toString());
                if (cost.signum() < 0) throw new IOException();
            }
            pause = flag(data, "can_pause");
            resume = flag(data, "can_resume") && (allocation == null || !balance.held());
            stop = flag(data, "can_stop");
            changeBudget = flag(data, "can_change_budget") && allocation != null && !balance.held() && !fundingReceived;
            applicable = AdFunds.flag(data, "can_apply_credit") && allocation != null && !balance.held()
                    && !fundingReceived && hasFundingRequest() ? Math.min(balance.available(), allocation.due()) : 0;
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

        boolean hasFundingRequest() {
            if (allocation == null) return false;
            return switch (state) {
                case "quoted" -> true;
                case "active", "paused", "held", "unfunded" ->
                        allocation.due() > 0 && expiry != null && expiry.isAfter(clock.current());
                default -> false;
            };
        }

        String status() {
            if (state.equals("unfunded") && fundingReceived) return "Αναμονή έγκρισης";
            if (allocation != null && state.equals("quoted"))
                return fundingReceived || allocation.due() == 0 ? "Προς έγκριση" : "Αναμονή χρηματοδότησης";
            if (allocation != null && state.equals("active")) {
                if (balance.held()) return "Πίστωση υπό έλεγχο";
                if (allocation.exhausted()) return WorldCatalog.state("exhausted");
                if (allocation.reserved() < unit)
                    return fundingReceived ? "Αναμονή έγκρισης" : WorldCatalog.state("unfunded");
            }
            return switch (state) {
                case "paused" -> "Σε παύση από εσένα";
                case "held" -> "Προσωρινά σε αναστολή";
                case "stopped" -> "Οριστική διακοπή";
                case "replaced" -> "Αντικαταστάθηκε";
                default -> WorldCatalog.state(state);
            };
        }

        String budgetTerms() {
            String next = switch (state) {
                case "paused" -> " Η διαφήμιση παραμένει σε παύση.";
                case "quoted" -> " Η προηγούμενη προσφορά παύει να ισχύει. Το νέο ποσό θα σταλεί για έγκριση.";
                case "pending" -> " Το νέο ποσό θα ελεγχθεί πριν από την έναρξη.";
                default -> "";
            };
            return "Το όριο αλλάζει στην ίδια διαφήμιση. Διατηρούνται " +
                    (boost ? "η ανάρτηση" : "το κείμενο") +
                    ", η τιμή ανά εμφάνιση, το κοινό, οι ημερομηνίες, η αρχική εκτίμηση και τα στατιστικά." + next;
        }
    }

    private record Loaded(Report report, Exception issue) {}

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
        boolean showReference = report.hasFundingRequest();
        header.addView(page.label(showReference ? kind : kind + " · " + campaign.toString().substring(0, 8), 14, GOLD));
        screen.heading(header, report.label.isEmpty() ? kind : report.label, WHITE);
        TextView state = page.label(report.status(), 17, GOLD);
        state.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        header.addView(state);
        String date = report.expiry == null ? "" : " · Αρχική λήξη " + WorldCatalog.local(report.expiry);
        header.addView(page.label(report.days + " ημ." + date, 15, WHITE));
        if (report.allocation != null) {
            report.allocation.show(page, header, euro, report.budget, report.fundingReceived, report.unit);
            if (showReference)
                AdFunds.showQuoteReference(page, header, report.campaign, report.revision);
        } else {
            header.addView(page.label("Παλαιότερη διαφήμιση με σταθερή τιμή", 15, WHITE));
            if (report.budget != null) metric(page, header, "Προϋπολογισμός", money(report.budget));
        }
        report.balance.show(page, header, euro);
        if (report.applicable > 0) screen.primary(header, "Χρήση πίστωσης · " + money(report.applicable),
                () -> applyCredit(report));
        header.addView(page.action(AdWallet.LINK, () -> new AdWallet(page, business, name, this::refresh).open()));
        if (report.state.equals("held") || report.state.equals("paused") && !report.resume)
            header.addView(page.label("Η προβολή δεν είναι διαθέσιμη αυτή τη στιγμή. Ανανέωσε για να ελέγξεις αν μπορεί να συνεχιστεί.", 15, WHITE));
        if (report.pause || report.resume || report.state.equals("paused"))
            header.addView(page.label(report.allocation == null
                    ? "Η παύση δεν παρατείνει τη διάρκεια και δεν επιστρέφει χρήματα."
                    : "Η παύση σταματά τη δαπάνη και κρατά το δεσμευμένο υπόλοιπο. Η λήξη δεν αλλάζει. " +
                    "Μετά τη συνέχιση χρεώνονται μόνο νέες επιβεβαιωμένες εμφανίσεις.", 15, WHITE));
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

        controls(report);
        LinearLayout totals = screen.panel(WHITE);
        screen.heading(totals, "Συνολική απόδοση", WHITE);
        totals.addView(page.label("Από την αρχή αυτής της διαφήμισης", 15, GOLD));
        metric(page, totals, "Πραγματική απήχηση", number.format(report.reach));
        metric(page, totals, "Αρχική εκτίμηση", report.lower == null ? "—"
                : number.format(report.lower) + "–" + number.format(report.upper));
        totals.addView(page.label(comparison(report), 15, GOLD));
        totals.addView(page.label("Η εκτίμηση αφορά όλη τη διάρκεια. Η πραγματική απήχηση μετρά κάθε θεατή μία φορά.", 14, WHITE));
        if (report.allocation == null) metric(page, totals, "Καθαρή δαπάνη", money(report.spend));
        metric(page, totals, "Αλληλεπιδράσεις", number.format(report.interactions));
        metric(page, totals, "Κόστος ανά αλληλεπίδραση", cost(report));
        String basis = report.allocation == null
                ? "Η δαπάνη δείχνει την επιβεβαιωμένη προπληρωμή μετά από τυχόν επιστροφές. "
                : "Οι αλληλεπιδράσεις δεν χρεώνονται χωριστά. ";
        totals.addView(page.label(basis + "Το μέσο κόστος είναι η δαπάνη διαιρεμένη με τις αλληλεπιδράσεις. " +
                "Μετρούν κλικ, «Μου αρέσει», σχόλια, αποθηκεύσεις, " +
                "αναδημοσιεύσεις, κοινοποιήσεις και νέοι ακόλουθοι." +
                (report.cost == null ? " Χρειάζονται δαπάνη και αλληλεπιδράσεις για να εμφανιστεί κόστος." : ""), 14, WHITE));
    }

    private void controls(Report report) {
        if (report.replacement != null) {
            page.paragraph("Η αρχική δαπάνη και η εκτίμηση παραμένουν σε αυτή τη διαφήμιση.");
            page.button("Προβολή διαφήμισης που τη διαδέχτηκε", () ->
                    new AdManagement(page, business, name, report.replacement, parent).open(null));
        }
        if (!report.stop && !report.changeBudget) return;
        LinearLayout actions = screen.panel(WHITE);
        screen.heading(actions, "Ενέργειες", WHITE);
        if (report.changeBudget) actions.addView(page.action("Αλλαγή προϋπολογισμού", () -> budget(report)));
        if (report.stop) actions.addView(page.action("Οριστική διακοπή", () -> {
            String notice = report.allocation == null
                    ? "Δεν θα μπορείς να τη συνεχίσεις. Η σταθερή τιμή δεν επιστρέφεται."
                    : report.allocation.stopNotice(euro, report.balance.held());
            world.confirm("Να σταματήσει οριστικά η διαφήμιση;", report.label + "\n\n" + notice,
                    () -> change(report, "stop"));
        }));
    }

    private void applyCredit(Report report) {
        long due = report.allocation.due() - report.applicable;
        String effect = switch (report.state) {
            case "paused" -> "Η διαφήμιση παραμένει σε παύση.";
            case "quoted" -> due == 0 ? "Η κάλυψη του ποσού μπορεί να ξεκινήσει τη διαφήμιση."
                    : "Η διαφήμιση θα περιμένει την πλήρη κάλυψη του ποσού.";
            default -> "Η αρχική λήξη δεν αλλάζει.";
        };
        world.confirm("Χρήση πίστωσης σελίδας;", name + "\n" + report.label +
                "\n\nΑπό το υπόλοιπο της σελίδας · " + money(report.applicable) +
                "\nΠοσό που απομένει προς κάλυψη · " + money(due) +
                "\n\n" + effect + " Δεν γίνεται νέα χρέωση.", () -> change(report, "apply-credit"));
    }

    private void budget(Report report) {
        ProfilePages form = new ProfilePages(page);
        form.begin("Αλλαγή προϋπολογισμού", this::refresh, this::refresh);
        world.heading(report.label);
        LinearLayout current = form.panel(WHITE);
        metric(page, current, "Τρέχον όριο", money(report.budget));
        metric(page, current, "Δαπάνη μέχρι τώρα", money(report.spend));
        metric(page, current, "Δεσμευμένο υπόλοιπο", money(report.allocation.reserved()));
        metric(page, current, "Πίστωση σελίδας", money(report.balance.available()));
        current.addView(page.label("Σταθερή τιμή · " + AdFunds.rate(euro, report.unit), 14, GOLD));
        page.paragraph(report.budgetTerms() + " Ο υπολογισμός δεν αλλάζει τη διαφήμιση.");
        new AdReach(world, form, report, euro,
                (cents, estimate, end) -> change(report, "budget", cents, estimate, end)).render();
        page.button("Ακύρωση", this::refresh);
    }

    private void change(Report report, String action) { change(report, action, 0, null, Long.MAX_VALUE); }

    private void change(Report report, String action, int cents, UUID estimate, long deadline) {
        screen.begin(TITLE, parent, this::refresh);
        screen.request(() -> {
            try {
                JSONObject body = report.versioned().put("action", action);
                if (action.equals("apply-credit")) {
                    if (report.applicable <= 0 || !report.hasFundingRequest()) throw new ClubApi.Changed();
                    body.put("expected_credit_cents", report.applicable);
                }
                if (action.equals("budget")) {
                    if (estimate == null || deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Changed();
                    body.put("budget_cents", cents).put("estimate_id", estimate.toString());
                }
                JSONObject result = ClubApi.json(WorldCatalog.PATH + "/ad-change", "POST", body, page.token);
                UUID id = PostComments.uuid(result.get("campaign_id"));
                if (!Boolean.TRUE.equals(result.get("updated")) || !campaign.equals(id))
                    throw new ClubApi.Changed();
                return switch (action) {
                    case "pause" -> "Η παύση καταχωρίστηκε.";
                    case "resume" -> "Η εντολή συνέχισης καταχωρίστηκε.";
                    case "stop" -> "Η διαφήμιση σταμάτησε οριστικά.";
                    case "apply-credit" -> "Η πίστωση εφαρμόστηκε στη διαφήμιση.";
                    case "budget" -> "Το όριο της διαφήμισης ενημερώθηκε.";
                    default -> throw new ClubApi.Changed();
                };
            } catch (ClubApi.SessionExpired session) {
                throw session;
            } catch (ClubApi.Changed stale) {
                return "Τα ποσά ή η κατάσταση άλλαξαν. Έλεγξε τα νέα στοιχεία πριν συνεχίσεις.";
            } catch (ClubApi.Limited limited) {
                return "Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.";
            } catch (Exception staleOrUnknown) {
                // A failed response can follow a committed change. Never replay a mutation or assume a refund.
                return "Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε την τρέχουσα κατάσταση.";
            }
        }, notice -> load(notice, null));
    }
}
