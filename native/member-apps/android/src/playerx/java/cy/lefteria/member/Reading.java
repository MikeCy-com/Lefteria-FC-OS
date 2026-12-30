package cy.lefteria.member;

import cy.lefteria.member.ReadingGuide.Step;
import cy.lefteria.member.ReadingGuide.Track;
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

    void load() { load(null); }

    private void load(String position) {
        verify();
        ui.section(TITLE,MemberNavigation.Route.PRACTICE);
        ui.button("Ανανέωση μαθημάτων",() -> load(position));
        ui.get(ReadingGuide.PATH,data -> {
            verify();
            ReadingGuide guide = new ReadingGuide(data);
            if (position != null) { track(guide.track(position)); return; }
            ui.section(TITLE,MemberNavigation.Route.PRACTICE);
            if (guide.lessons.isEmpty()) {
                ui.text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.");
            } else {
                ui.text("Επίλεξε θέση. Η διαδρομή αλλάζει με τις επιλογές σου και τις επαναλήψεις που έφτασε η ώρα να κάνεις.");
                int strengths=0, practice=0;
                for (ReadingLesson lesson:guide.lessons) {
                    if (Boolean.TRUE.equals(lesson.lastCorrect)) strengths++;
                    if (Boolean.FALSE.equals(lesson.lastCorrect)) practice++;
                }
                if (strengths + practice > 0) {
                    ui.accent("Οι τελευταίες επιλογές μου");
                    ui.text("Σωστές · " + strengths + "   Για εξάσκηση · " + practice);
                }
                for (Track path:guide.tracks) {
                    ui.title(path.title());
                    ui.text(path.focus());
                    ui.button("Άνοιγμα · " + path.title(),() -> track(path));
                }
            }
            ui.button("Ανανέωση μαθημάτων",this::load);
        });
    }

    private void track(Track path) {
        verify();
        ui.page(path.title());
        ui.returnTo(this::load);
        ui.text(path.focus());
        if (path.steps().isEmpty()) ui.text("Δεν υπάρχουν διαθέσιμες φάσεις.");
        int number=0;
        for (Step step:path.steps()) {
            ReadingLesson lesson=step.lesson();
            ui.accent((++number == 1 ? "Πρόταση για σένα" : "Φάση " + number) + " · " + step.stage());
            ui.title(lesson.title);
            ui.text((step.core() ? "Βασική φάση" : "Εφαρμογή σε άλλη θέση") + " · " + lesson.category);
            ui.text(lesson.objective);
            if (lesson.attempts > 0) {
                ui.text(lesson.lastCorrect ? "Τελευταία επιλογή · σωστή" : "Τελευταία επιλογή · δοκίμασε ξανά");
                ui.text("Θυμήσου · " + lesson.reminder);
                if (!lesson.due) ui.text("Επανάληψη · " + lesson.review);
            }
            if (number == 1) {
                ui.text(step.reason());
                ui.primary("Ξεκίνα · " + lesson.title,() -> tutor(step,0));
                ui.button("Αλλαγή θέσης",this::load);
            } else ui.button("Άνοιγμα · " + lesson.title,() -> tutor(step,0));
        }
        ui.button("Όλες οι θέσεις",this::load);
    }

    private void tutor(Step step, int prompt) {
        verify();
        ReadingLesson lesson=step.lesson();
        ui.page(lesson.title);
        ui.returnTo(() -> load(step.position()));
        ui.accent("Ο οδηγός μου");
        ui.text(lesson.attempts==0 ? lesson.objective :
                (lesson.lastCorrect ? "Στην τελευταία φάση επέλεξες σωστά. " :
                        "Στην τελευταία προσπάθεια δυσκολεύτηκες. ") + lesson.reminder);
        ui.title(switch (prompt) {
            case 1 -> "Τι να προσέξω;";
            case 2 -> "Τι να σκεφτώ πριν αποφασίσω;";
            case 3 -> "Τι δοκιμάζω στον αγώνα;";
            default -> "Γιατί αυτή η φάση;";
        });
        ui.text(switch (prompt) {
            case 1 -> step.observe();
            case 2 -> step.question();
            case 3 -> step.challenge();
            default -> step.reason();
        });
        ui.primary("Παρατήρηση στο γήπεδο",() -> scan(step,0));
        ui.button("Ανάλυση δικού μου βίντεο",() -> ReadingVideo.open(ui,step));
        if (prompt!=0) ui.button("Γιατί αυτή η φάση;",() -> tutor(step,0));
        if (prompt!=1) ui.button("Τι να προσέξω;",() -> tutor(step,1));
        if (prompt!=2) ui.button("Τι να σκεφτώ πριν αποφασίσω;",() -> tutor(step,2));
        if (prompt!=3) ui.button("Τι δοκιμάζω στον αγώνα;",() -> tutor(step,3));
        ui.button("Επιστροφή στη διαδρομή",() -> load(step.position()));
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

    private void scan(Step step, int index) {
        ReadingLesson lesson=step.lesson();
        verify();
        PitchPlan.Mark point = lesson.pitch.scan.get(index);
        ui.page(lesson.title);
        ui.returnTo(() -> tutor(step,0));
        ui.accent("Παρατήρηση " + (index+1) + " από 3 · " + lesson.position);
        ui.text(lesson.scene);
        diagram(lesson,point.number());
        ui.title(point.description(lesson.pitch.ball));
        ui.text(point.cue());
        if (index < 2) ui.primary("Επόμενο σημείο",() -> scan(step,index+1));
        else ui.primary("Πάρε απόφαση",() -> decide(step));
        if (index > 0) ui.button("Προηγούμενο σημείο",() -> scan(step,index-1));
        ui.accent(lesson.term);
        ui.text(lesson.definition);
        descriptions(lesson);
        ui.button("Ο οδηγός μου",() -> tutor(step,0));
        ui.button("Όλες οι φάσεις",() -> load(step.position()));
    }

    private void decide(Step step) {
        ReadingLesson lesson=step.lesson();
        verify();
        ui.page(lesson.title);
        ui.returnTo(() -> scan(step,0));
        ui.text(lesson.scene);
        diagram(lesson,0);
        ui.title(lesson.question);
        JSONArray options = new JSONArray();
        for (ReadingLesson.Choice choice : lesson.choices) options.put(choice.label());
        int[] selected = {-1};
        ui.choices(options,index -> selected[0] = index);
        ui.primary("Έλεγχος επιλογής",() -> {
            if (selected[0] < 0) { ui.hint("Επίλεξε μία από τις τρεις απαντήσεις."); return; }
            submit(step,selected[0]);
        });
        ui.button("Παρατήρηση από την αρχή",() -> scan(step,0));
        descriptions(lesson);
        ui.button("Ο οδηγός μου",() -> tutor(step,0));
        ui.button("Όλες οι φάσεις",() -> load(step.position()));
    }

    private void submit(Step step, int selected) {
        ReadingLesson lesson=step.lesson();
        verify();
        // Detach the submit button before the write. A lost response can only be followed by a fresh GET.
        ui.page("Έλεγχος επιλογής");
        ui.button("Ενημέρωση μαθημάτων",() -> load(step.position()));
        ui.post(PATH+"/answer",lesson.submission(selected),data -> {
            verify();
            ReadingLesson.Feedback answer = lesson.feedback(data);
            ui.page(answer.correct() ? "Σωστή επιλογή" : "Δες ξανά τη φάση");
            ui.returnTo(() -> load(step.position()));
            ui.text("Επέλεξες · " + lesson.choices.get(selected).label());
            ui.title(answer.explanation());
            diagram(lesson,answer.target().number());
            ui.text("Σημείο προσοχής · " + answer.target().description(lesson.pitch.ball));
            ui.accent("Θυμήσου");
            ui.text(answer.reminder());
            ui.title("Στον επόμενο αγώνα");
            ui.text(answer.reflection());
            ui.accent(answer.review());
            ui.primary("Ενημέρωση διαδρομής",() -> load(step.position()));
        });
    }
}
