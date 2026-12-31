package cy.lefteria.member;

import android.app.AlertDialog;
import android.graphics.drawable.GradientDrawable;
import android.text.InputType;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import java.time.*;
import java.time.format.DateTimeFormatter;
import java.util.*;
import java.util.function.IntConsumer;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberNavigation.Route;

final class ClubReportUI {
    private static final DateTimeFormatter DATE=DateTimeFormatter.ofPattern("d MMMM yyyy",Locale.forLanguageTag("el-GR"))
            .withZone(ClubDay.CYPRUS);

    static void open(MemberActivity ui,YearMonth month,boolean games,int offset,Runnable back) {
        boolean office="management".equals(ui.role);
        if (SCHOOL || !(office ? games : "coach".equals(ui.role)) ||
                month.isAfter(ClubAgenda.current(Clock.systemUTC()))) return;
        ui.section("",office ? Route.OVERSIGHT : Route.REPORT);
        if (back!=null) ui.returnTo(back);
        ClubDirectory.heading(ui,office?"Αναφορές και εγκρίσεις":games?"Αναφορές":"Παρουσίες προπόνησης");
        if (!office) ClubDirectory.tabs(ui,"Αγώνες","Προπονήσεις",!games,
                ()->{ if (!games) open(ui,month,true,0,back); },
                ()->{ if (games) open(ui,month,false,0,back); });
        ui.reportMonth(month,()->open(ui,month.minusMonths(1),games,0,back),
                ()->open(ui,month.plusMonths(1),games,0,back));
        Runnable refresh=()->open(ui,month,games,offset,back);
        Button retry=ui.button("Ανανέωση",refresh);
        Runnable footer=()->{
            retry.setVisibility(View.GONE);
            if (back!=null && !office) ui.button("Πίσω στην επιλογή μου",back);
            ui.button("Πρόγραμμα μήνα",()->ui.reportCalendar(month));
            ui.button("Ανανέωση",refresh);
        };
        if (games) {
            ui.reportGames(month,offset,(list,next)->{
                if (list.isEmpty()) ui.text("Δεν υπάρχουν ολοκληρωμένοι αγώνες σε αυτή τη σελίδα.");
                LinearLayout rows=ClubDirectory.column(ui);
                ui.illustration(rows);
                for (var game:list) {
                    String detail=ClubAgenda.label(game.owner())+" · "+ClubAgenda.dateLabel(game.day().toString());
                    ClubDirectory.row(ui,rows,game.title(),detail,R.drawable.crest,
                            ()->new ReportPage(ui,month,offset,game,refresh).load());
                }
                if (offset>0) ui.button("Προηγούμενη σελίδα",()->open(ui,month,true,offset-200,back));
                if (next!=null) ui.button("Επόμενη σελίδα",()->open(ui,month,true,next,back));
                footer.run();
            });
        } else {
            ui.reportTraining(month,data->{
                if (data.sessions>0) {
                    int rate=(int)Math.round(100.0*data.present/((long)data.present+data.absent));
                    LinearLayout summary=ui.feature("ΣΥΜΜΕΤΟΧΗ ΑΚΑΔΗΜΙΑΣ",rate+"%");
                    ui.progress(summary,rate,100,data.rate());
                    metrics(ui,summary,false,new String[]{"Προπονήσεις","Παρουσίες","Απουσίες"},
                            data.sessions,data.present,data.absent);
                } else ui.title(data.rate());
                ui.text("Υπολογίζονται μόνο οι προπονήσεις της Ακαδημίας με καταχωρισμένες παρουσίες.");
                footer.run();
            });
        }
    }

    private static GradientDrawable surface(MemberActivity ui,int color,int radius) {
        GradientDrawable panel=new GradientDrawable();
        panel.setColor(color);
        panel.setCornerRadius(ui.dp(radius));
        return panel;
    }

