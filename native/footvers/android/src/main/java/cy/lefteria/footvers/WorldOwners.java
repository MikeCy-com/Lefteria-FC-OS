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
            boolean canAdvertise = data.canCreateBusiness && data.advertising && !item.balance.held()
                    && item.campaigns.stream().noneMatch(entry -> entry.kind.equals("ad") && entry.open(data.clock.current()));
            item.balance.show(page, card, euro);
            card.addView(page.action(AdWallet.LINK, () -> new AdWallet(page, item.id, item.name, this::refresh).open()));
            if (item.state.equals("approved") && canAdvertise) {
                if (item.newUnit > 0) card.addView(page.label("Νέες διαφημίσεις · " + AdFunds.rate(euro, item.newUnit), 14, GOLD));
                card.addView(page.action("Νέα διαφήμιση", () -> quote(item.id, item.name, "ad", null, this::refresh, item.newUnit)));
                card.addView(page.action("Αναρτήσεις και προώθηση",
                        () -> new BusinessPosts(page, item.id, this::refresh).open(false)));
            }
            card.addView(page.action("Στατιστικά σελίδας",
                    () -> new BusinessInsights(page, item.id, this::refresh).open()));
            for (Campaign campaign : item.campaigns) {
                String type = campaign.post != null ? "Προώθηση ανάρτησης" :
                        campaign.kind.equals("listing") ? "Καταχώριση στον χάρτη" : "Διαφήμιση";
                TextView status = page.label("", 16, GOLD);
                card.addView(status);
                updateStatus(status, type, campaign, data.clock, item.balance.held());
                String expiry = campaign.expiry == null ? "" : " · Λήξη " + local(campaign.expiry);
                if (campaign.allocation != null) {
                    card.addView(page.label(campaign.copy + "\n" + campaign.days + " ημ." + expiry, 15, WHITE));
                    campaign.allocation.show(page, card, euro, campaign.budget, campaign.fundingReceived, campaign.unit);
                } else {
                    String total = campaign.cents == null ? "Χωρίς τιμή" : AdFunds.money(euro, campaign.cents);
                    String legacy = campaign.kind.equals("ad") && campaign.cents != null ? "Σταθερή τιμή · " : "";
                    card.addView(page.label(campaign.copy + "\n" + campaign.days + " ημ. · " + legacy + total + expiry, 15, WHITE));
                    if (campaign.budget != null) card.addView(page.label("Συνολικό όριο δαπάνης · "
                            + AdFunds.money(euro, campaign.budget), 15, WHITE));
                }
                if (campaign.kind.equals("ad")) card.addView(page.label("Κοινό · " +
                        (campaign.audience == null ? "Χωρίς φίλτρα" : campaign.audience.describe()), 15, WHITE));
                if (campaign.post != null) card.addView(page.label("Ανάρτηση " + campaign.post.toString().substring(0, 8)
                        + " · Έκδοση " + campaign.postRevision, 14, GOLD));
                if (campaign.state.equals("quoted") && campaign.allocation == null) {
                    card.addView(page.label("Η τιμή καλύπτει όλη τη διάρκεια. Η προβολή ξεκινά μόνο αφού επαληθευτεί η εξόφληση αυτής της προσφοράς. Δεν γίνεται χρέωση στην εφαρμογή.", 14, WHITE));
                }
                if (campaign.state.equals("quoted") || campaign.allocation != null && campaign.allocation.due() > 0
                        && campaign.current(data.clock.current()))
                    AdFunds.showQuoteReference(page, card, campaign.id, campaign.revision);
                boolean open = campaign.open(data.clock.current());
                if (campaign.kind.equals("ad")) {
                    Runnable fallback = open && !data.canCreateBusiness ? () -> withdrawAd(item, campaign) : null;
                    card.addView(page.action("Απόδοση και διαχείριση",
                            () -> new AdManagement(page, item.id, item.name, campaign.id, this::refresh).open(fallback)));
                } else if (open) {
                    canList = false;
                    card.addView(page.action("Απόσυρση προβολής",
                            () -> revoke(campaign.id, campaign.revision, false, item.name + " · " + type)));
                }
            }
            if (item.state.equals("approved")) {
                card.addView(page.action("Ορατότητα στον κατάλογο",
                        () -> new ProfilePages(page).business(item.id, this::refresh)));
                if (!canAdvertise) card.addView(page.action("Αναρτήσεις σελίδας",
                        () -> new BusinessPosts(page, item.id, this::refresh).open(false)));
                if (canList) card.addView(page.action("Προβολή στον χάρτη",
                        () -> quote(item.id, item.name, "listing", null, this::refresh)));
            }
            if (item.state.equals("approved") || item.state.equals("pending")) {
                card.addView(page.action("Απόσυρση σελίδας", () -> revoke(item.id, item.revision, true, item.name)));
            }
        }
    }

    // Keep the owner's private record and withdrawal controls available even
    // when the commercial delivery window ends. Only the live status expires.
    private void updateStatus(TextView view, String type, Campaign campaign, Clock clock, boolean held) {
        String status = state(campaign.state);
        if (campaign.state.equals("quoted") && campaign.allocation != null)
            status = campaign.fundingReceived || campaign.allocation.due() == 0 ? "Προς έγκριση" : "Αναμονή χρηματοδότησης";
        if (campaign.state.equals("active")) {
            if (!campaign.current(clock.current())) status = state("expired");
            else if (campaign.ownerPaused) status = "Σε παύση από εσένα";
            else if (campaign.allocation != null && held) status = "Πίστωση υπό έλεγχο";
            else if (campaign.allocation != null && campaign.allocation.exhausted()) status = state("exhausted");
            else if (campaign.allocation != null && campaign.allocation.reserved() < Math.max(1, campaign.unit))
                status = campaign.fundingReceived ? "Αναμονή έγκρισης" : state("unfunded");
            else if (!campaign.sponsored) status = campaign.kind.equals("ad") ? "Προσωρινά σε αναστολή" : "Σε παύση";
            else if (!clock.paid()) status = "Χρειάζεται ανανέωση";
            else {
                long remaining = Math.min(clock.deliveryRemaining(),
                        java.time.Duration.between(clock.current(), campaign.expiry).toMillis());
                page.timer.postDelayed(() -> updateStatus(view, type, campaign, clock, held), Math.max(1, remaining));
            }
        }
        view.setText(type + " · " + status);
    }

    private void withdrawAd(Page item, Campaign campaign) {
        String warning = campaign.allocation == null ? "Η διαφήμιση σταματά οριστικά. Η σταθερή τιμή δεν επιστρέφεται."
                : campaign.allocation.stopNotice(euro, item.balance.held());
        world.confirm("Οριστική απόσυρση;", item.name + "\n" + campaign.copy + "\n\n" + warning,
                () -> world.submit("/withdraw", () -> new JSONObject().put("id", campaign.id.toString())
                        .put("revision", campaign.revision).put("target", "campaign"), "Η διαφήμιση αποσύρθηκε.", 2));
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

    static int budget(EditText amount) {
        String value = text(amount).replace(',', '.');
        if (!value.matches("[0-9]{1,6}([.][0-9]{1,2})?")) return -1;
        return new BigDecimal(value).movePointRight(2).intValueExact();
    }

    static int duration(EditText days) {
        try {
            int value = Integer.parseInt(text(days));
            if (value >= 1 && value <= 90) return value;
        } catch (NumberFormatException ignored) {}
        days.setError("Διάλεξε διάρκεια από 1 έως 90 ημέρες.");
        days.requestFocus();
        return 0;
    }

    void quote(UUID business, String name, String kind, ClubApi.Card post, Runnable back) {
        quote(business, name, kind, post, back, 0);
    }

    private void quote(UUID business, String name, String kind, ClubApi.Card post, Runnable back, long unit) {
        boolean listing = kind.equals("listing");
        String title = listing ? "Χάρτης" : post == null ? "Διαφήμιση" : "Προώθηση ανάρτησης";
        ProfilePages screen = new ProfilePages(page);
        screen.begin(title, back, back);
        if (!listing && unit == 0) {
            screen.request(() -> AdAccount.load(business, "spending", null, page.token), account -> {
                if (account.balance.held()) {
                    account.balance.show(page, screen.panel(GOLD), euro);
                    page.button(AdWallet.LINK, () -> new AdWallet(page, business, name, back).open());
                } else quote(business, name, kind, post, back, account.price);
            });
            return;
        }
        world.heading(name);
        if (post != null) {
            page.paragraph(post.body.trim().isEmpty() ? "Ανάρτηση με πολυμέσα" : post.body);
            page.paragraph("Έκδοση " + post.revision + " · Η προώθηση αφορά μόνο αυτή την έκδοση.");
        }
        page.paragraph(listing ? "Η προσφορά χρειάζεται έγκριση και επιβεβαιωμένη εξόφληση. Η υποβολή δεν σε χρεώνει."
                : "Η διαφήμιση χρειάζεται έγκριση. Χρησιμοποιείται πρώτα η διαθέσιμη πίστωση της σελίδας. Η υποβολή δεν σε χρεώνει.");
        EditText copy = post == null ? page.input("Κείμενο προβολής", "", 200) : null;
        EditText days = page.input("Ημέρες προβολής (1–90)", "7", 2);
        days.setInputType(InputType.TYPE_CLASS_NUMBER);
        if (!listing) {
            new AdReach(world, screen, business, name, post, copy, days, euro, unit).render();
        } else {
            UUID id = UUID.randomUUID();
            page.button("Ζήτησε προσφορά", () -> {
                String body = text(copy).replace('\n', ' ');
                int duration = duration(days);
                if (duration == 0) return;
                if (body.isEmpty()) { copy.setError("Γράψε το κείμενο προβολής."); return; }
                world.confirm("Υποβολή για " + name + " · " + duration + " ημ. χωρίς χρέωση;", () ->
                        world.submit("/campaigns", () -> new JSONObject().put("id", id.toString())
                                .put("business_id", business.toString()).put("days", duration)
                                .put("kind", "listing").put("copy", body),
                                "Το αίτημα προσφοράς καταχωρίστηκε.", 2));
            });
        }
        page.button("Ακύρωση", back);
    }
}
