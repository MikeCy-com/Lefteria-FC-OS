package cy.lefteria.footvers;

import android.text.InputType;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONObject;

import java.math.BigDecimal;
import java.text.NumberFormat;
import java.util.Currency;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.*;

/** An owner can request or withdraw a placement. A quote never grants a paid listing. */
final class WorldOwners {
    static final String REQUIREMENTS = "Για τη δημιουργία, τη δημοσίευση και την προώθηση επιχείρησης χρειάζεσαι " +
            "ενεργή συνδρομή στο ενισχυμένο προφίλ και επιβεβαιωμένη ηλικία τουλάχιστον 19 ετών. " +
            "Η δωρεάν παροχή για παίκτες δεν αρκεί.";
    private static final String[] CATEGORIES = {"cafe", "restaurant", "sport", "other"};
    private final World world;
    private final CommunityActivity page;
    private final NumberFormat euro = NumberFormat.getCurrencyInstance(GREEK);

    WorldOwners(World world) {
        this.world = world;
        page = world.page;
        euro.setCurrency(Currency.getInstance("EUR"));
    }

    private void refresh() { world.show(2, ""); }

    void render(WorldCatalog data) {
        world.heading("Οι σελίδες μου");
        if (data.canCreateBusiness) page.button("+ Νέα σελίδα επιχείρησης", this::create);
        else page.paragraph(REQUIREMENTS);
        if (!data.advertising && !data.listings) page.paragraph("Οι πληρωμένες προβολές δεν είναι ενεργές.");
        if (data.mine.isEmpty()) page.paragraph("Δεν έχεις δημιουργήσει σελίδα επιχείρησης.");
        for (Page item : data.mine) {
            LinearLayout card = world.card(category(item.category) + " · " + state(item.state), item.name,
                    item.address + "\n" + item.description);
            boolean canList = data.canCreateBusiness && data.listings;
            boolean canAdvertise = data.canCreateBusiness && data.advertising;
            card.addView(page.action("Στατιστικά σελίδας",
                    () -> new BusinessInsights(page, item.id, this::refresh).open()));
            for (Campaign campaign : item.campaigns) {
                String type = campaign.post != null ? "Προώθηση ανάρτησης" :
                        campaign.kind.equals("listing") ? "Καταχώριση στον χάρτη" : "Διαφήμιση";
                TextView status = page.label("", 16, GOLD);
                card.addView(status);
                updateStatus(status, type, campaign, data.clock);
                String total = campaign.cents == null ? "Χωρίς τιμή" : euro.format(BigDecimal.valueOf(campaign.cents, 2));
                String expiry = campaign.expiry == null ? "" : " · Λήξη " + local(campaign.expiry);
                card.addView(page.label(campaign.copy + "\n" + campaign.days + " ημ. · " + total + expiry, 15, WHITE));
                if (campaign.budget != null) card.addView(page.label("Συνολικό όριο δαπάνης · "
                        + euro.format(BigDecimal.valueOf(campaign.budget, 2)), 15, WHITE));
                if (campaign.post != null) card.addView(page.label("Ανάρτηση " + campaign.post.toString().substring(0, 8)
                        + " · Έκδοση " + campaign.postRevision, 14, GOLD));
                if (campaign.state.equals("quoted")) {
                    card.addView(page.label("Η τιμή καλύπτει όλη τη διάρκεια. Η προβολή ξεκινά μόνο αφού επαληθευτεί η εξόφληση αυτής της προσφοράς. Δεν γίνεται χρέωση στην εφαρμογή.\nΚωδικός αιτήματος · " + campaign.id + " · Έκδοση " + campaign.revision, 14, WHITE));
                }
                if (campaign.open(data.clock.current())) {
                    if (campaign.kind.equals("listing")) canList = false;
                    if (campaign.kind.equals("ad")) canAdvertise = false;
                    card.addView(page.action("Απόσυρση προβολής",
                            () -> revoke(campaign.id, campaign.revision, false, item.name + " · " + type)));
                }
            }
            if (item.state.equals("approved")) {
                card.addView(page.action("Ορατότητα στον κατάλογο",
                        () -> new ProfilePages(page).business(item.id, this::refresh)));
                card.addView(page.action(canAdvertise ? "Αναρτήσεις και προώθηση" : "Αναρτήσεις σελίδας",
                        () -> new BusinessPosts(page, item.id, this::refresh).open(false)));
                if (canList) card.addView(page.action("Προβολή στον χάρτη",
                        () -> quote(item.id, item.name, "listing", null, this::refresh)));
                if (canAdvertise) card.addView(page.action("Νέα διαφήμιση",
                        () -> quote(item.id, item.name, "ad", null, this::refresh)));
            }
            if (item.state.equals("approved") || item.state.equals("pending")) {
                card.addView(page.action("Απόσυρση σελίδας", () -> revoke(item.id, item.revision, true, item.name)));
            }
        }
    }

