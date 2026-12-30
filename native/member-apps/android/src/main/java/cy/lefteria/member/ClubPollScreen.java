package cy.lefteria.member;

import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.view.Gravity;
import android.view.View;
import android.widget.*;
import java.time.Instant;
import java.time.format.DateTimeFormatter;
import java.util.*;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberNavigation.Route.POLLS;
import static cy.lefteria.member.MemberApi.fields;

/** One signed-in member vote per poll. Nothing is written while selecting options or navigating. */
final class ClubPollScreen {
    private static final DateTimeFormatter CLOSE=DateTimeFormatter.ofPattern("dd/MM · HH:mm",Locale.ROOT)
            .withZone(ClubDay.CYPRUS);
    private final MemberActivity ui;
    private List<String> owners=Collections.emptyList();
    private String selected;
    private ClubPollScreen(MemberActivity ui) { this.ui=ui; }

    static void open(MemberActivity ui) { new ClubPollScreen(ui).resolve(null); }

    private void resolve(String preferred) {
        ui.section("Δημοσκοπήσεις",POLLS);
        ui.button("Ανανέωση",()->resolve(preferred));
        ui.pollOwners(options->{
            owners=new ArrayList<>(options);
            if (owners.isEmpty()) { ui.text("Δεν βρέθηκε ενεργό τμήμα."); return; }
            load(owners.contains(preferred)?preferred:owners.get(0));
        });
    }

    private void load(String owner) {
        if (!owners.contains(owner)) return;
        selected=owner;
        ui.section("Δημοσκοπήσεις",POLLS);
        ui.button("Ανανέωση",()->resolve(owner));
        ui.pollRequest(owner,null,null,data->{
            var polls=ClubPolls.page(fields(data),owner,ui.role,Instant.now());
            display(polls,null);
        });
    }

    private void display(List<ClubPolls.Poll> items,UUID confirmed) {
        ui.section("Δημοσκοπήσεις",POLLS);
        ui.pollHeader(selected);
        if (owners.size()>1) {
            var buttons=new ArrayList<Button>();
            for (String id:owners) {
                Button pick=ui.button(ClubAgenda.label(id),()->{ if (!selected.equals(id)) load(id); });
                ui.styleChoice(pick,id.equals(selected));
                pick.setSelected(id.equals(selected));
                buttons.add(pick);
            }
            ui.group(buttons.toArray(new Button[0]));
        }
        if (confirmed!=null) ui.hint("Η ψήφος σου καταχωρίστηκε.");
        if (items.isEmpty()) ui.text("Δεν υπάρχει ενεργή δημοσκόπηση.");
        for (var item:items) new Ballot(item).render();
        ui.button("Ανανέωση",()->resolve(selected));
    }

    private final class Ballot {
        private final ClubPolls.Poll poll;
        private final Set<UUID> picks;
        private final List<CompoundButton> controls=new ArrayList<>();
        private Button submit;
        private boolean retired;
        private AlertDialog confirmation;
        private final Runnable deadline=this::checkDeadline;

        Ballot(ClubPolls.Poll poll) {
            this.poll=poll;
            picks=new HashSet<>(poll.previous());
        }

        void render() {
            ui.label(poll.question(),27,PAPER,true).setAccessibilityHeading(true);
            if (!poll.details().isEmpty()) ui.text(poll.details());
            String kind=poll.multi()?"Πολλαπλές επιλογές":"Μία επιλογή";
            ui.label(kind+(poll.expires()==null?"":"  ·  Έως "+CLOSE.format(poll.expires())),14,ACCENT,true);
            for (var option:poll.options()) {
                CompoundButton row=poll.multi()?new CheckBox(ui):new RadioButton(ui);
                row.setButtonTintList(ColorStateList.valueOf(ACCENT));
                row.setTextColor(PAPER);
                row.setTextSize(16);
                row.setTypeface(ui.clubFont("club_bold"));
                row.setPadding(ui.dp(10),ui.dp(10),0,ui.dp(10));
                row.setGravity(Gravity.CENTER_VERTICAL|Gravity.START);
                row.setMinHeight(ui.dp(52));
                row.setSaveEnabled(false);
                row.setText(option.label());
                row.setOnClickListener(v->{
                    if (retired || !v.isAttachedToWindow()) return;
                    if (!poll.multi()) picks.clear();
                    if (row.isChecked()) picks.add(option.id()); else picks.remove(option.id());
                    update();
                });
                controls.add(row);
                ui.illustration(row);
                if (!poll.previous().isEmpty()) {
                    ProgressBar bar=new ProgressBar(ui,null,android.R.attr.progressBarStyleHorizontal);
                    bar.setMax(1000);
                    bar.setProgress((int)Math.round(option.percent()*10));
                    bar.setProgressTintList(ColorStateList.valueOf(ACCENT));
                    bar.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
                    ui.illustration(bar);
                    ui.label(String.format(Locale.forLanguageTag("el-GR"),"%.1f%% · %d ψήφοι",option.percent(),option.votes()),14,MUTED,false);
                }
            }
            ui.text("Συμμετοχές · "+poll.total());
            submit=ui.primary(poll.previous().isEmpty()?"Υποβολή ψήφου":"Αλλαγή ψήφου",this::confirm);
            update();
            if (poll.expires()!=null) {
                submit.addOnAttachStateChangeListener(new View.OnAttachStateChangeListener() {
                    public void onViewAttachedToWindow(View view) { checkDeadline(); }
                    public void onViewDetachedFromWindow(View view) { view.removeCallbacks(deadline); }
                });
                if (submit.isAttachedToWindow()) checkDeadline();
            }
        }

