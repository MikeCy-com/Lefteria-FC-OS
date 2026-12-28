package cy.lefteria.footvers;

import android.graphics.Typeface;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.IOException;
import java.math.BigDecimal;
import java.text.NumberFormat;
import java.util.UUID;

import static cy.lefteria.footvers.BusinessInsights.count;
import static cy.lefteria.footvers.BusinessInsights.metric;
import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** Server amounts in EUR cents. A campaign limit, page credit, reserve and confirmed costs are distinct. */
final class AdFunds {
    private AdFunds() {}

    static String money(NumberFormat euro, long cents) {
        return euro.format(BigDecimal.valueOf(cents, 2));
    }

    static boolean flag(JSONObject data, String field) throws Exception {
        if (!data.has(field)) return false;
        if (!(data.get(field) instanceof Boolean value)) throw new IOException();
        return value;
    }

    static long unit(JSONObject data) throws Exception {
        long cents = count(data, "unit_cost_cents");
        if (cents < 1 || cents > 10_000_000) throw new IOException();
        return cents;
    }

    static String rate(NumberFormat euro, long unit) {
        return money(euro, unit) + " ανά επιβεβαιωμένη χορηγούμενη εμφάνιση.";
    }

    static void showQuoteReference(CommunityActivity page, LinearLayout card, UUID campaign, int revision) {
        reference(page, card, "Κωδικός αιτήματος · Έκδοση προσφοράς " + revision, campaign);
    }

    static void reference(CommunityActivity page, LinearLayout card, String title, UUID id) {
        card.addView(page.label(title, 14, GOLD));
        TextView reference = page.label(id.toString(), 14, WHITE);
        reference.setTypeface(Typeface.MONOSPACE);
        reference.setTextIsSelectable(true);
        card.addView(reference);
    }

    record Balance(Long available, boolean held) {
        static Balance read(JSONObject data) throws Exception {
            return new Balance(data.isNull("available_cents") ? null : count(data, "available_cents"),
                    flag(data, "funds_held"));
        }

        void show(CommunityActivity page, LinearLayout card, NumberFormat euro) {
            if (available != null)
                metric(page, card, held ? "Πίστωση υπό έλεγχο" : "Διαθέσιμη πίστωση σελίδας", money(euro, available));
            if (held) card.addView(page.label("Οι πιστώσεις της σελίδας ελέγχονται. Δεν μπορούν να χρησιμοποιηθούν μέχρι να ολοκληρωθεί ο έλεγχος.", 15, GOLD));
            else if (available != null && available > 0) card.addView(page.label(
                    "Η πίστωση χρησιμοποιείται για διαφημίσεις και προωθήσεις μόνο αυτής της σελίδας.", 14, WHITE));
        }
    }

    record Allocation(long spent, long reserved, long due) {
        static Allocation read(JSONObject data, Integer budget) throws Exception {
            long spent = count(data, "spend_cents");
            long reserved = count(data, "reserved_cents");
            long due = count(data, "funding_due_cents");
            if (budget == null || spent > budget || reserved > budget - spent || due > budget - spent - reserved)
                throw new IOException();
            return new Allocation(spent, reserved, due);
        }

        boolean exhausted() { return reserved == 0 && due == 0; }

        void show(CommunityActivity page, LinearLayout card, NumberFormat euro, int budget, boolean pending, long unit) {
            metric(page, card, "Συνολικό όριο", money(euro, budget));
            metric(page, card, "Πραγματική δαπάνη", money(euro, spent));
            metric(page, card, "Δεσμευμένο υπόλοιπο", money(euro, reserved));
            metric(page, card, pending ? "Προς έγκριση" : "Ποσό προς κάλυψη", money(euro, due));
            if (unit > 0) {
                card.addView(page.label("Σταθερή τιμή · " + rate(euro, unit), 14, GOLD));
                long spare = budget - spent - reserved;
                if (due == 0 && spare > 0 && spare < unit)
                    card.addView(page.label("Αδέσμευτο ποσό · " + money(euro, spare) +
                            ". Δεν αρκεί για άλλη εμφάνιση και παραμένει στην πίστωση της σελίδας.", 14, WHITE));
            }
            if (pending) card.addView(page.label("Η χρηματοδότηση περιμένει έγκριση. Μην καταβάλεις ξανά το ποσό.", 14, GOLD));
            else if (due > 0 && reserved > 0) card.addView(page.label(
                    "Μέχρι να επιβεβαιωθεί και να εγκριθεί το πρόσθετο ποσό, η προβολή περιορίζεται στο δεσμευμένο υπόλοιπο.", 14, WHITE));
        }

        String stopNotice(NumberFormat euro, boolean held) {
            String amount = reserved == 0 ? "" : "Δεσμευμένα στην τελευταία ενημέρωση · " + money(euro, reserved) + "\n";
            return amount + "Η διακοπή είναι οριστική. Το ποσό που θα απομείνει αδιάθετο επιστρέφει ως πίστωση " +
                    "για διαφημίσεις της ίδιας σελίδας. Δεν επιστρέφονται μετρητά." +
                    (held ? " Η πίστωση θα παραμείνει σε έλεγχο." : "");
        }
    }

    record Preview(long spent, long credit, long due, long unit) {
        static Preview read(JSONObject data, int cap, boolean editing) throws Exception {
            long spent = count(data, "spend_cents");
            long credit = count(data, "credit_cents");
            long due = count(data, "funding_due_cents");
            if ((!editing && spent != 0) || spent > cap || credit > cap - spent || due != cap - spent - credit)
                throw new IOException();
            return new Preview(spent, credit, due, AdFunds.unit(data));
        }

        String summary(NumberFormat euro, boolean editing) {
            String used = editing ? "Δαπάνη μέχρι τώρα · " + money(euro, spent) + "\n" : "";
            String source = editing ? "Από δεσμευμένα και πίστωση" : "Από πίστωση σελίδας";
            long whole = (credit + due) / unit;
            long spare = (credit + due) % unit;
            return used + source + " · " + money(euro, credit) + "\n" +
                    "Πρόσθετη πληρωμή · " + money(euro, due) + "\n" + rate(euro, unit) +
                    "\nΜέγιστες νέες εμφανίσεις με πλήρη κάλυψη · " +
                    NumberFormat.getIntegerInstance(WorldCatalog.GREEK).format(whole) +
                    (spare == 0 ? "" : "\nΠοσό που μένει στην πίστωση της σελίδας · " + money(euro, spare));
        }
    }
}
