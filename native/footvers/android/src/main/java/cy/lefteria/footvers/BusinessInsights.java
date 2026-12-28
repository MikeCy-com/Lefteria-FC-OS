package cy.lefteria.footvers;

import android.graphics.Typeface;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.math.BigDecimal;
import java.text.NumberFormat;
import java.util.Currency;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.GREEK;

/** Owner aggregates only. Never infer unique reach by summing per-item counters. */
final class BusinessInsights {
    private static final int[] PERIODS = {7, 30, 90, 0};
    private static final String[] TABS = {"Σελίδα", "Αναρτήσεις", "Διαφημίσεις"};
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final UUID business;
    private final Runnable parent;
    private final NumberFormat euro = NumberFormat.getCurrencyInstance(GREEK);
    private final NumberFormat integer = NumberFormat.getIntegerInstance(GREEK);
    private final NumberFormat percent = NumberFormat.getPercentInstance(GREEK);

    BusinessInsights(CommunityActivity page, UUID business, Runnable parent) {
        this.page = page;
        this.business = business;
        this.parent = parent;
        screen = new ProfilePages(page);
        euro.setCurrency(Currency.getInstance("EUR"));
        percent.setMaximumFractionDigits(2);
    }

    void open() { show(30, 0, 0); }

    private void show(int days, int offset, int tab) {
        Runnable reload = () -> show(days, offset, tab);
        screen.begin("Στατιστικά", parent, reload);
        screen.request(() -> ClubApi.json(WorldCatalog.PATH + "/insights", "POST",
                new JSONObject().put("business_id", business.toString()).put("days", days)
                        .put("offset", offset), page.token), data -> {
            if (!business.equals(PostComments.uuid(data.get("business_id"))) || count(data, "days") != days)
                throw new ClubApi.Denied();
            String name = data.getString("name");
            screen.heading(page.fields, name, WHITE);
            page.paragraph("Ακόλουθοι τώρα · " + integer.format(count(data, "followers")));
            page.fields.addView(page.label("Περίοδος", 14, GOLD));
            for (int i = 0; i < PERIODS.length; i += 2) {
                LinearLayout period = new LinearLayout(page);
                for (int j = i; j < i + 2; j++) {
                    int value = PERIODS[j];
                    choice(period, value == 0 ? "Από την αρχή" : value + " ημέρες",
                            days == value, () -> show(value, 0, tab));
                }
                page.fields.addView(period);
            }
            LinearLayout sections = new LinearLayout(page);
            for (int i = 0; i < TABS.length; i++) {
                int target = i;
                choice(sections, TABS[i], i == tab, () -> show(days, 0, target));
            }
            page.fields.addView(sections);
            if (tab == 0) {
                LinearLayout totals = screen.panel(GOLD);
                screen.heading(totals, "Σύνολα περιόδου", WHITE);
                JSONObject numbers = data.getJSONObject("totals");
                summary(totals, numbers, count(numbers, "spend_cents"));
                breakdown(totals, numbers);
            } else {
                JSONArray rows = data.getJSONArray(tab == 1 ? "posts" : "ads");
                if (rows.length() > 20) throw new IOException();
                if (offset > 0) page.button("Προηγούμενα", () -> show(days, offset - 20, tab));
                if (rows.length() == 0) page.paragraph("Δεν υπάρχουν στοιχεία σε αυτή τη σελίδα.");
                for (int i = 0; i < rows.length(); i++) row(rows.getJSONObject(i), tab, name, reload);
                int next = BusinessPosts.next(data, offset);
                if (next >= 0) page.button("Επόμενα", () -> show(days, next, tab));
            }
            page.paragraph("Οι αποστολές μετρούν παραδόσεις από τον διακομιστή. " +
                    "Οι εμφανίσεις μετρούν προβολές στην οθόνη. Το ποσοστό κλικ υπολογίζεται ανά εμφάνιση. " +
                    "Η αχρησιμοποίητη πίστωση δεν υπολογίζεται ως δαπάνη.");
            page.button("Ανανέωση", reload);
        });
    }

    private void choice(LinearLayout row, String label, boolean selected, Runnable action) {
        Button button = page.action(label, action);
        button.setSelected(selected);
        button.setTextColor(selected ? INK : WHITE);
        button.setBackgroundColor(selected ? GOLD : SURFACE);
        button.setTextSize(14);
        row.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
    }

