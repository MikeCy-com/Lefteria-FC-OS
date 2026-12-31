package cy.lefteria.member;

import android.app.AlertDialog;
import android.graphics.drawable.GradientDrawable;
import android.text.InputType;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import java.time.format.DateTimeFormatter;
import java.util.Locale;
import java.util.function.Consumer;

import cy.lefteria.member.ClubParticipation.Edit;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.ClubParticipation.*;

/** The family and player views share a ballot, keyed by account rather than child. */
final class ClubParticipationUI {
    private final MemberActivity ui;
    private final ClubParticipation data;
    private final String title;
    private final Runnable back,refresh;
    private final Consumer<Edit> commit;
    private final String[] draft={"","","","",""};
    private final EditText[] fields=new EditText[5];
    private View origin;

    static void open(MemberActivity ui,ClubParticipation data,String title,Runnable back,Runnable refresh,
                     Consumer<Edit> commit) {
        if (SCHOOL || !data.role.equals(ui.role)) return;
        new ClubParticipationUI(ui,data,title,back,refresh,commit).render(false);
    }
    private ClubParticipationUI(MemberActivity ui,ClubParticipation data,String title,Runnable back,Runnable refresh,
                                Consumer<Edit> commit) {
        this.ui=ui;
        this.data=data;
        this.title=title;
        this.back=back;
        this.refresh=refresh;
        this.commit=commit;
    }
    private boolean active() {
        return data.role.equals(ui.role) && origin!=null && origin.isAttachedToWindow() && origin.isShown();
    }
    private boolean stackFields() {
        var config=ui.getResources().getConfiguration();
        return config.screenWidthDp<355 || config.fontScale>1.18f;
    }
    private GradientDrawable surface(int color,int radius) {
        var shape=new GradientDrawable();
        shape.setCornerRadius(ui.dp(radius));
        shape.setColor(color);
        return shape;
    }
    private void render(boolean ballot) {
        if (origin!=null && !active()) return;
        for (int i=0;i<fields.length;i++) if (fields[i]!=null) {
            draft[i]=fields[i].getText().toString();
            fields[i]=null;
        }
        ui.section("",MemberNavigation.Route.CALENDAR);
        ui.returnTo(back);
        ClubDirectory.heading(ui,ballot?"Παίκτης του αγώνα":"Μετά τον αγώνα");
        hero();
        ClubDirectory.tabs(ui,"Στατιστικά","Ψήφος MVP",ballot,
                ()->{ if (ballot) render(false); },()->{ if (!ballot) render(true); });
        if (ballot) ballot(); else reports();
        ui.button("Ανανέωση",()->{ if (active()) refresh.run(); });
    }

