package cy.lefteria.member;

import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.graphics.Matrix;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.function.Consumer;
import org.json.JSONObject;

import static cy.lefteria.member.ClubCoachFeedback.*;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberApi.fields;
import static cy.lefteria.member.MemberNavigation.Route.PLAYERS;

/** One coach visit. No draft, confirmation, selected player or guardian report is saved on the device. */
final class ClubCoachFeedbackUI {
    private static final int PAGE=25;
    private static final int INPUT=InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;
    private final MemberActivity ui;
    private final String actor;
    private final Runnable back;
    private String organization,query="";
    private int start;

    private ClubCoachFeedbackUI(MemberActivity ui,Runnable back,String actor) {
        this.ui=ui;
        this.back=back;
        this.actor=actor;
    }

    static void open(MemberActivity ui,Runnable back) {
        if (SCHOOL || !"coach".equals(ui.role)) return;
        String actor=ui.coachActor();
        if (actor!=null) new ClubCoachFeedbackUI(ui,back,actor).load();
    }

    private boolean current() { return "coach".equals(ui.role) && actor.equals(ui.coachActor()); }
    private void screen(String title,Runnable parent) {
        ui.section("",PLAYERS);
        ui.returnTo(parent);
        if (!title.isEmpty()) ClubDirectory.heading(ui,title);
    }

    private void load() {
        if (!current()) return;
        screen("Οι παίκτες μου",back);
        Button retry=ui.button("Ανανέωση παικτών",this::load);
        ui.coachRequest(TARGETS,null,raw->{
            if (!current()) return;
            List<Target> players=targets(fields(raw));
            if (players.isEmpty()) {
                ui.text("Δεν υπάρχουν παίκτες στις ομάδες σου.");
                return;
            }
            retry.setVisibility(View.GONE);
            roster(players);
        });
    }

    private void roster(List<Target> players) {
        EditText search=new EditText(ui);
        search.setInputType(INPUT);
        search.setSingleLine(true);
        search.setTextSize(16);
        search.setTypeface(ui.clubFont("club_body"));
        search.setHint("Όνομα ή οργανισμός");
        search.setContentDescription("Αναζήτηση με όνομα ή οργανισμό");
        search.setTextColor(PAPER);
        search.setHintTextColor(MUTED);
        search.setPadding(ui.dp(14),0,ui.dp(14),0);
        search.setMinHeight(ui.dp(52));
        search.setBackground(surface(0xff191919,16));
        Drawable lens=ui.getDrawable(android.R.drawable.ic_menu_search).mutate();
        lens.setTint(MUTED);
        lens.setBounds(0,0,ui.dp(22),ui.dp(22));
        search.setCompoundDrawablesRelative(lens,null,null,null);
        search.setCompoundDrawablePadding(ui.dp(10));
        protect(search,120);
        search.setText(query);
        ui.illustration(search);
        LinearLayout filters=ClubDirectory.column(ui);
        ui.illustration(filters);
        LinearLayout rows=ClubDirectory.column(ui);
        rows.setPadding(0,ui.dp(12),0,0);
        ui.illustration(rows);
        var blocked=ambiguous(players);
        String[] owners={null,ClubAgenda.ACADEMY,ClubAgenda.TEAM};
        Button[] choices=new Button[owners.length];
        Runnable display=()->{
            if (!current()) return;
            for (int i=0;i<choices.length;i++) {
                boolean chosen=java.util.Objects.equals(owners[i],organization);
                ui.styleChoice(choices[i],chosen);
                choices[i].setSelected(chosen);
            }
            var matches=new ArrayList<Target>();
            for (var player:players) if (player.matches(organization,query)) matches.add(player);
            if (start>=matches.size()) start=0;
            rows.removeAllViews();
            for (int i=start;i<Math.min(start+PAGE,matches.size());i++) {
                Target player=matches.get(i);
                if (blocked.contains(player.labelKey())) {
                    ui.label(rows,player.name()+" · "+ClubAgenda.label(player.owner()),17,PAPER,true);
                    ui.label(rows,"Συνωνυμία. Ζήτησε από τη Διοίκηση να ξεχωρίσει τα ονόματα.",15,MUTED,false);
                    continue;
                }
                ClubDirectory.row(ui,rows,player.name(),ClubAgenda.label(player.owner()),
                        R.drawable.member_shirt,()->profile(player));
            }
            if (matches.isEmpty()) ui.label(rows,"Δεν βρέθηκε παίκτης.",16,MUTED,false);
            if (matches.size()>PAGE) {
                ui.label(rows,(start+1)+"–"+Math.min(start+PAGE,matches.size())+" από "+matches.size(),14,ACCENT,true);
                if (start>0) ui.action(rows,"Προηγούμενοι",()->{ start-=PAGE; load(); },false);
                if (start+PAGE<matches.size()) ui.action(rows,"Επόμενοι",()->{ start+=PAGE; load(); },false);
            }
        };
        for (int i=0;i<owners.length;i++) {
            String owner=owners[i];
            choices[i]=ui.action(filters,owner==null ? "Όλοι" : ClubAgenda.label(owner),
                    ()->{ organization=owner; start=0; display.run(); },false);
            choices[i].setTextSize(14);
        }
        ui.group(filters,choices);
        MemberActivity.watch(search,()->{
            query=search.getText().toString();
            start=0;
            display.run();
        });
        display.run();
        ui.button("Ανανέωση παικτών",this::load);
    }

