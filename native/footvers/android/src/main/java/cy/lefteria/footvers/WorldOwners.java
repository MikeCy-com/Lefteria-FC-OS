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
        page.button("+ Νέα σελίδα επιχείρησης", this::create);
        if (!data.advertising && !data.listings) page.paragraph("Οι πληρωμένες προβολές δεν είναι ενεργές.");
        if (data.mine.isEmpty()) page.paragraph("Δεν έχεις δημιουργήσει σελίδα επιχείρησης.");
        for (Page item : data.mine) {
            LinearLayout card = world.card(category(item.category) + " · " + state(item.state), item.name,
                    item.address + "\n" + item.description);
            boolean canList = data.listings, canAdvertise = data.advertising;
            for (Campaign campaign : item.campaigns) {
                String type = campaign.kind.equals("listing") ? "Καταχώριση στον χάρτη" : "Διαφήμιση";
                TextView status = page.label("", 16, GOLD);
                card.addView(status);
                updateStatus(status, type, campaign, data.clock);
                String total = campaign.cents == null ? "Χωρίς τιμή" : euro.format(BigDecimal.valueOf(campaign.cents, 2));
                String expiry = campaign.expiry == null ? "" : " · Λήξη " + local(campaign.expiry);
                card.addView(page.label(campaign.copy + "\n" + campaign.days + " ημ. · " + total + expiry, 15, WHITE));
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
                if (canList) card.addView(page.action("Προβολή στον χάρτη", () -> quote(item, "listing")));
                if (canAdvertise) card.addView(page.action("Νέα διαφήμιση", () -> quote(item, "ad")));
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
        page.confirm(title + "\n" + warning, () ->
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
        page.page("Νέα σελίδα", this::refresh);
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
            page.confirm(title + " · " + street + "\n" + lat + ", " + lon + "\nΥποβολή για έλεγχο;", () ->
                    world.submit("/businesses", () -> new JSONObject().put("id", id.toString())
                            .put("name", title).put("address", street).put("description", about).put("category", kind)
                            .put("latitude", lat).put("longitude", lon), "Η σελίδα υποβλήθηκε για έλεγχο.", 2));
        });
    }

    private void quote(Page item, String kind) {
        page.page(kind.equals("listing") ? "Χάρτης" : "Διαφήμιση", this::refresh);
        world.heading(item.name);
        page.paragraph("Ζήτησε προσφορά χωρίς χρέωση. Θα δεις τη συνολική τιμή στην ενότητα «Σελίδες».");
        EditText copy = page.input("Κείμενο προβολής", "", 200);
        EditText days = page.input("Ημέρες προβολής (1–90)", "7", 2);
        days.setInputType(InputType.TYPE_CLASS_NUMBER);
        UUID id = UUID.randomUUID();
        page.button("Ζήτησε προσφορά", () -> {
            String body = text(copy).replace('\n', ' ');
            int duration;
            try { duration = Integer.parseInt(text(days)); }
            catch (NumberFormatException invalid) { page.message("Συμπλήρωσε τη διάρκεια σε ημέρες."); return; }
            if (body.isEmpty() || duration < 1 || duration > 90) {
                page.message("Γράψε κείμενο και διάλεξε διάρκεια από 1 έως 90 ημέρες."); return;
            }
            page.confirm("Υποβολή αιτήματος για " + item.name + " · " + duration + " ημ.;", () ->
                    world.submit("/campaigns", () -> new JSONObject().put("id", id.toString())
                            .put("business_id", item.id.toString()).put("kind", kind).put("copy", body).put("days", duration),
                            "Το αίτημα προσφοράς καταχωρίστηκε.", 2));
        });
    }
}
