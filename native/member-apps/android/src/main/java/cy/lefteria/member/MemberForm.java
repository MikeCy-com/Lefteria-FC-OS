package cy.lefteria.member;

import java.time.LocalDate;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.time.format.DateTimeParseException;

/** Local guidance only. The server verifies the phone, age eligibility and code. */
final class MemberForm {
    private MemberForm() {}

    // Keys come from the server in display order. Choice zero is a valid answer.
    static List<Integer> unanswered(List<String> keys,Map<String,Integer> choices) {
        if (keys.isEmpty() || keys.size()>50 || new HashSet<>(keys).size()!=keys.size())
            throw new SecurityException();
        List<Integer> missing=new ArrayList<>();
        for (int i=0;i<keys.size();i++) {
            String id=keys.get(i);
            if (id==null || id.trim().isEmpty()) throw new SecurityException();
            if (choices.get(id)==null) missing.add(i+1);
        }
        return missing;
    }

    /** A single in-memory quiz. The position after the last prompt is the review. */
    static final class Quiz {
        final List<String> keys;
        private final List<Integer> sizes;
        private final Map<String,Integer> answers=new java.util.HashMap<>();
        private int position;
        private boolean sent;

        Quiz(List<String> ids,List<Integer> options) {
            unanswered(ids,answers);
            if (options.size()!=ids.size() || options.stream().anyMatch(n -> n==null || n<=0))
                throw new SecurityException();
            keys=java.util.Collections.unmodifiableList(new ArrayList<>(ids));
            sizes=new ArrayList<>(options);
        }
        int position() { return position; }
        boolean reviewing() { return position==keys.size(); }
        Integer selection(int index) { return answers.get(keys.get(index)); }
        List<Integer> missing() { return unanswered(keys,answers); }
        boolean move(int to) {
            if (sent || to<0 || to>keys.size()) return false;
            position=to;
            return true;
        }
        boolean choose(int index,int choice) {
            if (sent || reviewing() || index!=position || choice<0 || choice>=sizes.get(index)) return false;
            answers.put(keys.get(index),choice);
            return true;
        }
        List<Integer> take() {
            if (sent || !reviewing() || !missing().isEmpty()) return null;
            List<Integer> ordered=new ArrayList<>(keys.size());
            for (String key:keys) ordered.add(answers.get(key));
            sent=true;
            return ordered;
        }
    }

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
