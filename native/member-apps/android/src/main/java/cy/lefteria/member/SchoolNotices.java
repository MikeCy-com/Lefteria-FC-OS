package cy.lefteria.member;

import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/** Keep only validated notices from the external learner's subscription centre. */
final class SchoolNotices {
    static final class Item {
        final long id;
        final String text, date;
        final boolean seen;
        private static String fold(String value) {
            return java.text.Normalizer.normalize(value,java.text.Normalizer.Form.NFD)
                .replaceAll("\\p{M}+","").toLowerCase(java.util.Locale.ROOT).replace('ς','σ');
        }
        boolean matches(String query) {
            String label=fold(text+" "+date);
            for (String term:fold(query).split("\\s+")) if (!label.contains(term)) return false;
            return true;
        }
        Item(long id, String text, String date, boolean seen) {
            this.id=id;
            this.text=text;
            this.date=date;
            this.seen=seen;
        }
    }

    private static String message(String kind) {
        return switch (kind) {
            case "welcome" -> "Καλώς ήρθες στο PlayerX. Εδώ θα βλέπεις τις ενημερώσεις για τη συνδρομή σου.";
            case "age_review" -> "Η γραμματεία πρέπει να επιβεβαιώσει την ηλικία σου πριν επιλέξεις πρόγραμμα.";
            case "available" -> "Μπορείς πλέον να επιλέξεις το πρόγραμμα μαθητή.";
            case "submitted" -> "Η γραμματεία έλαβε το αίτημά σου. Δεν έγινε χρέωση.";
            case "reviewing" -> "Η γραμματεία εξετάζει το αίτημά σου.";
            case "declined" -> "Το αίτημά σου απορρίφθηκε. Μίλησε με τη γραμματεία για λεπτομέρειες.";
            case "closed" -> "Η εξέταση του αιτήματος ολοκληρώθηκε. Έλεγξε την κατάσταση της συνδρομής σου.";
            case "withdrawn" -> "Απέσυρες το αίτημά σου.";
            case "pending" -> "Αναμένουμε επιβεβαίωση της πληρωμής. Απόφυγε δεύτερη συναλλαγή.";
            case "active" -> "Η συνδρομή σου ενεργοποιήθηκε. Μπορείς να συνεχίσεις τα μαθήματα.";
            case "expires_soon" -> "Η συνδρομή λήγει μέσα στις επόμενες τρεις ημέρες.";
            case "inactive" -> "Η συνδρομή μαθητή δεν είναι πλέον ενεργή.";
            default -> throw new IllegalArgumentException();
        };
    }

    final List<Item> items;
    final int unread;

    SchoolNotices(Map<String,Object> data, String code, long through) {
        if (!code.matches("PX-[0-9A-F]{12}") || !code.equals(data.get("school_code")) ||
                !(data.get("notices") instanceof List<?> rows) || rows.size()>30)
            throw new IllegalArgumentException();
        DateTimeFormatter local=DateTimeFormatter.ofPattern("dd/MM/yyyy HH:mm").withZone(ZoneId.of("Asia/Nicosia"));
        long previous=1L<<53;
        int count=0;
        List<Item> valid=new ArrayList<>();
        for (Object value:rows) {
            if (!(value instanceof Map<?,?> row) || !(row.get("kind") instanceof String kind) ||
                    !(row.get("seen") instanceof Boolean seen) || !(row.get("occurred_at") instanceof String when) ||
                    !(row.get("id") instanceof Integer || row.get("id") instanceof Long))
                throw new IllegalArgumentException();
            long id=((Number)row.get("id")).longValue();
            if (id<=0 || id>=previous || !seen && id<=through) throw new IllegalArgumentException();
            valid.add(new Item(id,message(kind),local.format(OffsetDateTime.parse(when)),seen));
            if (!seen) count++;
            previous=id;
        }
        items=Collections.unmodifiableList(valid);
        unread=count;
    }
}