    private static void metrics(MemberActivity ui,LinearLayout parent,boolean individual,String[] labels,int... values) {
        boolean stacked=ui.getResources().getConfiguration().screenWidthDp<370 ||
                ui.getResources().getConfiguration().fontScale>1.08f;
        LinearLayout row=new LinearLayout(ui);
        row.setOrientation(stacked?LinearLayout.VERTICAL:LinearLayout.HORIZONTAL);
        if (individual) {
            row.setBackground(surface(ui,0xff181818,18));
            int gap=ui.dp(12);
            row.setPadding(gap,gap,gap,gap);
        }
        parent.addView(row,-1,-2);
        for (int i=0;i<values.length;i++) {
            int tint=individual && i==0 ? ACCENT : PAPER;
            if (stacked) {
                ui.label(row,labels[i]+" · "+values[i],16,tint,true);
            } else {
                if (individual && i>0) {
                    View divider=new View(ui);
                    divider.setBackgroundColor(0xff333333);
                    row.addView(divider,ui.dp(1),-1);
                }
                LinearLayout item=ClubDirectory.column(ui);
                item.setScreenReaderFocusable(true);
                ui.label(item,Integer.toString(values[i]),individual?30:25,tint,true).setGravity(Gravity.CENTER);
                ui.label(item,labels[i],13,MUTED,false).setGravity(Gravity.CENTER);
                row.addView(item,new LinearLayout.LayoutParams(0,-2,1));
            }
        }
    }

    static void individual(MemberActivity ui,YearMonth month,int offset,ClubReports.Game game,Runnable back) {
        new ReportPage(ui,month,offset,game,back).load();
    }

    private record ReportPage(MemberActivity ui,YearMonth month,int offset,ClubReports.Game game,Runnable back) {
        private String match() {
            return game.title()+" · "+ClubAgenda.label(game.owner())+" · "+DATE.format(game.day());
        }
        private void header() {
            ui.section("","coach".equals(ui.role) ? Route.REPORT : Route.OVERSIGHT);
            ui.returnTo(back);
            ui.label(match(),15,MUTED,true);
            ClubDirectory.heading(ui,"Ατομικές αναφορές");
            ui.button("Στατιστικά αποστολής",()->ui.teamStatistics(month,offset,game,this::load));
        }
        void load() {
            header();
            Button retry=ui.button("Ανανέωση",this::load);
            ui.readMatchReport(month,offset,game,data->{
                if (retry.isAttachedToWindow()) show(data,ui.reportActor()!=null && data.pending()>0);
            });
        }
        private void window(ClubReports.Review data) {
            var window=data.window();
            if (window==null) return;
            var stamp=DateTimeFormatter.ofPattern("dd/MM HH:mm",Locale.ROOT).withZone(ClubDay.CYPRUS);
            if (window.closes()!=null) {
                ui.accent((Instant.now().isBefore(window.closes())?"Υποβολή έως ":"Οι αναφορές έκλεισαν στις ")+
                        stamp.format(window.closes())+" · ώρα Κύπρου");
                return;
            }
            if (!data.unopened(Instant.now())) return;
            ui.accent("Έναρξη υποβολής αναφορών");
            ui.text("Συμπλήρωσε την πραγματική ώρα λήξης του αγώνα στην Κύπρο. Οι αναφορές κλείνουν 48 ώρες μετά τη λήξη.");
            EditText field=ui.input("Ώρα λήξης · ΩΩ:ΛΛ",InputType.TYPE_CLASS_DATETIME|InputType.TYPE_DATETIME_VARIATION_TIME);
            field.setSaveEnabled(false);
            ui.button("Έλεγχος ώρας λήξης",()->{
                String time=field.getText().toString();
                var proposal=ClubReports.Window.propose(game.day(),time,Instant.now());
                if (proposal==null) {
                    field.setError("Βάλε ώρα όπως 18:30. Η λήξη πρέπει να είναι εντός του τελευταίου 48ώρου.");
                    return;
                }
                String summary=match()+"\nΛήξη αγώνα · "+stamp.format(proposal.finished())+
                        "\nΥποβολή έως "+stamp.format(proposal.closes())+" · ώρα Κύπρου\n\nΗ ώρα οριστικοποιείται και δεν αλλάζει.";
                ui.showClubDialog(new AlertDialog.Builder(ui).setTitle("Άνοιγμα αναφορών;").setMessage(summary)
                        .setNegativeButton("Ακύρωση",null).setPositiveButton("Άνοιγμα",(dialog,index)->{
                            if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !field.isAttachedToWindow() ||
                                    !field.isShown() || !time.equals(field.getText().toString())) return;
                            header();
                            ui.button("Ανανέωση αναφορών",this::load);
                            ui.openWindow(month,offset,data,time,proposal,this::load);
                        }));
            });
        }
        private void show(ClubReports.Review data,boolean pending) {
            header();
            window(data);
            if (!data.approved().isEmpty()) ui.accent("Επιβεβαιωμένο σκορ · "+data.approved());
            if (data.lines().isEmpty()) ui.text("Δεν έχουν υποβληθεί αναφορές.");
            else {
                ClubDirectory.tabs(ui,"Όλες "+data.lines().size(),"Σε εκκρεμότητα "+data.pending(),pending,
                        ()->{ if (pending) show(data,false); },()->{ if (!pending) show(data,true); });
                LinearLayout target=ClubDirectory.column(ui);
                ui.illustration(target);
                addRows(data,pending,target,0);
            }
            ui.button("Ανανέωση",this::load);
        }

