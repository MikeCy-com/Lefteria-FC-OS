package cy.lefteria.footvers;

import android.content.ClipData;
import android.content.ClipDescription;
import android.content.ClipboardManager;
import android.os.Build;
import android.os.PersistableBundle;
import android.text.InputType;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.Spinner;

import org.json.JSONObject;

import java.io.IOException;
import java.text.NumberFormat;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.BusinessInsights.metric;
import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.GREEK;

/** Private page credit and transaction history. No card details or payment confirmation on device. */
final class AdWallet {
    static final String LINK = "Υπόλοιπο και κινήσεις";
    private static final String TITLE = "Υπόλοιπο σελίδας";
    private static final String SHORTFALL = "Μετά την έγκριση, κάθε νέα κατάθεση καλύπτει πρώτα αυτή τη διαφορά. " +
            "Οι διαφημίσεις της σελίδας μένουν σε αναστολή μέχρι να καλυφθεί ολόκληρη.";
    private static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("d MMMM uuuu", GREEK)
            .withZone(ZoneId.of("Asia/Nicosia"));
    private static final DateTimeFormatter TIME = DateTimeFormatter.ofPattern("d MMM uuuu, HH:mm:ss XXX", GREEK)
            .withZone(ZoneId.of("Asia/Nicosia"));
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final World world;
    private final UUID business;
    private final String name;
    private final Runnable parent;
    private final NumberFormat euro = NumberFormat.getCurrencyInstance(GREEK);
    private final NumberFormat number = NumberFormat.getIntegerInstance(GREEK);
    private Request uncertain;

    private record Request(UUID id, int cents, String method) {}
    // Keep only navigation cursors, never a cache of prior payment records.
    private record History(String filter, String before, History newer) {}

    AdWallet(CommunityActivity page, UUID business, String name, Runnable parent) {
        this.page = page;
        this.business = business;
        this.name = name;
        this.parent = parent;
        screen = new ProfilePages(page);
        world = new World(page);
        euro.setCurrency(Currency.getInstance("EUR"));
    }

    private String money(long cents) { return AdFunds.money(euro, cents); }

    void open() { latest("all", ""); }

    private void latest(String filter, String notice) { show(new History(filter, null, null), notice); }

    private void show(History history, String notice) {
        Runnable reload = () -> show(history, "");
        screen.begin(TITLE, parent, reload);
        screen.request(() -> AdAccount.load(business, history.filter, history.before, page.token), data -> {
            if (uncertain != null && (data.pending != null || data.entries.stream()
                    .anyMatch(entry -> uncertain.id.equals(entry.request())))) uncertain = null;
            if (history.newer == null) {
                overview(data);
                if (data.pending != null) pending(data.pending);
                else if (uncertain != null) retry(data, uncertain);
            } else {
                screen.heading(page.fields, name, WHITE);
                page.button("Πίσω στο υπόλοιπο", this::open);
            }
            timeline(data, history);
            if (!notice.isEmpty()) page.message(notice);
        });
    }

    private void balance(LinearLayout card, AdAccount data) {
        if (data.shortfall == 0) {
            data.balance.show(page, card, euro);
            return;
        }
        metric(page, card, "Διαθέσιμο υπόλοιπο", money(data.balance.available()));
        metric(page, card, "Ακάλυπτο ποσό", money(data.shortfall));
        card.addView(page.label(SHORTFALL, 15, GOLD));
    }

    private void overview(AdAccount data) {
        LinearLayout card = screen.panel(GOLD);
        screen.heading(card, name, WHITE);
        balance(card, data);
        metric(page, card, "Δεσμευμένα σε διαφημίσεις", money(data.reserved));
        metric(page, card, "Συνολική δαπάνη", money(data.spent));
        card.addView(page.label("Νέες διαφημίσεις · " + AdFunds.rate(euro, data.price) +
                " Οι υπάρχουσες κρατούν την τιμή τους.", 14, WHITE));
        if (data.topUp && uncertain == null)
            screen.primary(card, "Προσθήκη χρημάτων", () -> form(data));
        else if (!data.bank && !data.card)
            card.addView(page.label("Δεν υπάρχει διαθέσιμος τρόπος πληρωμής για νέα κατάθεση.", 15, WHITE));
        else if (data.pending == null && uncertain == null)
            card.addView(page.label("Η προσθήκη χρημάτων δεν είναι διαθέσιμη για αυτή τη σελίδα τώρα.", 15, WHITE));
        card.addView(page.action("Ανανέωση υπολοίπου", this::open));
    }

