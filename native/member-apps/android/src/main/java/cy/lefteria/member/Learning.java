package cy.lefteria.member;

import android.view.View;
import cy.lefteria.member.MemberNavigation.Route;
import cy.lefteria.member.MemberNavigation.PracticeTarget;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.Switch;
import android.content.res.ColorStateList;
import android.widget.TextView;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.*;
import java.util.function.Consumer;
import org.json.*;
import static cy.lefteria.member.MemberApi.*;
import static cy.lefteria.member.MemberActivity.ACCENT;
import static cy.lefteria.member.MemberActivity.MUTED;
import static cy.lefteria.member.MemberActivity.PAPER;

/** Writes always use the current server's own content, revision and assignment identifiers. */
final class Learning {
    interface ReadingHost {
        void practice(MemberActivity ui,PracticeTarget target);
        void display(MemberActivity ui,LinearLayout content,Route route,String name);
        void journeyIntro(MemberActivity ui,String title,String detail);
        void unit(MemberActivity ui,JSONObject page,boolean completed,Runnable complete,Runnable test,Runnable advance);
        void assessment(MemberActivity ui,JSONObject grade,JSONObject questions,JSONObject submission);
        void completed(MemberActivity ui,String title,String detail,boolean personal);
    }
    private final MemberActivity ui;
    Learning(MemberActivity app) { ui = app; }
    private static String date(String iso) {
        return OffsetDateTime.parse(iso).atZoneSameInstant(ZoneId.of("Asia/Nicosia"))
            .format(DateTimeFormatter.ofPattern("dd/MM/yyyy HH:mm"));
    }
    void subscription(Route destination,PracticeTarget target) {
        if (!MemberActivity.SCHOOL || !"fan".equals(ui.role)) return;
        ui.get(PX+"subscription",r -> {
            String state = require(r,"status");
            if (!ui.subscriptionHome("active".equals(state))) return;
            ui.showSchoolCode();
            ui.accent(switch (state) {
                case "active" -> "Ενεργή συνδρομή";
                case "pending" -> "Αναμονή επιβεβαίωσης πληρωμής";
                case "age_review_required" -> "Χρειάζεται έλεγχος ηλικίας";
                case "parent_only" -> "Η συνδρομή δεν περιλαμβάνει μαθήματα παικτών.";
                case "past_due" -> "Η συνδρομή δεν είναι πλέον ενεργή.";
                default -> "Χρειάζεσαι συνδρομή για να ξεκινήσεις.";
            });
            if (!r.isNull("expires_at")) ui.text("Λήξη · "+date(require(r,"expires_at")));
            if (r.optInt("monthly_price_cents") > 0 && "EUR".equals(value(r,"currency")))
                ui.text(String.format(Locale.forLanguageTag("el-CY"),"%.2f € / μήνα",r.optInt("monthly_price_cents")/100.0));
            if ("active".equals(state)) { if (destination==null) ui.schoolHome(); }
            else ui.text("Για ενεργοποίηση ή ανανέωση επικοινώνησε με τη σχολή.");
            ui.schoolNoticesEntry();
            ui.button("Ανανέωση κατάστασης",ui::home);
            ui.continueLearning(destination,target);
        });
    }
    void classes() {
        if (!MemberActivity.SCHOOL || !"player".equals(ui.role)) return;
        ui.section(Route.CLASSES.title,Route.CLASSES);
        ui.button("Η διαδρομή μου",()->ui.schoolLink(Route.JOURNEY));
        for (ClassroomOwner owner : ClassroomOwner.values())
            ui.classActions(owner,() -> classroom(owner),() -> article(owner),() -> weekly(owner));
    }
    void article(ClassroomOwner owner) {
        String actor = ui.role;
        if (!owner.allowsLesson(MemberActivity.SCHOOL,actor)) throw new SecurityException();
        boolean external = "fan".equals(actor);
        String audience = external ? "player" : actor;
        String next = external ? PX+"lessons/next" : HUB+"learning/next"+owner.query;
        String complete = external ? PX+"lessons/complete" : HUB+"learning/complete"+owner.query;
        ui.get(next,page -> {
            owner.verify(value(page,"organization_id"));
            if (!actor.equals(ui.role) || !audience.equals(value(page,"audience"))) throw new SecurityException();
            if ("parent".equals(actor)) ui.section(Route.PARENTS.title,Route.PARENTS);
            else if (external) ui.section("Το μάθημά μου",Route.LESSON);
            else {
                ui.page("Το μάθημά μου");
                ui.returnTo(this::classes);
            }
            if (external) ui.button("Η διαδρομή μου",()->ui.schoolLink(Route.JOURNEY));
            if ("player".equals(actor)) ui.accent(owner.label);
            JSONObject item = page.optJSONObject("next");
            if (item == null) { ui.text("Δεν υπάρχει άλλο διαθέσιμο μάθημα."); return; }
            owner.verify(value(item,"organization_id"));
            if (!audience.equals(value(item,"audience"))) throw new SecurityException();
            ui.title(require(item,"title"));
            ui.text(require(item,"body"));
            String id = require(item,"id"), revision = require(item,"revision_id");
            JSONObject payload = object("content_id",id,"revision_id",revision);
            Runnable nextLesson = external ? () -> ui.schoolLink(Route.LESSON) : () -> article(owner);
            ui.primary("Ολοκλήρωση μαθήματος",() -> {
                if (!actor.equals(ui.role)) throw new SecurityException();
                if (MemberActivity.SCHOOL) {
                    ui.page("Ολοκλήρωση μαθήματος");
                    ui.button("Έλεγχος κατάστασης",nextLesson);
                }
                ui.post(complete,payload,r -> {
                    owner.verify(value(r,"organization_id"));
                    if (!actor.equals(ui.role) || !audience.equals(value(r,"audience")) ||
                        !id.equals(value(r,"completed_id")) || !revision.equals(value(r,"completed_revision_id")))
                        throw new SecurityException();
                    if (!MemberActivity.SCHOOL) { article(owner); return; }
                    ui.page("Το μάθημά μου");
                    ui.title(require(item,"title"));
                    ui.accent("Το μάθημα ολοκληρώθηκε.");
                    ui.primary("Επόμενο μάθημα",nextLesson);
                    if (!external) {
                        ui.returnTo(this::classes);
                        ui.button("Εβδομαδιαίο κουίζ",()->weekly(owner));
                    }
                    ui.button("Αρχική",ui::home);
                    ui.schoolCompleted("Μπράβο!","Ολοκλήρωσες το μάθημα «"+require(item,"title")+"».",false);
                });
            });
        });
    }
    private void classroom(ClassroomOwner owner) {
        if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role)) throw new SecurityException();
        ui.get(HUB+"player-classrooms"+owner.query,r -> {
            owner.verify(value(r,"organization_id"));
            if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role) || !"player".equals(value(r,"audience")))
                throw new SecurityException();
            ui.page("Η τάξη μου");
            ui.returnTo(this::classes);
            ui.accent(owner.label);
            JSONObject lessons = r.optJSONObject("lessons"), quizzes = r.optJSONObject("quizzes");
            ui.accent(require(lessons,"completed")+" / "+require(lessons,"approved")+" μαθήματα");
            ui.title("Εβδομάδες με ολοκληρωμένο κουίζ · "+require(quizzes,"completed_weeks"));
            if (!lessons.isNull("next_title")) ui.text(require(lessons,"next_title"));
            ui.primary("Επόμενο μάθημα",() -> article(owner));
            ui.button("Εβδομαδιαίο κουίζ",() -> weekly(owner));
        });
    }
    private void weekly(ClassroomOwner owner) {
        if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role)) throw new SecurityException();
        ui.get(HUB+"player-quizzes/next"+owner.query,r -> {
            owner.verify(value(r,"organization_id"));
            if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role)) throw new SecurityException();
            ui.page("Εβδομαδιαίο κουίζ");
            ui.returnTo(this::classes);
            ui.accent(owner.label);
            if (!r.optBoolean("started")) {
                ui.primary("Έναρξη πρώτης εβδομάδας",() -> ui.post(HUB+"player-quizzes/start"+owner.query,null,x -> {
                    owner.verify(value(x,"organization_id"));
                    weekly(owner);
                }));
                return;
            }
            JSONObject quiz = r.optJSONObject("quiz");
            if (quiz == null) { ui.text("Δεν υπάρχει νέο κουίζ αυτή την εβδομάδα."); return; }
            String id = require(quiz,"id");
            ui.title(require(quiz,"title"));
            questions(quiz, ()->weekly(owner), answers -> ui.post(HUB+"player-quizzes/submit"+owner.query,
                    object("quiz_id",id,"answers",answers),result -> {
                owner.verify(value(result,"organization_id"));
                if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role) || !id.equals(value(result,"quiz_id")) ||
                        !result.optBoolean("submitted")) throw new SecurityException();
                score(result,owner.label,true);
            }));
        });
    }
    /** Only the current prompt or review is mounted. Step changes never leave this server response. */
    private void questions(JSONObject quiz,Runnable refresh,Consumer<JSONArray> submit) {
        JSONArray items=array(quiz,"questions");
        if (items.length()<1 || items.length()>50) throw new SecurityException();
        List<String> keys=new ArrayList<>();
        List<Integer> sizes=new ArrayList<>();
        List<String> prompts=new ArrayList<>();
        List<JSONArray> options=new ArrayList<>();
        for (int i=0;i<items.length();i++) {
            JSONObject item=items.optJSONObject(i);
            keys.add(require(item,"id"));
            prompts.add(require(item,"prompt"));
            JSONArray answers=array(item,"choices");
            for (int j=0;j<answers.length();j++)
                if (!(answers.opt(j) instanceof String text) || text.trim().isEmpty()) throw new SecurityException();
            options.add(answers);
            sizes.add(answers.length());
        }
        MemberForm.Quiz state=new MemberForm.Quiz(keys,sizes);
        LinearLayout panel=ui.card();
        class Steps {
            final int count=keys.size();
            boolean editing;
            void move(int to,boolean edit) {
                if (!ui.quizActive(panel) || !state.move(to)) return;
                editing=edit;
                draw();
            }
            void draw() {
                panel.removeAllViews();
                int index=state.position();
                String title=state.reviewing() ? "Έλεγχος απαντήσεων" : "Ερώτηση "+(index+1)+" από "+count;
                TextView heading=ui.label(panel,title,18,ACCENT,true);
                ui.focusQuiz(heading);
                TextView progress=ui.label(panel,total(),15,MUTED,false);
                progress.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
                if (state.reviewing()) { review(); return; }
                ui.label(panel,prompts.get(index),20,PAPER,true);
                List<Button> choices=new ArrayList<>();
                JSONArray answers=options.get(index);
                for (int i=0;i<answers.length();i++) {
                    int choice=i;
                    Button button=ui.action(panel,answers.optString(i),()->{
                        if (!ui.quizActive(panel) || !state.choose(index,choice)) return;
                        ui.markQuiz();
                        paint(choices,choice);
                        progress.setText(total());
                    },false);
                    button.setGravity(android.view.Gravity.START | android.view.Gravity.CENTER_VERTICAL);
                    choices.add(button);
                }
                paint(choices,state.selection(index));
                boolean last=index+1==count;
                if (editing || last) {
                    ui.action(panel,"Έλεγχος απαντήσεων",()->move(count,false),true);
                } else {
                    ui.action(panel,"Επόμενη ερώτηση",()->move(index+1,false),true);
                }
                if (!editing && index>0) ui.action(panel,"Προηγούμενη ερώτηση",()->move(index-1,false),false);
                if (!editing && !last) ui.action(panel,"Έλεγχος απαντήσεων",()->move(count,false),false);
            }
            String total() { return "Απαντήσεις · "+(count-state.missing().size())+" / "+count; }
            void paint(List<Button> choices,Integer picked) {
                for (int i=0;i<choices.size();i++) {
                    boolean active=picked!=null && i==picked;
                    Button b=choices.get(i);
                    ui.styleChoice(b,active);
                    b.setSelected(active);
                    b.setText((active ? "✓  " : "○  ")+options.get(state.position()).optString(i));
                    b.setContentDescription((active ? "Επιλεγμένη απάντηση · " : "")+options.get(state.position()).optString(i));
                }
            }
            void review() {
                List<Integer> missing=state.missing();
                if (!missing.isEmpty()) {
                    int first=missing.get(0);
                    ui.action(panel,"Πρώτη αναπάντητη ερώτηση · "+first,()->move(first-1,true),true);
                } else ui.label(panel,"Διάλεξε μια απάντηση για αλλαγή ή υπέβαλε στο τέλος.",15,MUTED,false);
                for (int i=0;i<count;i++) {
                    int pos=i;
                    Integer picked=state.selection(i);
                    String reply=picked==null ? "Χωρίς απάντηση" : options.get(i).optString(picked);
                    String caption=(i+1)+". "+prompts.get(i)+"\n"+reply;
                    Button row=ui.action(panel,caption,()->move(pos,true),false);
                    row.setGravity(android.view.Gravity.START | android.view.Gravity.CENTER_VERTICAL);
                    row.setContentDescription("Επεξεργασία · "+caption);
                    if (picked==null) row.setTextColor(ACCENT);
                }
                if (missing.isEmpty()) ui.action(panel,"Υποβολή απαντήσεων",()->{
                    if (!ui.quizActive(panel)) return;
                    List<Integer> values=state.take();
                    if (values==null) return;
                    JSONArray answers=new JSONArray();
                    for (int i=0;i<count;i++)
                        answers.put(object("question_id",keys.get(i),"selected_index",values.get(i)));
                    // Leave only a fresh read if the server response is lost.
                    ui.page("Έλεγχος υποβολής");
                    ui.button("Έλεγχος κατάστασης",refresh);
                    submit.accept(answers);
                },true);
            }
        }
        new Steps().draw();
    }
    private void score(JSONObject result, String classroom,boolean completed) {
        if (!(result.opt("score") instanceof Integer hits) || !(result.opt("total") instanceof Integer total)
                || total<1 || hits<0 || hits>total) throw new SecurityException();
        ui.page("Αποτέλεσμα");
        if (classroom != null) ui.accent(classroom);
        ui.accent(require(result,"score")+" / "+require(result,"total")+" σωστές απαντήσεις");
        JSONArray feedback = classroom==null ? null : result.optJSONArray("feedback");
        if (feedback != null) for (int i=0;i<feedback.length();i++) {
            JSONObject item = feedback.optJSONObject(i);
            ui.title("Ερώτηση "+(i+1)+(item.optBoolean("correct") ? " · Σωστά" : " · Δες ξανά"));
            ui.text(value(item,"explanation"));
        }
        ui.primary(classroom==null ? "Η διαδρομή μου" : "Οι τάξεις μου",
                ()->ui.schoolLink(classroom==null ? Route.JOURNEY : Route.CLASSES));
        ui.button("Αρχική",ui::home);
        if (completed) ui.schoolCompleted("Μπράβο!",(classroom==null ? "Ολοκλήρωσες την αξιολόγηση." :
                "Ολοκλήρωσες το εβδομαδιαίο κουίζ.")+"\n"+hits+" / "+total+" σωστές απαντήσεις",classroom==null);
    }
    private Button schoolSwitch() {
        boolean external="fan".equals(ui.role);
        return ui.button(external ? "Επόμενο μάθημα" : "Οι τάξεις μου",
                ()->ui.schoolLink(external ? Route.LESSON : Route.CLASSES));
    }
    private void intro(String title,String detail) {
        if (ui.practiceAllowed() && ui.getApplication() instanceof ReadingHost host)
            host.journeyIntro(ui,title,detail);
    }
    private void journeyLinks() {
        ui.group(ui.button("Ανανέωση",this::journey),schoolSwitch());
    }
    void journey() {
        if (!ui.practiceAllowed()) return;
        ui.section(Route.JOURNEY.title,Route.JOURNEY);
        journeyLinks();
        ui.get(HUB+"training-enrollment",r -> {
            String state=require(r,"status");
            // Keep the refresh action available if the subsequent read is interrupted.
            if ("enrolled".equals(state)) {
                delivery(object("operation","read"));
                return;
            }
            ui.section(Route.JOURNEY.title,Route.JOURNEY);
            if ("not_started".equals(state)) {
                intro("Το πρώτο σου μάθημα","Διάβασε το μάθημα, δοκίμασε τις γνώσεις σου και δες την πρόοδό σου.");
                ui.primary("Εγγραφή στη σχολή",() -> ui.post(HUB+"training-enrollment/start",null,x -> journey()));
            } else ui.text("Η σχολή ελέγχει την προηγούμενη πρόοδό σου.");
            journeyLinks();
        });
    }
    private JSONObject operation(String verb, JSONObject unit) {
        return object("operation",verb,"assignment_id",require(unit,"assignment_id"),
                "unit_version_id",require(unit,"unit_version_id"));
    }
    private void delivery(JSONObject body) { delivery(body,null); }
    private void delivery(JSONObject body,JSONObject source) {
        ui.post(HUB+"training-delivery",body,r -> {
            String state = require(r,"status");
            if ("ready".equals(state) || "assessed".equals(state) || "complete".equals(value(body,"operation")) && "released".equals(state)) {
                if (!require(body,"assignment_id").equals(require(r,"assignment_id")) ||
                    !require(body,"unit_version_id").equals(require(r,"unit_version_id"))) throw new SecurityException();
            }
            if ("assessed".equals(state) && source!=null) {
                // Personal submit only. Keep the question snapshot inside this one response callback.
                if (ui.practiceAllowed() && ui.getApplication() instanceof ReadingHost host)
                    host.assessment(ui,r,source,body);
                return;
            }
            if ("ready".equals(state) || "assessed".equals(state)) ui.page(Route.JOURNEY.title);
            else ui.section(Route.JOURNEY.title,Route.JOURNEY);
            switch (state) {
                case "not_released", "no_approved_unit" -> {
                    intro("Σε ποια γλώσσα;","no_approved_unit".equals(state)
                            ? "Δεν υπάρχει ακόμη εγκεκριμένη ενότητα. Δοκίμασε άλλη γλώσσα ή έλεγξε ξανά αργότερα."
                            : "Επίλεξε γλώσσα για την πρώτη διαθέσιμη ενότητα.");
                    ui.group(ui.primary("Ελληνικά",() -> delivery(object("operation","release","locale","el"))),
                            ui.button("English",() -> delivery(object("operation","release","locale","en"))));
                }
                case "ready" -> questions(r,this::journey,answers -> delivery(object("operation","submit",
                    "assignment_id",require(r,"assignment_id"),"unit_version_id",require(r,"unit_version_id"),"answers",answers),r));
                case "assessed" -> score(r,null,"submit".equals(value(body,"operation")));
                case "released" -> {
                    if (!ui.practiceAllowed() || !(ui.getApplication() instanceof ReadingHost host)) return;
                    host.unit(ui,r,"complete".equals(value(body,"operation")),()->{
                        ui.page("Ολοκλήρωση μαθήματος");
                        ui.button("Έλεγχος κατάστασης",this::journey);
                        delivery(operation("complete",r));
                    },()->delivery(operation("assessment",r)),()->delivery(operation("advance",r)));
                }
                case "locked","no_approved_next_unit" -> {
                    intro("Ώρα για εξάσκηση","locked".equals(state) ? "Η ενότητα δεν έχει ξεκλειδώσει ακόμη." :
                            "Η επόμενη ενότητα δεν έχει εγκριθεί ακόμη.");
                    ui.primary("Εξάσκηση ανά θέση",()->ui.schoolLink(Route.PRACTICE));
                }
                default -> ui.text("Η σχολή ελέγχει τη διαθεσιμότητα της ενότητάς σου.");
            }
            String operation=require(body,"operation");
            if ("set_reminders".equals(operation) && !body.opt("reminders_enabled").equals(r.opt("quiz_reminders_enabled")))
                throw new SecurityException();
            if (r.opt("quiz_reminders_enabled") instanceof Boolean enabled) reminder(enabled);
            if (!"ready".equals(state) && !"assessed".equals(state)) journeyLinks();
        });
    }
    private void reminder(boolean enabled) {
        LinearLayout row=ui.card();
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(android.view.Gravity.CENTER_VERTICAL);
        LinearLayout description=new LinearLayout(ui);
        description.setOrientation(LinearLayout.VERTICAL);
        row.addView(description,new LinearLayout.LayoutParams(0,-2,1));
        String title="Υπενθύμιση για το τεστ", detail="Μετά από 48 ώρες, αν εκκρεμεί.";
        ui.label(description,title,15,PAPER,true).setPadding(0,0,0,ui.dp(3));
        ui.label(description,detail,14,MUTED,false).setPadding(0,0,0,0);
        description.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
        Switch toggle=new Switch(ui);
        toggle.setContentDescription(title+". "+detail);
        toggle.setMinHeight(ui.dp(48));
        toggle.setSwitchMinWidth(ui.dp(48));
        toggle.setChecked(enabled);
        toggle.setThumbTintList(ColorStateList.valueOf(enabled ? ACCENT : MUTED));
        toggle.setTrackTintList(ColorStateList.valueOf(enabled ? 0xff406d26 : 0xff464a46));
        row.addView(toggle);
        // Keep the last confirmed value until the server returns the preference.
        toggle.setOnCheckedChangeListener((v,checked)->{
            if (checked==enabled) return;
            toggle.setChecked(enabled);
            if (!ui.quizActive(v)) return;
            ui.page("Ρύθμιση υπενθύμισης");
            ui.button("Έλεγχος κατάστασης",this::journey);
            delivery(object("operation","set_reminders","reminders_enabled",!enabled));
        });
        row.setOnClickListener(v->toggle.performClick());
        row.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
    }
}
