package cy.lefteria.member;

import java.util.List;
import org.json.JSONArray;
import static cy.lefteria.member.MemberApi.PX;

/** Practice only. No local grading, cached learner records, or background submission. */
final class Reading {
    static final String TITLE = "Διάβασε το παιχνίδι";
    private static final String PATH = PX + "reading";
    private final MemberActivity ui;
    private final String actor;

    Reading(MemberActivity ui) {
        this.ui = ui;
        actor = ui.role;
    }

    private void verify() {
        if (!MemberActivity.SCHOOL || !actor.equals(ui.role) ||
                !("player".equals(actor) || "fan".equals(actor))) throw new SecurityException();
    }

    void load() {
        verify();
        ui.page(TITLE);
        ui.button("Ανανέωση μαθημάτων",this::load);
        ui.get(PATH,data -> {
            verify();
            List<ReadingLesson> lessons = ReadingLesson.catalogue(data);
            ui.page(TITLE);
            if (lessons.isEmpty()) ui.text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.");
            else ui.text("Παρατήρησε τρία σημεία και πάρε μια απόφαση. Η εξάσκηση δεν επηρεάζει τη βαθμολογία σου.");
            for (ReadingLesson lesson : lessons) {
                ui.accent(lesson.category + " · " + lesson.position);
                ui.title(lesson.title);
                ui.text(lesson.objective);
                if (lesson.attempts > 0) {
                    ui.text(lesson.lastCorrect ? "Τελευταία επιλογή · σωστή" : "Τελευταία επιλογή · δοκίμασε ξανά");
                    ui.text("Θυμήσου · " + lesson.reminder);
                    ui.accent(lesson.due ? "Ώρα για επανάληψη" : "Επανάληψη · " + lesson.review);
                }
                ui.button((lesson.attempts == 0 ? "Έναρξη · " : "Επανάληψη · ") + lesson.title,
                        () -> scan(lesson,0));
            }
            ui.button("Ανανέωση μαθημάτων",this::load);
        });
    }

    private void diagram(ReadingLesson lesson, int focus) {
        ui.text("Επίθεση προς τα δεξιά →  ·  Μπάλα στο " + lesson.pitch.ball);
        ui.illustration(new ReadingPitch(ui,lesson.pitch,focus));
    }

    private void descriptions(ReadingLesson lesson) {
        ui.title("Η φάση σε κείμενο");
        for (PitchPlan.Mark marker:lesson.pitch.markers) {
            ui.text(marker.description(lesson.pitch.ball) + " · " + marker.cue());
        }
    }

    private void scan(ReadingLesson lesson, int index) {
        verify();
        PitchPlan.Mark point = lesson.pitch.scan.get(index);
        ui.page(lesson.title);
        ui.accent("Παρατήρηση " + (index+1) + " από 3 · " + lesson.position);
        ui.text(lesson.scene);
        diagram(lesson,point.number());
        ui.title(point.description(lesson.pitch.ball));
        ui.text(point.cue());
        if (index < 2) ui.primary("Επόμενο σημείο",() -> scan(lesson,index+1));
        else ui.primary("Πάρε απόφαση",() -> decide(lesson));
        if (index > 0) ui.button("Προηγούμενο σημείο",() -> scan(lesson,index-1));
        ui.accent(lesson.term);
        ui.text(lesson.definition);
        descriptions(lesson);
        ui.button("Όλες οι φάσεις",this::load);
    }

    private void decide(ReadingLesson lesson) {
        verify();
        ui.page(lesson.title);
        ui.text(lesson.scene);
        diagram(lesson,0);
        ui.title(lesson.question);
        JSONArray options = new JSONArray();
        for (ReadingLesson.Choice choice : lesson.choices) options.put(choice.label());
        int[] selected = {-1};
        ui.choices(options,index -> selected[0] = index);
        ui.primary("Έλεγχος επιλογής",() -> {
            if (selected[0] < 0) { ui.hint("Επίλεξε μία από τις τρεις απαντήσεις."); return; }
            submit(lesson,selected[0]);
        });
        ui.button("Παρατήρηση από την αρχή",() -> scan(lesson,0));
        descriptions(lesson);
        ui.button("Όλες οι φάσεις",this::load);
    }

    private void submit(ReadingLesson lesson, int selected) {
        verify();
        // Detach the submit button before the write. A lost response can only be followed by a fresh GET.
        ui.page("Έλεγχος επιλογής");
        ui.button("Ενημέρωση μαθημάτων",this::load);
        ui.post(PATH+"/answer",lesson.submission(selected),data -> {
            verify();
            ReadingLesson.Feedback answer = lesson.feedback(data);
            ui.page(answer.correct() ? "Σωστή επιλογή" : "Δες ξανά τη φάση");
            ui.text("Επέλεξες · " + lesson.choices.get(selected).label());
            ui.title(answer.explanation());
            diagram(lesson,answer.target().number());
            ui.text("Σημείο προσοχής · " + answer.target().description(lesson.pitch.ball));
            ui.accent("Θυμήσου");
            ui.text(answer.reminder());
            ui.title("Στον επόμενο αγώνα");
            ui.text(answer.reflection());
            ui.accent(answer.review());
            ui.primary("Όλες οι φάσεις",this::load);
        });
    }
}