        private void checkDeadline() {
            submit.removeCallbacks(deadline);
            if (retired || !submit.isAttachedToWindow()) return;
            long delay=poll.nextCheckMillis(Instant.now());
            if (delay>0) submit.postDelayed(deadline,delay);
            else update();
        }

        private void update() {
            for (int i=0;i<controls.size();i++) controls.get(i).setChecked(picks.contains(poll.options().get(i).id()));
            Instant now=Instant.now();
            if (!poll.open(now)) {
                retired=true;
                for (var control:controls) control.setEnabled(false);
                if (confirmation!=null && confirmation.isShowing()) confirmation.dismiss();
                submit.setText("Η ψηφοφορία έληξε");
            }
            boolean valid=!retired && !poll.command(picks,now).isEmpty();
            submit.setEnabled(valid);
            submit.setAlpha(valid?1f:0.55f);
        }

        private void confirm() {
            update();
            if (!submit.isEnabled()) return;
            StringBuilder summary=new StringBuilder(poll.question());
            for (var option:poll.options()) if (picks.contains(option.id())) summary.append("\n\n✓  ").append(option.label());
            var chosen=new HashSet<>(picks);
            confirmation=ui.showClubDialog(new AlertDialog.Builder(ui)
                    .setTitle("Επιβεβαίωση ψήφου").setMessage(summary.toString())
                    .setNegativeButton("Ακύρωση",null)
                    .setPositiveButton("Υποβολή",(dialog,which)->{
                        if (retired || confirmation!=dialog || !ui.dialogOpen() || !submit.isAttachedToWindow() || !chosen.equals(picks)) return;
                        retired=true;
                        verify(poll,chosen);
                    }));
        }
    }

    private void verify(ClubPolls.Poll shown,Set<UUID> picks) {
        ui.section("Έλεγχος ψήφου",POLLS);
        ui.text("Αν η σύνδεση διακοπεί, έλεγξε πρώτα την καταχωρισμένη ψήφο σου.");
        ui.button("Έλεγχος αποτελέσματος",()->resolve(selected));
        ui.pollOwners(currentOwners->{
            if (!currentOwners.contains(selected)) { resolve(null); return; }
            ui.pollRequest(selected,null,null,page->{
                var latest=new ArrayList<>(ClubPolls.page(fields(page),selected,ui.role,Instant.now()));
                int index=-1;
                for (int i=0;i<latest.size();i++) if (latest.get(i).id().equals(shown.id())) index=i;
                Instant now=Instant.now();
                if (index<0 || !shown.canSubmit(latest.get(index),picks,now)) {
                    display(latest,null);
                    ui.hint("Η δημοσκόπηση ή η ψήφος άλλαξε. Έλεγξε ξανά τις επιλογές.");
                    return;
                }
                int position=index;
                ui.pollRequest(selected,shown.id(),shown.command(picks,now),reply->{
                    var confirmed=ClubPolls.read(fields(reply),selected,ui.role);
                    if (!shown.sameQuestion(confirmed) || !confirmed.previous().equals(picks)) {
                        ui.hint("Δεν επιβεβαιώθηκε το αποτέλεσμα. Έλεγξε την καταχωρισμένη ψήφο.");
                        return;
                    }
                    latest.set(position,confirmed);
                    display(latest,shown.id());
                });
            });
        });
    }
}