    // Keep the owner's private record and withdrawal controls available even
    // when the commercial delivery window ends. Only the live status expires.
    private void updateStatus(TextView view, String type, Campaign campaign, Clock clock) {
        String status = state(campaign.state);
        if (campaign.state.equals("active")) {
            if (!campaign.current(clock.current())) status = state("expired");
            else if (!campaign.sponsored) status = "Σε παύση";
            else if (!clock.paid()) status = "Χρειάζεται ανανέωση";
            else {
                long remaining = Math.min(clock.deliveryRemaining(),
                        java.time.Duration.between(clock.current(), campaign.expiry).toMillis());
                page.timer.postDelayed(() -> updateStatus(view, type, campaign, clock), Math.max(1, remaining));
            }
        }
        view.setText(type + " · " + status);
    }

    private void revoke(UUID id, int revision, boolean business, String title) {
        String warning = business ? "Απόσυρση της σελίδας, των προβολών και των συναντήσεων;"
                : "Απόσυρση της προβολής; Οι συναντήσεις σε ενεργή καταχώριση ακυρώνονται.";
        world.confirm(title + "\n" + warning, () ->
                world.submit("/withdraw", () -> new JSONObject().put("id", id.toString()).put("revision", revision)
                        .put("target", business ? "business" : "campaign"), "Η απόσυρση επιβεβαιώθηκε.", 2));
    }

    private static String text(EditText field) { return field.getText().toString().trim(); }
    private static double number(EditText field) {
        try { return Double.parseDouble(text(field).replace(',', '.')); }
        catch (NumberFormatException invalid) { return Double.NaN; }
    }