        private void addRows(ClubReports.Review data,boolean pending,LinearLayout target,int start) {
            int shown=0;
            for (int i=start;i<data.lines().size();i++) {
                var line=data.lines().get(i);
                if (pending && !line.pending()) continue;
                if (shown++==20) {
                    int next=i;
                    LinearLayout slot=ClubDirectory.column(ui);
                    target.addView(slot,-1,-2);
                    ui.action(slot,"Περισσότερες",()->{
                        target.removeView(slot);
                        addRows(data,pending,target,next);
                    },false);
                    return;
                }
                LinearLayout row=ClubDirectory.column(ui);
                row.setPadding(0,0,0,ui.dp(16));
                target.addView(row,-1,-2);
                ClubDirectory.row(ui,row,line.name(),line.label(),R.drawable.member_shirt,null)
                        .setAccessibilityHeading(true);
                metrics(ui,row,true,new String[]{"Λεπτά","Γκολ","Ασίστ"},line.minutes(),line.goals(),line.assists());
                if (!line.proposed().isEmpty())
                    ui.label(row,"Δηλωμένο σκορ     "+line.proposed(),17,PAPER,true).setPadding(0,ui.dp(16),0,ui.dp(12));
                if ("rejected".equals(line.status()) && !line.reason().isEmpty())
                    ui.label(row,"Αιτιολογία · "+line.reason(),15,MUTED,false);
                if (line.pending() && ui.reportActor()!=null) controls(row,data,line);
                View divider=new View(ui);
                divider.setBackgroundColor(0xff303030);
                target.addView(divider,-1,ui.dp(1));
            }
            if (shown==0) ui.label(target,"Καμία αναφορά σε εκκρεμότητα.",16,MUTED,false);
        }

        private void controls(LinearLayout row,ClubReports.Review data,ClubReports.Line line) {
            String actor=ui.reportActor(),filter=ui.reportFilter();
            if (!data.canReview(line)) {
                ui.label(row,data.ambiguous().contains(line.player()) ?
                        "Υπάρχουν παίκτες με το ίδιο όνομα. Η αναφορά είναι μόνο για ανάγνωση." :
                        "Λείπουν στοιχεία για ασφαλή έλεγχο. Ανανέωσε τις αναφορές.",15,MUTED,false);
                return;
            }
            if (!data.canApprove(line)) ui.label(row,data.approvedPlayers().contains(line.player()) ?
                    "Έχει ήδη εγκριθεί άλλη αναφορά για τον παίκτη." :
                    "Το δηλωμένο σκορ διαφέρει από το επιβεβαιωμένο.",15,ACCENT,false);
            EditText field=new EditText(ui);
            field.setId(View.generateViewId());
            ui.label(row,"Αιτιολογία απόρριψης",16,PAPER,true).setLabelFor(field.getId());
            field.setHint("Απαιτείται μόνο για απόρριψη");
            field.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_CAP_SENTENCES|
                    InputType.TYPE_TEXT_FLAG_MULTI_LINE|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            field.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
            field.setSaveEnabled(false);
            field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
            field.setTypeface(ui.clubFont("club_body"));
            field.setTextSize(16);
            field.setTextColor(PAPER);
            field.setHintTextColor(MUTED);
            field.setMinHeight(ui.dp(100));
            field.setMaxLines(5);
            field.setGravity(Gravity.TOP|Gravity.START);
            field.setBackground(surface(ui,0xff191919,14));
            field.setPadding(ui.dp(14),ui.dp(12),ui.dp(14),ui.dp(12));
            row.addView(field,-1,-2);
            Button reject=ui.action(row,"Απόρριψη",()->confirm(data,line,field,actor,filter,false),false);
            reject.setContentDescription("Απόρριψη αναφοράς · "+line.name());
            if (data.canApprove(line)) {
                Button approve=ui.action(row,"✓  Έγκριση",()->confirm(data,line,field,actor,filter,true),true);
                approve.setContentDescription("Έγκριση αναφοράς · "+line.name());
                ui.group(row,reject,approve);
            }
        }

