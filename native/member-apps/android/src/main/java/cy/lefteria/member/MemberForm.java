package cy.lefteria.member;

import java.time.LocalDate;
import java.time.format.DateTimeParseException;

/** Local guidance only. The server verifies the phone, age eligibility and code. */
final class MemberForm {
    private MemberForm() {}

    static String missing(String phone, boolean registration, String first, String last, String birthday) {
        if (phone.trim().isEmpty()) return "Συμπλήρωσε το κινητό σου με τον κωδικό χώρας.";
        if (!registration) return "";
        if (first.trim().isEmpty()) return "Συμπλήρωσε το όνομά σου.";
        if (last.trim().isEmpty()) return "Συμπλήρωσε το επώνυμό σου.";
        String date=birthday.trim();
        try {
            if (date.matches("[0-9]{4}-[0-9]{2}-[0-9]{2}")) {
                LocalDate day=LocalDate.parse(date);
                if (day.getYear()>0 && !day.isAfter(LocalDate.now())) return "";
            }
        } catch (DateTimeParseException invalid) { /* Give the same hint for impossible and partial dates. */ }
        return "Γράψε την ημερομηνία γέννησης στη μορφή ΕΕΕΕ-ΜΜ-ΗΗ.";
    }

    static String codeHint(String value) {
        if (!value.matches("[0-9]{0,6}")) return "Χρειάζονται ακριβώς 6 ψηφία.";
        return value.length()==6 ? "Ο κωδικός συμπληρώθηκε. Πάτησε «Σύνδεση»." :
            "Κωδικός SMS · "+value.length()+" από 6 ψηφία";
    }
}