    private void row(JSONObject item, int tab, String name, Runnable reload) throws Exception {
        String kind = item.getString("kind");
        if ((tab == 1) != "post".equals(kind)) throw new IOException();
        String type = switch (kind) {
            case "post" -> "Ανάρτηση";
            case "boost" -> "Προωθημένη ανάρτηση";
            case "ad" -> "Διαφήμιση";
            case "listing" -> "Καταχώριση στον χάρτη";
            default -> throw new IOException();
        };
        UUID id = PostComments.uuid(item.get("id"));
        String reference = id.toString().substring(0, 8);
        LinearLayout panel = screen.panel(WHITE);
        panel.addView(page.label(type + " · " + WorldCatalog.state(item.getString("state"))
                + " · " + reference, 14, GOLD));
        String title = item.getString("label");
        if (!title.trim().isEmpty()) screen.heading(panel, title, WHITE);
        JSONObject numbers = item.getJSONObject("metrics");
        summary(panel, numbers, count(item, "spend_cents"));
        if ("ad".equals(kind) || "boost".equals(kind)) {
            panel.addView(page.action("Συνολική απόδοση και διαχείριση",
                    () -> new AdManagement(page, business, name, id, reload).open(null)));
        }
        LinearLayout extra = new LinearLayout(page);
        extra.setOrientation(LinearLayout.VERTICAL);
        extra.setVisibility(View.GONE);
        panel.addView(extra);
        Button expand = page.action("Όλες οι μετρήσεις", () -> {
            boolean open = extra.getVisibility() == View.VISIBLE;
            if (!open && extra.getChildCount() == 0) {
                try { breakdown(extra, numbers); }
                catch (Exception malformed) { screen.unavailable(malformed); return; }
            }
            extra.setVisibility(open ? View.GONE : View.VISIBLE);
            Button button = (Button) panel.getChildAt(panel.getChildCount() - 1);
            button.setText(open ? "Όλες οι μετρήσεις" : "Σύμπτυξη");
        });
        panel.addView(expand);
    }

    private void summary(LinearLayout panel, JSONObject data, long cents) throws Exception {
        long impressions = count(data, "impressions"), clicks = count(data, "clicks");
        metric(panel, "Εμφανίσεις", integer.format(impressions));
        metric(panel, "Μοναδικά άτομα", integer.format(count(data, "reach")));
        metric(panel, "Κλικ", integer.format(clicks));
        metric(panel, "Ποσοστό κλικ", impressions == 0 ? "—" : percent.format((double) clicks / impressions));
        metric(panel, "Επιβεβαιωμένη δαπάνη", euro.format(BigDecimal.valueOf(cents, 2)));
    }

    private void breakdown(LinearLayout panel, JSONObject data) throws Exception {
        metric(panel, "Επισκέψεις", integer.format(count(data, "visits")));
        metric(panel, "Μου αρέσει", integer.format(count(data, "likes")));
        metric(panel, "Σχόλια", integer.format(count(data, "comments")));
        metric(panel, "Αποθηκεύσεις", integer.format(count(data, "saves")));
        metric(panel, "Αναδημοσιεύσεις", integer.format(count(data, "reposts")));
        metric(panel, "Κοινοποιήσεις", integer.format(count(data, "shares")));
        metric(panel, "Νέοι ακόλουθοι", integer.format(count(data, "follows")));
        metric(panel, "Διακοπές ακολούθησης", integer.format(count(data, "unfollows")));
        metric(panel, "Αποστολές σε ροή και χάρτη", integer.format(count(data, "served")));
    }

    static long count(JSONObject data, String key) throws Exception {
        Object value = data.get(key);
        if (!(value instanceof Integer || value instanceof Long) || ((Number) value).longValue() < 0)
            throw new IOException();
        return ((Number) value).longValue();
    }

    private void metric(LinearLayout parent, String label, String value) {
        metric(page, parent, label, value);
    }

    static void metric(CommunityActivity page, LinearLayout parent, String label, String value) {
        LinearLayout row = new LinearLayout(page);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.addView(page.label(label, 15, WHITE), new LinearLayout.LayoutParams(0, -2, 1.4f));
        TextView amount = page.label(value, 16, GOLD);
        amount.setTypeface(Typeface.DEFAULT_BOLD);
        amount.setGravity(Gravity.END);
        row.addView(amount, new LinearLayout.LayoutParams(0, -2, 1));
        row.setContentDescription(label + " · " + value);
        row.setScreenReaderFocusable(true);
        parent.addView(row);
    }
}
