package cy.lefteria.member;

import android.view.View;
import cy.lefteria.member.MemberNavigation.Route;
import cy.lefteria.member.MemberNavigation.PracticeTarget;
import android.widget.Button;
import android.widget.TextView;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.*;
import java.util.function.Consumer;
import org.json.*;
import static cy.lefteria.member.MemberApi.*;

/** Writes always use the current server's own content, revision and assignment identifiers. */
final class Learning {
    interface ReadingHost { void practice(MemberActivity ui,PracticeTarget target); }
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
            if ("active".equals(state)) ui.schoolHome();
            else ui.text("Για ενεργοποίηση ή ανανέωση επικοινώνησε με τη σχολή.");
            ui.schoolNoticesEntry();
            ui.button("Ανανέωση κατάστασης",ui::home);
            ui.continueLearning(destination,target);
        });
    }
    void classes() {
        if (!MemberActivity.SCHOOL || !"player".equals(ui.role)) return;
        ui.section(Route.CLASSES.title,Route.CLASSES);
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
            if ("player".equals(actor)) ui.accent(owner.label);
            JSONObject item = page.optJSONObject("next");
            if (item == null) { ui.text("Δεν υπάρχει άλλο διαθέσιμο μάθημα."); return; }
            owner.verify(value(item,"organization_id"));
            if (!audience.equals(value(item,"audience"))) throw new SecurityException();
            ui.title(require(item,"title"));
            ui.text(require(item,"body"));
            String id = require(item,"id"), revision = require(item,"revision_id");
            JSONObject payload = object("content_id",id,"revision_id",revision);
            ui.primary("Ολοκλήρωση μαθήματος",() -> {
                if (!actor.equals(ui.role)) throw new SecurityException();
                ui.post(complete,payload,r -> {
                    owner.verify(value(r,"organization_id"));
                    if (!actor.equals(ui.role) || !audience.equals(value(r,"audience")) ||
                        !id.equals(value(r,"completed_id")) || !revision.equals(value(r,"completed_revision_id")))
                        throw new SecurityException();
                    article(owner);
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
            questions(quiz, answers -> ui.post(HUB+"player-quizzes/submit"+owner.query,
                    object("quiz_id",id,"answers",answers),result -> {
                owner.verify(value(result,"organization_id"));
                if (!owner.allowsClassroom(MemberActivity.SCHOOL,ui.role) || !id.equals(value(result,"quiz_id")) ||
                        !result.optBoolean("submitted")) throw new SecurityException();
                score(result,owner.label);
            }));
        });
    }
    private void questions(JSONObject quiz, Consumer<JSONArray> submit) {
        JSONArray questions = array(quiz,"questions");
        if (questions.length()==0 || questions.length()>50) throw new SecurityException();
        Map<String,Integer> choices = new LinkedHashMap<>();
        List<String> keys=new ArrayList<>();
        List<TextView> headings=new ArrayList<>();
        ui.markQuiz();
        TextView progress=ui.title("");
        progress.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        class Progress {
            Button next,send;
            void update() {
                List<Integer> missing=MemberForm.unanswered(keys,choices);
                progress.setText("Απαντήσεις · "+(keys.size()-missing.size())+" / "+keys.size());
                next.setVisibility(missing.isEmpty() ? View.GONE : View.VISIBLE);
                if (!missing.isEmpty()) next.setText("Πρώτη αναπάντητη ερώτηση · "+missing.get(0));
                send.setEnabled(missing.isEmpty());
                send.setAlpha(missing.isEmpty() ? 1f : .55f);
            }
        }
        Progress state=new Progress();
        for (int i=0;i<questions.length();i++) {
            JSONObject q=questions.optJSONObject(i);
            String key=require(q,"id");
            JSONArray options=array(q,"choices");
            if (options.length()==0) throw new SecurityException();
            keys.add(key);
            TextView heading=ui.title((i+1)+". "+require(q,"prompt"));
            heading.setFocusableInTouchMode(true);
            headings.add(heading);
            ui.choices(options,index -> {
                choices.put(key,index);
                state.update();
            });
        }
        state.next=ui.button("Πρώτη αναπάντητη ερώτηση",() -> {
            List<Integer> missing=MemberForm.unanswered(keys,choices);
            if (!missing.isEmpty()) ui.revealQuestion(headings.get(missing.get(0)-1));
        });
        state.send=ui.primary("Υποβολή απαντήσεων",() -> {
            if (keys.size()!=choices.size() || !MemberForm.unanswered(keys,choices).isEmpty()) return;
            JSONArray answers=new JSONArray();
            for (String id:keys)
                answers.put(object("question_id",id,"selected_index",choices.get(id)));
            submit.accept(answers);
        });
        state.update();
    }
    private void score(JSONObject result, String classroom) {
        ui.page("Αποτέλεσμα");
        if (classroom != null) ui.accent(classroom);
        ui.accent(require(result,"score")+" / "+require(result,"total")+" σωστές απαντήσεις");
        JSONArray feedback = result.optJSONArray("feedback");
        if (feedback != null) for (int i=0;i<feedback.length();i++) {
            JSONObject item = feedback.optJSONObject(i);
            ui.title("Ερώτηση "+(i+1)+(item.optBoolean("correct") ? " · Σωστά" : " · Δες ξανά"));
            ui.text(value(item,"explanation"));
        }
        ui.primary("Επιστροφή στη σχολή",ui::home);
    }
    void journey() {
        ui.get(HUB+"training-enrollment",r -> {
            ui.section(Route.JOURNEY.title,Route.JOURNEY);
            switch (require(r,"status")) {
                case "not_started" -> ui.primary("Εγγραφή στη σχολή",() ->
                        ui.post(HUB+"training-enrollment/start",null,x -> journey()));
                case "enrolled" -> delivery(object("operation","read"));
                default -> ui.text("Η σχολή ελέγχει την προηγούμενη πρόοδό σου.");
            }
        });
    }
    private JSONObject operation(String verb, JSONObject unit) {
        return object("operation",verb,"assignment_id",require(unit,"assignment_id"),
                "unit_version_id",require(unit,"unit_version_id"));
    }
    private void delivery(JSONObject body) {
        ui.post(HUB+"training-delivery",body,r -> {
            String state = require(r,"status");
            if ("ready".equals(state) || "assessed".equals(state) || "complete".equals(value(body,"operation")) && "released".equals(state)) {
                if (!require(body,"assignment_id").equals(require(r,"assignment_id")) ||
                    !require(body,"unit_version_id").equals(require(r,"unit_version_id"))) throw new SecurityException();
            }
            if ("ready".equals(state) || "assessed".equals(state)) ui.page(Route.JOURNEY.title);
            else ui.section(Route.JOURNEY.title,Route.JOURNEY);
            switch (state) {
                case "not_released", "no_approved_unit" -> {
                    ui.text("Επίλεξε γλώσσα για την πρώτη διαθέσιμη ενότητα.");
                    ui.primary("Ελληνικά",() -> delivery(object("operation","release","locale","el")));
                    ui.button("English",() -> delivery(object("operation","release","locale","en")));
                }
                case "ready" -> questions(r,answers -> delivery(object("operation","submit",
                    "assignment_id",require(r,"assignment_id"),"unit_version_id",require(r,"unit_version_id"),"answers",answers)));
                case "assessed" -> score(r,null);
                case "released" -> unit(r);
                case "locked" -> ui.text("Η ενότητα δεν έχει ξεκλειδώσει ακόμη.");
                case "no_approved_next_unit" -> ui.text("Η επόμενη ενότητα δεν έχει εγκριθεί ακόμη.");
                default -> ui.text("Η σχολή ελέγχει τη διαθεσιμότητα της ενότητάς σου.");
            }
            if (!"ready".equals(state)) ui.button("Ανανέωση",this::journey);
        });
    }
    private void unit(JSONObject unit) {
        JSONObject lesson = unit.optJSONObject("lesson"), clock = unit.optJSONObject("clock");
        ui.accent("Ενότητα "+require(unit,"unit_number")+" · "+require(unit,"estimated_minutes")+" λεπτά");
        ui.title(require(lesson,"title"));
        ui.text(require(unit,"objective")); ui.text(require(lesson,"body"));
        if (unit.isNull("lesson_completed_at"))
            ui.primary("Ολοκλήρωση μαθήματος",() -> delivery(operation("complete",unit)));
        else if (unit.isNull("assessment")) {
            if (clock.optBoolean("quiz_ready"))
                ui.primary("Έναρξη αξιολόγησης",() -> delivery(operation("assessment",unit)));
            else ui.text("Η αξιολόγηση ανοίγει στις "+date(require(clock,"quiz_at")));
        } else {
            JSONObject grade = unit.optJSONObject("assessment");
            ui.accent(require(grade,"score")+" / "+require(grade,"total")+" σωστές απαντήσεις");
            if (clock.optBoolean("next_ready")) ui.primary("Επόμενη ενότητα",() -> delivery(operation("advance",unit)));
            else ui.text("Επόμενη ενότητα στις "+date(require(clock,"next_at")));
        }
    }
}
