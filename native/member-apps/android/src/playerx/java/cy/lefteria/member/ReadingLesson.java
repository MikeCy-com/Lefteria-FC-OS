package cy.lefteria.member;

import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.*;
import org.json.*;
import static cy.lefteria.member.MemberApi.*;

/** Only current, server-returned lessons can produce an answer request. */
final class ReadingLesson {
    final String topic, category, title, position, objective, scene, question, term, definition;
    final String review, reminder;
    final boolean due;
    final Boolean lastCorrect;
    final long revision;
    final int version, attempts;
    final PitchPlan pitch;
    final List<Choice> choices = new ArrayList<>();
    record Choice(String id, String label) {}
    record Feedback(boolean correct, String explanation, String reminder, String reflection,
                    PitchPlan.Mark target, String review) {}

    static List<ReadingLesson> catalogue(JSONObject data) {
        JSONArray rows = array(data,"lessons");
        if (rows.length() > 12) throw new IllegalArgumentException();
        List<ReadingLesson> lessons = new ArrayList<>();
        Set<String> topics = new HashSet<>();
        for (int i=0; i<rows.length(); i++) {
            ReadingLesson item = new ReadingLesson(rows.optJSONObject(i));
            if (!topics.add(item.topic)) throw new IllegalArgumentException();
            lessons.add(item);
        }
        lessons.sort(Comparator.comparingInt(row -> row.due ? 0 : row.attempts == 0 ? 1 : 2));
        return lessons;
    }

    private ReadingLesson(JSONObject data) {
        topic = text(data,"topic");
        if (!topic.matches("[a-z0-9_-]{1,40}")) throw new IllegalArgumentException();
        category = switch (text(data,"category")) {
            case "scan" -> "Πριν την υποδοχή";
            case "support" -> "Κίνηση χωρίς μπάλα";
            case "switch" -> "Αλλαγή παιχνιδιού";
            case "transition" -> "Μετάβαση";
            default -> throw new IllegalArgumentException();
        };
        title = text(data,"title"); position = text(data,"position");
        objective = text(data,"objective"); scene = text(data,"scene"); question = text(data,"question");
        term = text(data,"term"); definition = text(data,"definition");
        revision = integer(data,"revision",1,9007199254740991L);
        version = (int)integer(data,"version",1,Integer.MAX_VALUE);
        attempts = (int)integer(data,"attempts",0,Integer.MAX_VALUE-1);
        due = flag(data,"review_due");
        if (attempts == 0) {
            if (due || !data.isNull("last_correct") || !data.isNull("review_at") || !data.isNull("reminder"))
                throw new IllegalArgumentException();
            review = reminder = null;
            lastCorrect = null;
        } else {
            review = date(data);
            reminder = text(data,"reminder");
            lastCorrect = flag(data,"last_correct");
        }
        JSONArray points = array(data,"markers");
        List<PitchPlan.Mark> marks = new ArrayList<>();
        if (points.length() > 7) throw new IllegalArgumentException();
        for (int i=0; i<points.length(); i++) {
            JSONObject p = points.optJSONObject(i);
            marks.add(new PitchPlan.Mark((int)integer(p,"number",1,22),text(p,"kind"),
                    (int)integer(p,"x",0,100),(int)integer(p,"y",0,100),text(p,"label"),text(p,"cue")));
        }
        pitch = new PitchPlan(marks,(int)integer(data,"ball",1,22));
        JSONArray options = array(data,"choices");
        Set<String> ids = new HashSet<>(Arrays.asList("a","b","c"));
        if (options.length() != 3) throw new IllegalArgumentException();
        for (int i=0; i<options.length(); i++) {
            JSONObject row = options.optJSONObject(i);
            String key = text(row,"id");
            if (!ids.remove(key)) throw new IllegalArgumentException();
            choices.add(new Choice(key,text(row,"label")));
        }
    }

    JSONObject submission(int selected) {
        return object("topic",topic,"version",version,"revision",revision,
                "expected_attempts",attempts,"choice_id",choices.get(selected).id());
    }

    Feedback feedback(JSONObject data) {
        if (!topic.equals(text(data,"topic")) || integer(data,"attempts",1,Integer.MAX_VALUE) != attempts+1)
            throw new IllegalArgumentException();
        boolean ready = flag(data,"review_due");
        String next = date(data);
        return new Feedback(flag(data,"correct"),text(data,"explanation"),text(data,"reminder"),
                text(data,"reflection"),pitch.marker((int)integer(data,"target",1,22)),
                ready ? "Ώρα για επανάληψη" : "Επανάληψη · " + next);
    }

    private static String text(JSONObject obj, String key) {
        if (!(obj.opt(key) instanceof String value) || value.trim().isEmpty()) throw new IllegalArgumentException();
        return value;
    }
    private static boolean flag(JSONObject obj, String key) {
        if (!(obj.opt(key) instanceof Boolean value)) throw new IllegalArgumentException();
        return value;
    }
    private static long integer(JSONObject obj, String key, long min, long max) {
        Object value = obj.opt(key);
        if (!(value instanceof Integer || value instanceof Long)) throw new IllegalArgumentException();
        long result = ((Number)value).longValue();
        if (result < min || result > max) throw new IllegalArgumentException();
        return result;
    }
    private static String date(JSONObject obj) {
        return OffsetDateTime.parse(text(obj,"review_at")).atZoneSameInstant(ZoneId.of("Asia/Nicosia"))
                .format(DateTimeFormatter.ofPattern("dd/MM/yyyy HH:mm"));
    }
}
