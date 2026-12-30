package cy.lefteria.member;

import cy.lefteria.member.ReadingGuide.Step;
import cy.lefteria.member.ReadingGuide.Track;
import org.json.JSONArray;
import android.view.View;
import android.widget.Button;
import android.widget.TextView;
import android.widget.HorizontalScrollView;
import java.util.function.Consumer;
import android.widget.LinearLayout;
import static cy.lefteria.member.MemberActivity.*;
import cy.lefteria.member.ReadingGuide.Filter;
import cy.lefteria.member.MemberNavigation.Practice;
import cy.lefteria.member.MemberNavigation.PracticeTarget;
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
        if (!ui.practiceAllowed() || !actor.equals(ui.role) ||
                !("player".equals(actor) || "fan".equals(actor))) throw new SecurityException();
    }

    void open(PracticeTarget target) {
        Practice choice=ui.lastPractice();
        if (target.position!=null) load(target.position);
        else if (target==PracticeTarget.POSITIONS || choice==null) load();
        else load(choice.position(),target==PracticeTarget.NEXT);
    }

    private void load() { load(null); }
    private void load(String position) { load(position,false); }
    private void load(String position,boolean startNext) {
        verify();
        ui.section(TITLE,MemberNavigation.Route.PRACTICE);
        ui.button("Ανανέωση μαθημάτων",() -> load(position,startNext));
        ui.get(ReadingGuide.PATH,data -> {
            verify();
            ReadingGuide guide = new ReadingGuide(data);
            if (position!=null && !guide.lessons.isEmpty()) {
                Track current=guide.track(position);
                if (startNext) start(guide,current);
                else track(current);
                return;
            }
            ui.section(TITLE,MemberNavigation.Route.PRACTICE);
            if (guide.lessons.isEmpty()) {
                ui.rememberPractice(null);
                ui.text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.");
            } else {
                int correct=0, practice=0;
                for (ReadingLesson lesson:guide.lessons) {
                    if (Boolean.TRUE.equals(lesson.lastCorrect)) correct++;
                    if (Boolean.FALSE.equals(lesson.lastCorrect)) practice++;
                }
                int tried=correct+practice;
                String progress="Φάσεις που δοκίμασες · "+tried+" από "+guide.lessons.size();
                ui.accent(progress);
                ui.progress(tried,guide.lessons.size(),progress);
                if (tried>0) ui.text("Τελευταίες επιλογές · "+correct+" σωστές · "+practice+" για εξάσκηση");
                ui.title("Προτάσεις ανά θέση").setAccessibilityHeading(true);
                for (Track path:guide.tracks) {
                    Step first=path.recommendation();
                    if (first==null) continue;
                    LinearLayout card=ui.card();
                    ui.label(card,path.title(),19,PAPER,true).setAccessibilityHeading(true);
                    ui.label(card,first.stage(),15,ACCENT,true);
                    ui.label(card,first.lesson().title,17,PAPER,false);
                    Button start=ui.action(card,"Ξεκίνα",() -> start(guide,path),true);
                    start.setContentDescription("Ξεκίνα · "+path.title()+" · "+first.lesson().title);
                    String list=listTitle(path.position());
                    Button all=ui.action(card,list,() -> track(path),false);
                    all.setContentDescription(list+" · "+path.title());
                    ui.group(card,start,all);
                }
            }
            ui.button("Ανανέωση μαθημάτων",this::load);
        });
    }

    private void start(ReadingGuide guide,Track selected) {
        verify();
        Track track=guide.track(selected.position());
        if (track!=selected || track.recommendation()==null) return;
        ui.rememberPractice(new Practice(track.position(),filterFor(track).name()));
        tutor(track.recommendation(),0);
    }

    private Filter filterFor(Track path) {
        Practice prior=ui.lastPractice();
        return prior==null ? Filter.ALL : Filter.valueOf(prior.filterFor(path.position()));
    }
    private String listTitle(String position) {
        Practice prior=ui.lastPractice();
        return prior==null ? "Όλες οι φάσεις" : prior.listTitle(position);
    }
    private void track(Track path) { track(path,filterFor(path)); }

    private void track(Track path,Filter filter) {
        verify();
        ui.page(path.title());
        ui.returnTo(this::load);
        ui.text(path.focus());
        if (path.steps().isEmpty()) {
            ui.text("Δεν υπάρχουν διαθέσιμες φάσεις.");
            ui.button("Άλλη θέση",this::load);
            return;
        }
        ui.rememberPractice(new Practice(path.position(),filter.name()));
        Button[] filters=new Button[Filter.values().length];
        for (Filter item:Filter.values()) {
            Button button=item==filter ? ui.primary(item.label,()->{}) : ui.button(item.label,()->track(path,item));
            button.setSelected(item==filter);
            button.setEnabled(item!=filter);
            button.setContentDescription(switch (item) {
                case ALL -> "Όλες οι φάσεις";
                case CORE -> "Βασικές φάσεις για τη θέση σου";
                case REVIEW -> "Επανάληψη και νέα προσπάθεια";
            });
            filters[item.ordinal()]=button;
        }
        ui.group(filters);
        int visible=0;
        for (Step step:path.steps()) {
            if (!filter.includes(step)) continue;
            visible++;
            ReadingLesson lesson=step.lesson();
            boolean first=path.recommendation()==step;
            String detail=(step.core() ? "Βασική φάση" : "Εφαρμογή σε άλλη θέση")+" · "+lesson.category;
            LinearLayout panel;
            if (first) panel=ui.feature("Πρόταση για σένα · "+step.stage(),lesson.title);
            else {
                panel=ui.card();
                ui.label(panel,step.stage(),15,ACCENT,true);
                ui.label(panel,lesson.title,19,PAPER,true).setAccessibilityHeading(true);
            }
            ui.label(panel,detail,15,MUTED,false);
            ui.label(panel,lesson.objective,16,PAPER,false);
            if (lesson.attempts > 0) {
                ui.label(panel,lesson.lastCorrect ? "Τελευταία επιλογή · σωστή" :
                        "Τελευταία επιλογή · δοκίμασε ξανά",16,MUTED,false);
                ui.label(panel,"Θυμήσου · "+lesson.reminder,16,MUTED,false);
                if (!lesson.due) ui.label(panel,"Επανάληψη · "+lesson.review,16,MUTED,false);
            }
            if (first) ui.label(panel,step.reason(),16,PAPER,false);
            ui.action(panel,first ? "Ξεκίνα" : "Άνοιγμα",() -> tutor(step,0),first)
                    .setContentDescription("Άνοιγμα · "+lesson.title);
        }
        if (visible==0) ui.text(filter==Filter.REVIEW ? "Δεν έχεις φάσεις για επανάληψη τώρα." :
                "Δεν υπάρχουν βασικές φάσεις για αυτή τη θέση.");
        ui.button("Άλλη θέση",this::load);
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

    private void explore(PitchPlan pitch,int guide) {
        ui.text("Επίθεση προς τα δεξιά →  ·  Μπάλα στο "+pitch.ball);
        ReadingPitch board=new ReadingPitch(ui,pitch,guide);
        ui.illustration(board);
        ui.text("Άγγιξε παίκτη, μπάλα ή χώρο"+(guide==0 ? "." : " · Οδηγός στο "+guide));
        HorizontalScrollView strip=new HorizontalScrollView(ui);
        LinearLayout row=new LinearLayout(ui);
        strip.addView(row,-2,-2);
        ui.illustration(strip);
        LinearLayout card=ui.card();
        TextView name=ui.label(card,"",17,PAPER,true);
        TextView cue=ui.label(card,"",16,PAPER,false);
        card.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        float density=ui.getResources().getDisplayMetrics().density;
        int unit=Math.round(6*density), minimum=Math.round(48*density);
        Consumer<PitchPlan.Mark> inspect=marker -> {
            board.select(marker.number());
            name.setText(marker.description(pitch.ball));
            cue.setText(marker.cue());
            for (int i=0;i<row.getChildCount();i++) {
                Button b=(Button)row.getChildAt(i);
                boolean active=pitch.markers.get(i)==marker;
                b.setSelected(active);
                ui.styleChoice(b,active);
                if (active) strip.post(()->strip.smoothScrollTo(b.getLeft()+(b.getWidth()-strip.getWidth())/2,0));
            }
        };
        board.onInspect(inspect);
        for (PitchPlan.Mark marker:pitch.markers) {
            Button b=ui.action(row,Integer.toString(marker.number()),()->inspect.accept(marker),false);
            b.setContentDescription(marker.description(pitch.ball)+" · "+marker.cue());
            b.setPadding(unit,unit,unit,unit);
            b.setMinWidth(minimum); b.setMinimumWidth(minimum);
            LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-2,-2);
            params.setMarginEnd(unit);
            b.setLayoutParams(params);
        }
        inspect.accept(pitch.marker(guide==0 ? pitch.ball : guide));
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
        explore(lesson.pitch,point.number());
        if (index < 2) ui.primary("Επόμενο σημείο",() -> scan(step,index+1));
        else ui.primary("Πάρε απόφαση",() -> decide(step));
        if (index > 0) ui.button("Προηγούμενο σημείο",() -> scan(step,index-1));
        ui.accent(lesson.term);
        ui.text(lesson.definition);
        descriptions(lesson);
        ui.button("Ο οδηγός μου",() -> tutor(step,0));
        ui.button(listTitle(step.position()),() -> load(step.position()));
    }

    private void decide(Step step) {
        ReadingLesson lesson=step.lesson();
        verify();
        ui.page(lesson.title);
        ui.returnTo(() -> scan(step,0));
        ui.text(lesson.scene);
        explore(lesson.pitch,0);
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
        ui.button(listTitle(step.position()),() -> load(step.position()));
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