    private GradientDrawable surface(int fill,int radius) {
        GradientDrawable background=new GradientDrawable();
        background.setColor(fill);
        background.setCornerRadius(ui.dp(radius));
        return background;
    }

    // Only the shirt is visible. The directory supplies neither a portrait nor a shirt number.
    private void hero(Target player) {
        FrameLayout hero=new FrameLayout(ui);
        hero.setBackground(surface(0xff151515,20));
        hero.setClipToOutline(true);
        ImageView shirt=new ImageView(ui) {
            @Override protected void onSizeChanged(int w,int h,int oldW,int oldH) {
                super.onSizeChanged(w,h,oldW,oldH);
                Drawable image=getDrawable();
                if (image==null || w==0 || h==0) return;
                int width=image.getIntrinsicWidth(),height=image.getIntrinsicHeight();
                float scale=Math.max((float)w/width,h/(height*.60f));
                Matrix crop=new Matrix();
                crop.setScale(scale,scale);
                crop.postTranslate(w-width*scale,h-height*scale);
                setImageMatrix(crop);
            }
        };
        shirt.setScaleType(ImageView.ScaleType.MATRIX);
        shirt.setImageResource(ui.clubImage("club_home_player"));
        shirt.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        shirt.setForeground(new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT,
                new int[]{0xfa080808,0xd0080808,0x27080808}));
        hero.addView(shirt,-1,-1);
        LinearLayout copy=ClubDirectory.column(ui);
        copy.setMinimumHeight(ui.dp(165));
        copy.setGravity(Gravity.BOTTOM);
        copy.setPadding(ui.dp(17),ui.dp(17),ui.dp(34),ui.dp(17));
        TextView club=ui.label(copy,ClubAgenda.label(player.owner()).toUpperCase(Locale.forLanguageTag("el-GR")),13,ACCENT,true);
        club.setLetterSpacing(.08f);
        TextView name=ui.label(copy,player.name(),32,PAPER,true);
        name.setAccessibilityHeading(true);
        name.setShadowLayer(ui.dp(4),0,ui.dp(1),INK);
        hero.addView(copy,-1,-2);
        ui.illustration(hero);
    }

    private void profile(Target player) {
        if (!current()) return;
        screen("Καθοδήγηση",this::load);
        hero(player);
        LinearLayout goalsRow=ClubDirectory.column(ui);
        ui.illustration(goalsRow);
        ClubDirectory.row(ui,goalsRow,"Στόχοι ανάπτυξης","Προβολή στόχων",R.drawable.member_awards,()->profile(player));
        LinearLayout actions=ClubDirectory.column(ui);
        ui.illustration(actions);
        ClubDirectory.row(ui,actions,"Ιδιωτική καθοδήγηση","Μήνυμα μόνο στον παίκτη",
                R.drawable.member_messages,()->compose(player));
        ClubDirectory.row(ui,actions,"Αναφορά στην οικογένεια","Μόνο για τους κηδεμόνες",
                R.drawable.member_report,()->family(player,""));
        ui.coachRequest(player.goalsPath(),null,raw->{
            if (!current()) return;
            List<Goal> items;
            try { items=goals(player,fields(raw)); }
            catch (RuntimeException invalid) { ui.hint("Δεν επιβεβαιώθηκαν οι στόχοι ανάπτυξης."); return; }
            long done=items.stream().filter(Goal::completed).count();
            goalsRow.removeAllViews();
            ClubDirectory.row(ui,goalsRow,"Στόχοι ανάπτυξης",items.isEmpty() ? "Δεν υπάρχουν στόχοι" :
                    done+" από "+items.size()+" ολοκληρωμένοι",R.drawable.member_awards,()->summary(player,items));
        });
    }

    private void summary(Target player,List<Goal> items) {
        if (!current()) return;
        screen("Στόχοι ανάπτυξης",()->profile(player));
        playerRow(player);
        if (items.isEmpty()) ui.text("Δεν έχουν καταχωριστεί στόχοι ανάπτυξης.");
        for (Goal item:items) {
            String category=switch (item.category()) {
                case "physical" -> "Φυσική κατάσταση";
                case "technical" -> "Τεχνική";
                case "tactical" -> "Τακτική";
                case "mental" -> "Νοοτροπία";
                case "social" -> "Συνεργασία";
                default -> "Γενικός στόχος";
            };
            LinearLayout panel=ui.card();
            ui.label(panel,category,14,ACCENT,true);
            ui.label(panel,item.title(),18,PAPER,true).setAccessibilityHeading(true);
            ui.label(panel,(item.completed() ? "Ολοκληρώθηκε" : "Σε εξέλιξη")+" · "+item.progress()+"%",15,MUTED,false);
            android.widget.ProgressBar bar=new android.widget.ProgressBar(ui,null,android.R.attr.progressBarStyleHorizontal);
            bar.setMax(100);
            bar.setProgress(item.progress());
            bar.setProgressTintList(ColorStateList.valueOf(ACCENT));
            bar.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            panel.addView(bar,-1,ui.dp(10));
            if (item.due()!=null) ui.label(panel,"Έως "+item.due().format(
                    DateTimeFormatter.ofPattern("dd/MM/yyyy",Locale.ROOT)),14,MUTED,false);
        }
    }

    private void playerRow(Target player) {
        LinearLayout row=ClubDirectory.column(ui);
        ui.illustration(row);
        ClubDirectory.row(ui,row,player.name(),ClubAgenda.label(player.owner()),R.drawable.member_shirt,null);
    }

    private void step(Target player,int index,String title) {
        screen(title,()->profile(player));
        ui.progress(index,3,"Καθοδήγηση · Βήμα "+index+" από 3");
        playerRow(player);
    }

    private void protect(EditText field,int limit) {
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.setSaveEnabled(false);
        field.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
        field.setFilters(new InputFilter[]{new InputFilter.LengthFilter(limit)});
    }
    private EditText editor(String label,int limit,int lines,String initial) {
        EditText field=ui.input(label,INPUT|InputType.TYPE_TEXT_FLAG_CAP_SENTENCES|InputType.TYPE_TEXT_FLAG_MULTI_LINE);
        field.setTypeface(ui.clubFont("club_body"));
        field.setTextSize(16);
        field.setGravity(Gravity.TOP|Gravity.START);
        field.setMinLines(lines);
        field.setMaxLines(10);
        protect(field,limit);
        field.setText(initial);
        return field;
    }

    private void compose(Target player) {
        if (!current()) return;
        step(player,1,"Προσωπική καθοδήγηση");
        class Language {
            String selected="el";
            final Button greek=ui.primary("Ελληνικά",()->choose("el"));
            final Button english=ui.button("Αγγλικά",()->choose("en"));
            void choose(String code) {
                selected=code;
                boolean el=code.equals("el");
                ui.styleChoice(greek,el);
                ui.styleChoice(english,!el);
                greek.setSelected(el);
                english.setSelected(!el);
            }
        }
        Language language=new Language();
        language.choose("el");
        ui.group(language.greek,language.english);
        EditText observation=editor("Τι παρατήρησες;",500,3,"");
        EditText focus=editor("Σε τι να επικεντρωθεί;",500,3,"");
        ui.text("Από 5 έως 500 χαρακτήρες ανά πεδίο, χωρίς αλλαγές γραμμής.");
        ui.primary("Αποθήκευση προσχεδίου",()->{
            if (!current()) return;
            String observed=observation.getText().toString().trim(),next=focus.getText().toString().trim();
            if (!valid(observed,5,500) || !valid(next,5,500)) {
                EditText wrong=!valid(observed,5,500) ? observation : focus;
                wrong.setError("Γράψε 5 έως 500 χαρακτήρες σε μία παράγραφο.");
                wrong.requestFocus();
                return;
            }
            submit(create(actor,player,observed,next,language.selected),
                    draft->review(draft,observed+" "+next));
        });
    }

    private void review(Draft draft,String text) {
        if (!current()) return;
        step(draft.player,2,"Έλεγχος μηνύματος");
        ui.label(ui.card(),text,17,PAPER,false);
        ui.button("Επεξεργασία",()->edit(draft,text));
        ui.text("Με την έγκριση κλειδώνεις το τελικό κείμενο. Η αποστολή γίνεται στο επόμενο βήμα.");
        boolean ready=valid(text,30,1600);
        if (!ready) ui.accent("Χρειάζονται τουλάχιστον 30 χαρακτήρες. Επίλεξε επεξεργασία.");
        Button approve=ui.primary("Έγκριση κειμένου",()->{
            if (current() && ready) submit(draft.approve(text,true),this::release);
        });
        enable(approve,ready);
    }

    private void edit(Draft draft,String previous) {
        if (!current()) return;
        screen("Επεξεργασία",()->review(draft,previous));
        playerRow(draft.player);
        EditText field=editor("Τελικό μήνυμα · 30 έως 1.600 χαρακτήρες",1600,7,previous);
        ui.primary("Έλεγχος μηνύματος",()->{
            String finalText=field.getText().toString().trim();
            if (!valid(finalText,30,1600)) {
                field.setError("Γράψε 30 έως 1.600 χαρακτήρες χωρίς αλλαγές γραμμής.");
                return;
            }
            review(draft,finalText);
        });
    }

    private static void enable(Button button,boolean enabled) {
        button.setEnabled(enabled);
        button.setAlpha(enabled ? 1f : .52f);
    }

    private void release(Approved signed) {
        if (!current()) return;
        step(signed.player(),3,"Αποστολή στον παίκτη");
        ui.label(ui.card(),signed.text,17,PAPER,false);
        CheckBox confirmation=new CheckBox(ui);
        confirmation.setText("Αποστολή μόνο στον παίκτη "+signed.player().name());
        confirmation.setTypeface(ui.clubFont("club_bold"));
        confirmation.setButtonTintList(ColorStateList.valueOf(ACCENT));
        confirmation.setTextSize(16);
        confirmation.setTextColor(PAPER);
        confirmation.setSaveEnabled(false);
        confirmation.setMinHeight(ui.dp(56));
        ui.illustration(confirmation);
        Button send=ui.primary("Αποστολή στον παίκτη",()->{
            if (current() && confirmation.isChecked()) submit(signed.send(true),target->completed(target,false));
        });
        enable(send,false);
        confirmation.setOnCheckedChangeListener((box,on)->enable(send,on));
    }

    private void family(Target player,String previous) {
        if (!current()) return;
        screen("Αναφορά στην οικογένεια",()->profile(player));
        playerRow(player);
        EditText field=editor("Κείμενο για τους συνδεδεμένους κηδεμόνες",1600,6,previous);
        ui.text("Η αναφορά θα είναι ορατή στους συνδεδεμένους κηδεμόνες του παίκτη.");
        ui.primary("Προεπισκόπηση",()->{
            String text=field.getText().toString().trim();
            if (!validReport(text)) {
                field.setError("Γράψε την αναφορά σου με έως 1.600 χαρακτήρες.");
                return;
            }
            if (current()) preview(new Report(actor,player,text));
        });
    }

    private void preview(Report report) {
        screen("Προεπισκόπηση",()->family(report.player,report.text));
        playerRow(report.player);
        ui.label(report.text,17,PAPER,false);
        ui.text("Η αναφορά θα είναι ορατή στους συνδεδεμένους κηδεμόνες του παίκτη.");
        ui.button("Επεξεργασία",()->family(report.player,report.text));
        ui.primary("Κοινοποίηση στους κηδεμόνες",()->{
            if (!current() || ui.dialogOpen()) return;
            ui.showClubDialog(new AlertDialog.Builder(ui)
                    .setTitle("Κοινοποίηση αναφοράς")
                    .setMessage(report.player.name()+" · "+ClubAgenda.label(report.player.owner())+
                            "\n\nΚοινοποίηση μόνο στους συνδεδεμένους κηδεμόνες;")
                    .setNegativeButton("Ακύρωση",null)
                    .setPositiveButton("Κοινοποίηση",(dialog,which)->{
                        if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !current()) return;
                        submit(report.publish(true),target->completed(target,true));
                    }));
        });
    }

    private void completed(Target player,boolean family) {
        screen(family ? "Η αναφορά κοινοποιήθηκε" : "Το μήνυμα στάλθηκε",this::load);
        playerRow(player);
        ui.text(family ? "Η αναφορά είναι διαθέσιμη στους συνδεδεμένους κηδεμόνες." :
                "Ο παίκτης θα βρει την καθοδήγηση στην ενότητα «Μηνύματα προπονητή».");
        ui.button("Οι παίκτες μου",this::load);
    }

    private <T> void submit(Action<T> action,Consumer<T> verified) {
        if (!current()) return;
        // Remove the previous button and its draft before the first network call.
        screen("Έλεγχος ανάθεσης",this::load);
        ui.button("Επιστροφή στους παίκτες",this::load);
        ui.coachRequest(TARGETS,null,raw->{
            if (!current()) return;
            Map<String,Object> command;
            try { command=action.take(ui.coachActor(),ui.role,targets(fields(raw))); }
            catch (RuntimeException changed) {
                ui.hint("Η ανάθεση άλλαξε ή δεν επιβεβαιώθηκε. Επίλεξε ξανά παίκτη.");
                return;
            }
            screen("Επιβεβαίωση",this::load);
            ui.text("Αν διακοπεί η σύνδεση, το αποτέλεσμα παραμένει ανεπιβεβαίωτο. Έλεγξέ το πριν επαναλάβεις την ενέργεια.");
            ui.button("Επιστροφή στους παίκτες",this::load);
            ui.coachRequest(action.path,new JSONObject(command),response->{
                if (!current()) return;
                T result;
                try { result=action.receipt(ui.coachActor(),ui.role,fields(response)); }
                catch (RuntimeException invalid) {
                    ui.hint("Δεν επιβεβαιώθηκε το αποτέλεσμα.");
                    return;
                }
                verified.accept(result);
            });
        });
    }
}