    private void hero() {
        var frame=new FrameLayout(ui);
        frame.setBackground(surface(0xff191919,18));
        frame.setClipToOutline(true);
        var image=new ImageView(ui);
        image.setImageResource(ui.clubImage("parent".equals(data.role)?"club_home_family":"club_home_player"));
        image.setScaleType(ImageView.ScaleType.CENTER_CROP);
        image.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        frame.addView(image,-1,-1);
        var labels=ClubDirectory.column(ui);
        labels.setPadding(ui.dp(16),ui.dp(60),ui.dp(16),ui.dp(12));
        labels.setBackground(new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
                new int[]{0x22000000,0xd2000000,0xf0080808}));
        ui.label(labels,ClubAgenda.label(data.owner)+" · "+ClubAgenda.dateLabel(data.date),14,ACCENT,true);
        ui.label(labels,title,28,PAPER,true);
        if (data.approved!=null) ui.label(labels,"Εγκεκριμένο σκορ · "+data.approved.label(),17,ACCENT,true);
        frame.addView(labels,-1,-2);
        ui.illustration(frame);
        origin=frame;
        var stamp=DateTimeFormatter.ofPattern("d MMM · HH:mm",Locale.forLanguageTag("el-CY"))
                .withZone(ClubDay.CYPRUS).format(data.closes);
        var window=ClubDirectory.column(ui);
        if (!stackFields()) window.setOrientation(LinearLayout.HORIZONTAL);
        window.setGravity(Gravity.CENTER_VERTICAL);
        window.setPadding(0,ui.dp(10),0,ui.dp(14));
        var state=ui.label(window,data.available()?"Ανοιχτό για 48 ώρες":data.open?"Χρειάζεται ανανέωση":"Έκλεισε",14,ACCENT,true);
        state.setPadding(ui.dp(9),ui.dp(7),ui.dp(9),ui.dp(7));
        state.setBackground(surface(0xff372a12,12));
        state.setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
        var time=ui.label(window,"Έως "+stamp,14,MUTED,false);
        if (!stackFields()) {
            time.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));
            time.setGravity(Gravity.END);
        }
        ui.illustration(window);
    }

    private void reports() {
        var row=ClubDirectory.column(ui);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        var shirt=new ImageView(ui);
        shirt.setImageDrawable(ClubLineupUI.shirt(ui,data.selected.number(),true,44));
        shirt.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        row.addView(shirt,ui.dp(44),ui.dp(44));
        var label=ClubDirectory.column(ui);
        label.setPadding(ui.dp(12),0,0,0);
        ui.label(label,data.selected.name(),19,PAPER,true).setContentDescription(data.selected.label());
        ui.label(label,"parent".equals(data.role)?"Αναφορά γονέα":"Η αναφορά μου",15,MUTED,false);
        row.addView(label,new LinearLayout.LayoutParams(0,-2,1));
        ui.illustration(row);
        if (data.ambiguous.contains(data.player))
            ui.text("Υπάρχουν παίκτες με ίδιο όνομα και αριθμό. Χρειάζεται διόρθωση των στοιχείων.");
        if (data.canSubmit()) {
            inputs(0,"Λεπτά","Γκολ","Ασίστ");
            ui.text("Έως "+data.duration+" λεπτά. Χωρίς συμμετοχή, όλες οι τιμές μένουν στο μηδέν.");
            if (data.approved==null) {
                ui.title("Τελικό σκορ · Προαιρετικό");
                inputs(3,"Γηπεδούχος","Φιλοξενούμενος");
            }
            ui.primary("Υποβολή για έλεγχο",this::submit);
        }
        if (!data.canSubmit() && data.reports.isEmpty()) ui.text("Δεν υπάρχουν ακόμη εγκεκριμένα ατομικά στοιχεία.");
        for (Report report:data.reports) {
            var card=ui.card();
            ui.label(card,report.label(),16,ACCENT,true);
            ui.label(card,summary(report.values()),16,PAPER,false);
        }
    }

    private void inputs(int start,String... labels) {
        var line=ClubDirectory.column(ui);
        if (!stackFields()) line.setOrientation(LinearLayout.HORIZONTAL);
        line.setPadding(0,ui.dp(9),0,0);
        for (int i=0;i<labels.length;i++) {
            var box=ClubDirectory.column(ui);
            if (!stackFields() && i>0) box.setPadding(ui.dp(8),0,0,0);
            var prompt=ui.label(box,labels[i],15,PAPER,true);
            var entry=new EditText(ui);
            int index=start+i;
            fields[index]=entry;
            entry.setId(View.generateViewId());
            entry.setInputType(InputType.TYPE_CLASS_NUMBER);
            entry.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
            entry.setSaveEnabled(false);
            entry.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING | EditorInfo.IME_ACTION_DONE);
            entry.setSingleLine(true);
            entry.setBackground(surface(0xff1a1a1a,14));
            entry.setMinHeight(ui.dp(54));
            entry.setTypeface(ui.clubFont("club_bold"));
            entry.setTextSize(19);
            entry.setTextColor(PAPER);
            entry.setHintTextColor(MUTED);
            entry.setHint(index<3?"0":"–");
            entry.setText(draft[index]);
            entry.setGravity(Gravity.CENTER);
            prompt.setLabelFor(entry.getId());
            box.addView(entry,-1,-2);
            if (stackFields()) line.addView(box,-1,-2);
            else line.addView(box,new LinearLayout.LayoutParams(0,-2,1));
        }
        ui.illustration(line);
    }
    private Integer number(int index,int maximum) {
        var entry=fields[index];
        if (entry==null) return null;
        String raw=entry.getText().toString();
        if (index>2 && raw.isEmpty()) return null;
        if (raw.matches("[0-9]{1,3}") && Integer.parseInt(raw)<=maximum) return Integer.valueOf(raw);
        entry.setError("Τιμή από 0 έως "+maximum);
        entry.requestFocus();
        throw new IllegalArgumentException();
    }
    private void submit() {
        if (!active()) return;
        if (!data.canSubmit()) { ui.hint("Ανανέωσε τα στοιχεία του αγώνα."); return; }
        try {
            int minutes=number(0,data.duration),goals=number(1,50),assists=number(2,50);
            Integer home=number(3,99),away=number(4,99);
            if ((home==null)!=(away==null)) {
                var field=fields[home==null?3:4];
                field.setError("Συμπλήρωσε και τις δύο τιμές του σκορ ή άφησέ τες κενές.");
                field.requestFocus();
                return;
            }
            if (minutes==0 && goals+assists>0) {
                fields[0].setError("Γκολ ή ασίστ απαιτούν χρόνο συμμετοχής.");
                fields[0].requestFocus();
                return;
            }
            confirm(data.submit(minutes,goals,assists,home,away));
        } catch (IllegalArgumentException invalid) {
            // The invalid field has focus and its own accessible error.
        } catch (SecurityException stale) { ui.hint("Ανανέωσε τα στοιχεία του αγώνα."); }
    }
    private String summary(Metrics values) {
        return "Λεπτά · "+values.minutes()+"   Γκολ · "+values.goals()+"   Ασίστ · "+values.assists()+
                (values.score()==null ? "" : "\nΔηλωμένο σκορ · "+values.score().label());
    }
    private void ballot() {
        if (!data.open) {
            if (data.vote!=null) ui.text("Η ψήφος σου · "+data.vote.label());
            if (data.winners.isEmpty()) ui.text("Δεν υπάρχουν αποτελέσματα ψηφοφορίας.");
            for (Winner winner:data.winners) {
                var card=ui.card();
                ui.label(card,winner.member().label(),20,PAPER,true);
                ui.label(card,winner.votes()==1?"1 ψήφος":winner.votes()+" ψήφοι",16,ACCENT,true);
            }
            return;
        }
        ui.text("Μία ψήφος ανά λογαριασμό για τον αγώνα. Μπορείς να την αλλάξεις έως τη λήξη.");
        if (!data.ambiguous.isEmpty()) ui.text("Δεν μπορείς να επιλέξεις παίκτες με ίδιο όνομα και αριθμό.");
        for (Candidate candidate:data.candidates) {
            boolean current=candidate.equals(data.vote);
            var button=ui.button(candidate.name()+(current?"  ✓":""),()->{
                if (!active()) return;
                try { confirm(data.vote(candidate.id())); }
                catch (SecurityException stale) { ui.hint("Ανανέωσε την ψηφοφορία."); }
            });
            button.setCompoundDrawables(ClubLineupUI.shirt(ui,candidate.number(),true,38),null,null,null);
            button.setCompoundDrawablePadding(ui.dp(12));
            button.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            button.setSelected(current);
            button.setContentDescription(candidate.label()+(current?" · Η ψήφος σου":""));
            button.setEnabled(data.available() && !current && !data.ambiguous.contains(candidate.id()));
            if (current) button.setTextColor(ACCENT);
        }
    }

    private void confirm(Edit edit) {
        if (ui.dialogOpen() || !active()) return;
        boolean report=edit.values!=null;
        String heading=report?"Υποβολή για έλεγχο":data.vote==null?"Ψήφος MVP":"Αλλαγή ψήφου MVP";
        String effect=report?summary(edit.values)+"\n\nΗ αναφορά θα σταλεί στη Διοίκηση για έλεγχο.":
                data.vote==null?"Η ψήφος αφορά ολόκληρο τον λογαριασμό σου.":
                        "Αντικαθιστάς την ψήφο σου για "+data.vote.label()+".";
        View anchor=origin;
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(heading)
                .setMessage(title+" · "+ClubAgenda.dateLabel(data.date)+"\n\n"+edit.target.label()+"\n"+effect)
                .setNegativeButton("Ακύρωση",null).setPositiveButton("Επιβεβαίωση",(dialog,index)->{
                    if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || origin!=anchor || !active()) return;
                    ui.dismissClubDialog();
                    if (data.available()) commit.accept(edit); else ui.hint("Η προθεσμία έληξε. Ανανέωσε τη σελίδα.");
                }));
    }
}
