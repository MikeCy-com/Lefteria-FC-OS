package cy.lefteria.member;

import java.util.*;
import org.json.*;
import static cy.lefteria.member.MemberApi.array;
import static cy.lefteria.member.ReadingLesson.*;

/** Bind every suggested step to this exact player projection and its server order. */
final class ReadingGuide {
    static final String PATH = MemberApi.PX+"reading/guided";
    private static final String[] POSITIONS = {"goalkeeper","defender","midfielder","forward"};
    record Step(ReadingLesson lesson, String position, boolean core, String priority, String reason,
                String observe, String question, String challenge, String videoPrompt) {
        String stage() {
            return switch (priority) {
                case "due" -> "Ώρα για επανάληψη";
                case "retry" -> "Νέα προσπάθεια";
                case "new" -> "Νέα φάση";
                default -> "Εξάσκηση";
            };
        }
    }
    enum Filter {
        ALL("Όλες"), CORE("Βασικές"), REVIEW("Ξανά");
        final String label;
        Filter(String label) { this.label=label; }
        boolean includes(Step step) {
            return switch (this) {
                case ALL -> true;
                case CORE -> step.core();
                case REVIEW -> "due".equals(step.priority()) || "retry".equals(step.priority());
            };
        }
    }

    /** Where a learner explicitly chose to go after seeing feedback. Never carry an answer. */
    record Follow(String topic,long revision,int version,boolean repeat) {}
    record Track(String position, String title, String focus, List<Step> steps) {
        Step recommendation() { return steps.isEmpty() ? null : steps.get(0); }
        int reviewCount() {
            return (int)steps.stream().filter(Filter.REVIEW::includes).count();
        }
        Step resolve(Follow request,Filter filter) {
            for (Step step:steps) {
                ReadingLesson item=step.lesson();
                boolean same=request.topic().equals(item.topic);
                if (request.repeat()) {
                    if (same && item.revision==request.revision() && item.version==request.version()) return step;
                } else if (!same && filter.includes(step)) return step;
            }
            return null;
        }
    }

    final List<Track> tracks = new ArrayList<>();
    final List<ReadingLesson> lessons;

    ReadingGuide(JSONObject data) {
        lessons = ReadingLesson.catalogue(data);
        JSONArray rows = array(data.optJSONObject("plan"),"tracks");
        if (rows.length() != POSITIONS.length) throw new IllegalArgumentException();
        for (int i=0;i<rows.length();i++) {
            JSONObject track = rows.optJSONObject(i);
            String position = text(track,"position");
            if (!position.equals(POSITIONS[i])) throw new IllegalArgumentException();
            Map<String,ReadingLesson> available = new HashMap<>();
            for (ReadingLesson lesson : lessons) available.put(lesson.topic,lesson);
            List<Step> order = new ArrayList<>();
            JSONArray steps = array(track,"steps");
            if (steps.length()!=lessons.size()) throw new IllegalArgumentException();
            for (int j=0;j<steps.length();j++) {
                JSONObject row = steps.optJSONObject(j);
                ReadingLesson item = available.remove(text(row,"topic"));
                String priority = text(row,"priority");
                if (item == null || item.revision!=integer(row,"revision",1,9007199254740991L)
                        || item.attempts!=integer(row,"attempts",0,Integer.MAX_VALUE)
                        || item.version!=integer(row,"version",1,Integer.MAX_VALUE)
                        || !Arrays.asList("due","retry","new","practice").contains(priority))
                    throw new IllegalArgumentException();
                order.add(new Step(item,position,flag(row,"core"),priority,text(row,"reason"),
                        text(row,"observe"),text(row,"question"),text(row,"challenge"),text(row,"video_prompt")));
            }
            tracks.add(new Track(position,text(track,"title"),text(track,"focus"),order));
        }
    }

    Track track(String position) {
        for (Track track:tracks) if (track.position().equals(position)) return track;
        throw new IllegalArgumentException();
    }

    Step current(String position,String topic,long revision,int version,int attempts) {
        for (Step step:track(position).steps()) {
            ReadingLesson item = step.lesson();
            if (item.topic.equals(topic) && item.revision==revision && item.version==version
                    && item.attempts==attempts) return step;
        }
        throw new IllegalStateException();
    }
}