    private EditText coordinate(String title) {
        EditText field = page.input(title, "", 18);
        field.setInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_SIGNED | InputType.TYPE_NUMBER_FLAG_DECIMAL);
        return field;
    }

    private void create() {
        new ProfilePages(page).begin("Νέα σελίδα", this::refresh, this::refresh);
        page.paragraph("Συμπλήρωσε μόνο τα δημόσια στοιχεία της επιχείρησης. Η σελίδα ελέγχεται πριν ζητήσεις προβολή.");
        EditText name = page.input("Επωνυμία", "", 80);
        String[] labels = new String[CATEGORIES.length];
        for (int i = 0; i < labels.length; i++) labels[i] = category(CATEGORIES[i]);
        Spinner category = world.choice("Κατηγορία", labels);
        EditText address = page.input("Διεύθυνση και πόλη", "", 180);
        EditText description = page.input("Περιγραφή", "", 400);
        page.paragraph("Βάλε τις συντεταγμένες του χώρου. Η θέση της συσκευής σου παραμένει ιδιωτική.");
        EditText latitude = coordinate("Γεωγραφικό πλάτος (−90 έως 90)");
        EditText longitude = coordinate("Γεωγραφικό μήκος (−180 έως 180)");
        CheckBox owner = page.option("Έχω δικαίωμα εκπροσώπησης της επιχείρησης.", false);
        UUID id = UUID.randomUUID();
        page.button("Αποστολή για έλεγχο", () -> {
            String title = text(name), street = text(address).replace('\n', ' '), about = text(description).replace('\n', ' ');
            String kind = CATEGORIES[category.getSelectedItemPosition()];
            double lat = number(latitude), lon = number(longitude);
            if (title.length() < 2 || street.length() < 3 || about.isEmpty() || !coordinates(lat, lon)) {
                page.message("Έλεγξε την επωνυμία, την περιγραφή, τη διεύθυνση και τις δύο συντεταγμένες."); return;
            }
            if (!owner.isChecked()) { page.message("Επιβεβαίωσε το δικαίωμα εκπροσώπησης."); return; }
            world.confirm(title + " · " + street + "\n" + lat + ", " + lon + "\nΥποβολή για έλεγχο;", () ->
                    world.submit("/businesses", () -> new JSONObject().put("id", id.toString())
                            .put("name", title).put("address", street).put("description", about).put("category", kind)
                            .put("latitude", lat).put("longitude", lon), "Η σελίδα υποβλήθηκε για έλεγχο.", 2));
        });
    }

    private static int budget(EditText amount) {
        String value = text(amount).replace(',', '.');
        if (!value.matches("[0-9]{1,6}([.][0-9]{1,2})?")) return -1;
        return new BigDecimal(value).movePointRight(2).intValueExact();
    }

    void quote(UUID business, String name, String kind, ClubApi.Card post, Runnable back) {
        boolean listing = kind.equals("listing");
        String title = listing ? "Χάρτης" : post == null ? "Διαφήμιση" : "Προώθηση ανάρτησης";
        new ProfilePages(page).begin(title, back, back);
        world.heading(name);
        if (post != null) {
            page.paragraph(post.body.trim().isEmpty() ? "Ανάρτηση με πολυμέσα" : post.body);
            page.paragraph("Έκδοση " + post.revision + " · Η προώθηση αφορά μόνο αυτή την έκδοση.");
        }
        page.paragraph("Η προσφορά χρειάζεται έγκριση και επιβεβαιωμένη εξόφληση. Η υποβολή δεν σε χρεώνει.");
        EditText copy = post == null ? page.input("Κείμενο προβολής", "", 200) : null;
        EditText days = page.input("Ημέρες προβολής (1–90)", "7", 2);
        days.setInputType(InputType.TYPE_CLASS_NUMBER);
        EditText amount = listing ? null : page.input("Συνολικός προϋπολογισμός (€)", "", 9);
        if (!listing) {
            amount.setInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_DECIMAL);
            page.paragraph("Το ποσό καλύπτει όλη την περίοδο. Μπορείς να έχεις μία διαφήμιση ή προώθηση σε εξέλιξη ανά σελίδα.");
        }
        UUID id = UUID.randomUUID();
        page.button("Ζήτησε προσφορά", () -> {
            String body = copy == null ? "" : text(copy).replace('\n', ' ');
            int duration;
            try { duration = Integer.parseInt(text(days)); }
            catch (NumberFormatException invalid) { days.setError("Συμπλήρωσε τη διάρκεια σε ημέρες."); return; }
            if (duration < 1 || duration > 90) { days.setError("Διάλεξε διάρκεια από 1 έως 90 ημέρες."); return; }
            if (copy != null && body.isEmpty()) { copy.setError("Γράψε το κείμενο προβολής."); return; }
            int cents = listing ? 0 : budget(amount);
            if (!listing && (cents < 1 || cents > 10_000_000)) {
                amount.setError("Βάλε ποσό από 0,01 έως 100.000 € με έως δύο δεκαδικά ψηφία."); return;
            }
            String price = listing ? "" : " · έως " + euro.format(BigDecimal.valueOf(cents, 2));
            world.confirm("Υποβολή για " + name + " · " + duration + " ημ." + price + " χωρίς χρέωση;", () ->
                    world.submit(post == null ? "/campaigns" : "/boost", () -> {
                        JSONObject request = new JSONObject().put("id", id.toString())
                                .put("business_id", business.toString()).put("days", duration);
                        if (!listing) request.put("budget_cents", cents);
                        if (post != null) return request.put("post_id", post.id).put("revision", post.revision);
                        return request.put("kind", kind).put("copy", body);
                    }, "Το αίτημα προσφοράς καταχωρίστηκε.", 2));
        });
        page.button("Ακύρωση", back);
    }
}