        private void confirm(ClubReports.Review data,ClubReports.Line line,EditText field,
                             String actor,String filter,boolean approve) {
            if (ui.dialogOpen() || actor==null || !actor.equals(ui.reportActor()) ||
                    !Objects.equals(filter,ui.reportFilter())) return;
            String typed=field.getText().toString();
            if (approve && !typed.isEmpty()) {
                field.setError("Για έγκριση, σβήσε πρώτα την αιτιολογία απόρριψης.");
                field.requestFocus();
                return;
            }
            ClubReports.Decision decision;
            try {
                decision=new ClubReports.Decision(actor,filter,data,line,approve?"approve":"reject",typed);
            } catch (SecurityException invalid) {
                if (approve) ui.hint("Ανανέωσε τις αναφορές για να συνεχίσεις.");
                else {
                    field.setError("Γράψε αιτιολογία σε μία γραμμή, έως 500 χαρακτήρες.");
                    field.requestFocus();
                }
                return;
            }
            String details=match()+"\n\n"+line.name()+"\nΛεπτά "+line.minutes()+" · Γκολ "+line.goals()+
                    " · Ασίστ "+line.assists()+"\n\n"+
                    (line.proposed().isEmpty() ? "Χωρίς δηλωμένο σκορ." : "Δηλωμένο σκορ · "+line.proposed())+
                    (data.approved().isEmpty() ? "" : "\nΕπιβεβαιωμένο σκορ · "+data.approved())+"\n"+
                    (approve && !line.proposed().isEmpty() ?
                            "Η έγκριση επιβεβαιώνει το σκορ για τον αγώνα χωρίς δημόσια ανάρτηση." :
                            "Το σκορ του αγώνα δεν αλλάζει.");
            if (!approve) details+="\n\nΑιτιολογία απόρριψης\n"+decision.reason;
            String action=approve?"Έγκριση":"Απόρριψη";
            ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(action+" αναφοράς;").setMessage(details)
                    .setNegativeButton("Ακύρωση",null).setPositiveButton(action,(dialog,index)->{
                        if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !field.isAttachedToWindow() ||
                                !field.isShown() || !actor.equals(ui.reportActor()) || !Objects.equals(filter,ui.reportFilter())
                                || !typed.equals(field.getText().toString())) return;
                        // Retire the entire form before any network call. An uncertain result offers only a fresh read.
                        header();
                        Button reload=ui.button("Ανανέωση αναφορών",this::load);
                        ui.decideReport(month,offset,game,decision,receipt->{
                            if (!reload.isAttachedToWindow() || !actor.equals(ui.reportActor()) ||
                                    !Objects.equals(filter,ui.reportFilter())) return;
                            show(receipt,false);
                            ui.hint(approve?"Η αναφορά εγκρίθηκε.":"Η αναφορά απορρίφθηκε.");
                        });
                    }));
        }
    }

    static void notes(MemberActivity ui,List<ClubReports.Note> notes,boolean family,int offset,IntConsumer change) {
        if (notes.isEmpty()) ui.text(offset>0?"Δεν υπάρχουν παλαιότερα μηνύματα.":
                family?"Δεν έχουν δημοσιευτεί αναφορές.":"Δεν υπάρχουν μηνύματα προπονητή.");
        else {
            EditText search=ui.input(family?"Αναζήτηση στις αναφορές":"Προπονητής ή λέξη",
                    InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            search.setSingleLine(true);
            List<View> cards=new ArrayList<>();
            List<String> texts=new ArrayList<>();
            for (var note:notes) {
                LinearLayout panel=ui.card();
                ui.label(panel,note.author(),18,PAPER,true).setAccessibilityHeading(true);
                ui.label(panel,DATE.format(note.sent()),14,ACCENT,false);
                ui.label(panel,note.body(),17,PAPER,false);
                cards.add(panel);
                texts.add(ClubAnnouncements.folded(note.author()+" "+note.body()));
            }
            TextView empty=ui.label("Δεν βρέθηκαν αποτελέσματα.",15,MUTED,false);
            empty.setVisibility(View.GONE);
            watch(search,()->{
                String term=ClubAnnouncements.folded(search.getText().toString());
                int found=0;
                for (int i=0;i<cards.size();i++) {
                    boolean match=texts.get(i).contains(term);
                    cards.get(i).setVisibility(match?View.VISIBLE:View.GONE);
                    if (match) found++;
                }
                empty.setVisibility(found>0?View.GONE:View.VISIBLE);
            });
        }
        if (offset>0) ui.button("Νεότερα μηνύματα",()->change.accept(offset-20));
        if (!family && notes.size()==20 && offset<10000) ui.button("Παλαιότερα μηνύματα",()->change.accept(offset+20));
        ui.button("Ανανέωση",()->change.accept(offset));
    }
}