    private static String method(String key) {
        return switch (key) {
            case "card" -> "Κάρτα";
            case "bank_transfer" -> "Τραπεζική μεταφορά";
            default -> "Μη διαθέσιμος τρόπος πληρωμής";
        };
    }

    private void form(AdAccount data) {
        screen.begin("Προσθήκη χρημάτων", this::open, this::open);
        LinearLayout card = screen.panel(GOLD);
        screen.heading(card, name, WHITE);
        if (data.shortfall > 0) balance(card, data);
        else metric(page, card, data.balance.held() ? "Υπό έλεγχο" : "Διαθέσιμο τώρα", money(data.balance.available()));
        card.addView(page.label("Η πίστωση καλύπτει διαφημίσεις και προωθήσεις μόνο αυτής της σελίδας. " +
                "Δεν χρειάζεται να έχεις ενεργή διαφήμιση.", 15, WHITE));
        EditText amount = page.input("Ποσό σε ευρώ", "", 9);
        amount.setInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_DECIMAL);
        amount.setHint("π.χ. 20,00");
        List<String> methods = new ArrayList<>();
        if (data.bank) methods.add("bank_transfer");
        if (data.card) methods.add("card");
        Spinner selector = page.choice("Τρόπος πληρωμής", methods.stream().map(AdWallet::method).toArray(String[]::new));
        page.paragraph("Υποβάλλεις αίτημα χωρίς χρέωση στην εφαρμογή. Η πληρωμή γίνεται χωριστά και " +
                "χρειάζεται ταυτοποίηση και έγκριση.");
        screen.primary(page.fields, "Έλεγχος αιτήματος", () -> {
            int cents = WorldOwners.budget(amount);
            if (cents <= 0 || cents > 10_000_000) {
                amount.setError("Βάλε ποσό από 0,01 έως 100.000 € με έως δύο δεκαδικά ψηφία.");
                amount.requestFocus();
                return;
            }
            int position = selector.getSelectedItemPosition();
            if (position < 0 || position >= methods.size()) return;
            confirm(new Request(UUID.randomUUID(), cents, methods.get(position)), data.shortfall);
        });
        page.button("Ακύρωση", this::open);
    }

    private String summary(Request request) {
        return name + "\n" + money(request.cents) + " · " + method(request.method) +
                "\nΚωδικός αιτήματος\n" + request.id;
    }

    private void confirm(Request request, long shortfall) {
        String terms = shortfall > 0 ? "Ακάλυπτο ποσό · " + money(shortfall) + "\n" + SHORTFALL
                : "Η πίστωση θα προστεθεί μετά την ταυτοποίηση και την έγκριση της πληρωμής.";
        world.confirm("Υποβολή αιτήματος;", summary(request) + "\n\n" + terms + "\n\nΗ υποβολή δεν σε χρεώνει.",
                () -> submit(request, false));
    }

    private void submit(Request request, boolean cancel) {
        screen.begin(TITLE, parent, this::open);
        if (!cancel) uncertain = request;
        screen.request(() -> {
            try {
                JSONObject body = new JSONObject().put("business_id", business.toString())
                        .put("request_id", request.id.toString());
                if (!cancel) body.put("amount_cents", request.cents).put("method", request.method);
                WorldCatalog.submit(cancel ? "/ad-top-up/cancel" : "/ad-top-up", body, page.token);
                return true;
            } catch (ClubApi.SessionExpired | ClubApi.Denied failure) {
                throw failure;
            } catch (ClubApi.InputError | ClubApi.Changed rejected) {
                return false;
            }
        }, accepted -> {
            uncertain = null;
            latest("all", !accepted ? "Το αίτημα άλλαξε ή δεν έγινε δεκτό. Έλεγξε τις κινήσεις."
                    : cancel ? "Το αίτημα ακυρώθηκε." : "Το αίτημα καταχωρίστηκε.");
        });
    }

    private void retry(AdAccount data, Request request) {
        LinearLayout card = screen.panel(WHITE);
        screen.heading(card, "Εκκρεμεί επιβεβαίωση", WHITE);
        card.addView(page.label(summary(request), 15, WHITE));
        card.addView(page.label("Δεν βρέθηκε ανοιχτό αίτημα. Έλεγξε το ιστορικό πριν δοκιμάσεις ξανά.", 15, WHITE));
        if (data.topUp && (request.method.equals("card") ? data.card : data.bank))
            card.addView(page.action("Επανάληψη με τον ίδιο κωδικό", () -> confirm(request, data.shortfall)));
        card.addView(page.action("Κλείσιμο υπενθύμισης", () -> { uncertain = null; open(); }));
    }

    private void pending(AdAccount.Deposit deposit) {
        LinearLayout card = screen.panel(GOLD);
        screen.heading(card, deposit.awaiting() ? "Αναμονή πληρωμής" : "Αναμονή έγκρισης", WHITE);
        card.addView(page.label(deposit.name() + "\n" + method(deposit.method()) + " · " +
                money(deposit.cents()) + "\nΑίτημα · " + TIME.format(deposit.requested()), 16, WHITE));
        AdFunds.reference(page, card, "Κωδικός αιτήματος", deposit.id());
        card.addView(page.action("Αντιγραφή κωδικού", () -> copy(deposit.id())));
        if (deposit.awaiting()) {
            card.addView(page.label("Χρησιμοποίησε τον κωδικό για την ταυτοποίηση της πληρωμής. " +
                    "Αν πλήρωσες ήδη, περίμενε την επιβεβαίωση.", 15, WHITE));
            card.addView(page.action("Ακύρωση αιτήματος", () -> {
                Request request = new Request(deposit.id(), deposit.cents(), deposit.method());
                world.confirm("Ακύρωση αιτήματος;", summary(request) +
                        "\n\nΑκύρωσε μόνο αν δεν έχεις πληρώσει. Η ακύρωση δεν επιστρέφει χρήματα.",
                        () -> submit(request, true));
            }));
        } else card.addView(page.label("Η πληρωμή καταγράφηκε" +
                (deposit.paid() == null ? "" : " στις " + TIME.format(deposit.paid())) +
                ". Περιμένει έγκριση πριν πιστωθεί. Μην πληρώσεις ξανά.", 15, GOLD));
    }

    private void copy(UUID request) {
        if (!page.sameAccount()) { page.finish(); return; }
        try {
            ClipData clip = ClipData.newPlainText("Κωδικός αιτήματος", request.toString());
            if (Build.VERSION.SDK_INT >= 33) {
                PersistableBundle extras = new PersistableBundle();
                extras.putBoolean(ClipDescription.EXTRA_IS_SENSITIVE, true);
                clip.getDescription().setExtras(extras);
            }
            page.getSystemService(ClipboardManager.class).setPrimaryClip(clip);
            if (Build.VERSION.SDK_INT < 33) page.message("Αντιγράφηκε ο κωδικός αιτήματος.");
        } catch (RuntimeException blocked) {
            page.message("Κράτησε πατημένο τον κωδικό για αντιγραφή.");
        }
    }

    private void filter(LinearLayout row, History history, String key, String title) {
        Button button = page.action(title, () -> latest(key, ""));
        boolean selected = key.equals(history.filter);
        button.setSelected(selected);
        button.setTextColor(selected ? INK : WHITE);
        button.setBackgroundColor(selected ? GOLD : SURFACE);
        button.setTextSize(14);
        row.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
    }

    private void timeline(AdAccount data, History history) throws Exception {
        screen.heading(page.fields, "Ιστορικό κινήσεων", WHITE);
        page.paragraph("Οι ώρες εμφανίζονται σε ώρα Κύπρου. Οι εμφανίσεις αθροίζονται ανά ημέρα και διαφήμιση.");
        LinearLayout tabs = new LinearLayout(page);
        filter(tabs, history, "all", "Όλα");
        filter(tabs, history, "payments", "Πληρωμές");
        filter(tabs, history, "spending", "Δαπάνες");
        page.fields.addView(tabs);
        if (history.newer != null) page.button("Νεότερες κινήσεις", () -> show(history.newer, ""));
        if (data.entries.isEmpty()) page.paragraph("Δεν υπάρχουν κινήσεις σε αυτή την επιλογή.");
        for (AdAccount.Entry entry : data.entries) entry(entry);
        if (data.next != null) page.button("Παλαιότερες κινήσεις",
                () -> show(new History(history.filter, data.next, history), ""));
        page.button("Ανανέωση ιστορικού", () -> latest(history.filter, ""));
    }

    private void entry(AdAccount.Entry entry) throws Exception {
        String kind = switch (entry.kind()) {
            case "top_up" -> "Προσθήκη χρημάτων";
            case "campaign_payment" -> "Πληρωμή διαφήμισης";
            case "reversal" -> "Αντιστροφή πληρωμής";
            case "spend" -> "Χρέωση εμφανίσεων";
            case "legacy_spend" -> "Διαφήμιση σταθερής τιμής";
            default -> throw new IOException();
        };
        String status = switch (entry.status()) {
            case "awaiting" -> "Αναμονή πληρωμής";
            case "received" -> "Προς έγκριση";
            case "verified" -> "Εγκρίθηκε";
            case "reversed" -> "Αντιστράφηκε";
            case "refund_pending" -> "Πληρωμή μετά την ακύρωση · αναμονή επιστροφής. Το ποσό δεν πιστώθηκε.";
            case "cancelled" -> "Ακυρώθηκε";
            case "spent" -> "Δαπάνη";
            default -> throw new IOException();
        };
        LinearLayout card = screen.panel(WHITE);
        boolean daily = entry.kind().equals("spend");
        card.addView(page.label((daily ? DATE : TIME).format(entry.occurred()), 14, WHITE));
        metric(page, card, kind, money(entry.cents()));
        String detail = status;
        if (daily) detail = number.format(entry.impressions()) +
                (entry.impressions() == 1 ? " εμφάνιση × " : " εμφανίσεις × ") + money(entry.unit());
        else if (!entry.method().equals("unknown")) detail += " · " + method(entry.method());
        card.addView(page.label(detail, 15, GOLD));

        LinearLayout refs = new LinearLayout(page);
        refs.setOrientation(LinearLayout.VERTICAL);
        if (!daily && entry.unit() != null) refs.addView(page.label(AdFunds.rate(euro, entry.unit()), 14, WHITE));
        if (entry.verified() != null) refs.addView(page.label("Έγκριση · " + TIME.format(entry.verified()), 14, WHITE));
        if (entry.request() != null) AdFunds.reference(page, refs, "Κωδικός αιτήματος", entry.request());
        if (entry.campaign() != null) AdFunds.reference(page, refs, "Κωδικός διαφήμισης", entry.campaign());
        if (entry.revision() != null) refs.addView(page.label("Έκδοση προσφοράς " + entry.revision(), 14, WHITE));
        if (refs.getChildCount() == 0) return;
        refs.setVisibility(View.GONE);
        Button expand = page.action("Λεπτομέρειες κίνησης", () -> {
            boolean visible = refs.getVisibility() == View.VISIBLE;
            refs.setVisibility(visible ? View.GONE : View.VISIBLE);
            Button toggle = (Button) card.getChildAt(card.indexOfChild(refs) - 1);
            toggle.setText(visible ? "Λεπτομέρειες κίνησης" : "Σύμπτυξη");
        });
        card.addView(expand);
        card.addView(refs);
    }
}
