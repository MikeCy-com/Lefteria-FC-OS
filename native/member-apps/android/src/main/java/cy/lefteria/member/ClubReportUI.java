package cy.lefteria.member;

import android.text.InputType;
import android.view.*;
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
        ClubDirectory.heading(ui,office?"Αναφορές αγώνων":games?"Αναφορές":"Παρουσίες προπόνησης");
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
                            ()->review(ui,month,offset,game,refresh));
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
                    metrics(ui,summary,new String[]{"Προπονήσεις","Παρουσίες","Απουσίες"},
                            data.sessions,data.present,data.absent);
                } else ui.title(data.rate());
                ui.text("Υπολογίζονται μόνο οι προπονήσεις της Ακαδημίας με καταχωρισμένες παρουσίες.");
                footer.run();
            });
        }
    }

    private static void metrics(MemberActivity ui,LinearLayout parent,String[] labels,int... values) {
        boolean stacked=ui.getResources().getConfiguration().screenWidthDp<370 ||
                ui.getResources().getConfiguration().fontScale>1.08f;
        LinearLayout row=new LinearLayout(ui);
        row.setOrientation(stacked?LinearLayout.VERTICAL:LinearLayout.HORIZONTAL);
        parent.addView(row,-1,-2);
        for (int i=0;i<values.length;i++) {
            if (stacked) {
                ui.label(row,labels[i]+" · "+values[i],16,PAPER,true);
            } else {
                LinearLayout item=ClubDirectory.column(ui);
                item.setScreenReaderFocusable(true);
                ui.label(item,Integer.toString(values[i]),25,PAPER,true).setGravity(Gravity.CENTER);
                ui.label(item,labels[i],13,MUTED,false).setGravity(Gravity.CENTER);
                row.addView(item,new LinearLayout.LayoutParams(0,-2,1));
            }
        }
    }

    private static void review(MemberActivity ui,YearMonth month,int offset,ClubReports.Game game,Runnable back) {
        ui.section("","coach".equals(ui.role) ? Route.REPORT : Route.OVERSIGHT);
        ui.returnTo(back);
        ClubDirectory.heading(ui,"Ατομικές αναφορές");
        ui.title(game.title());
        ui.text(ClubAgenda.label(game.owner())+" · "+ClubAgenda.dateLabel(game.day().toString()));
        Runnable refresh=()->review(ui,month,offset,game,back);
        Button retry=ui.button("Ανανέωση",refresh);
        ui.readMatchReport(month,offset,game,data->{
            retry.setVisibility(View.GONE);
            if (!data.approved().isEmpty()) ui.accent("Επιβεβαιωμένο σκορ · "+data.approved());
            if (data.lines().isEmpty()) ui.text("Δεν έχουν υποβληθεί αναφορές.");
            else {
                LinearLayout target=ClubDirectory.column(ui);
                class Filter {
                    boolean pending;
                    int limit;
                    final Button all=ui.button("Όλες · "+data.lines().size(),()->render(false,20));
                    final Button waiting=ui.button("Σε αναμονή · "+data.pending(),()->render(true,20));
                    void render(boolean only,int count) {
                        pending=only;
                        limit=count;
                        ui.styleChoice(all,!pending);
                        ui.styleChoice(waiting,pending);
                        all.setSelected(!pending);
                        waiting.setSelected(pending);
                        target.removeAllViews();
                        int shown=0;
                        for (var line:data.lines()) {
                            if (pending && !line.pending()) continue;
                            if (++shown>limit) break;
                            ui.label(target,line.name(),23,PAPER,true).setAccessibilityHeading(true);
                            ui.label(target,line.label(),14,line.pending()?ACCENT:MUTED,false);
                            metrics(ui,target,new String[]{"Λεπτά","Γκολ","Ασίστ"},line.minutes(),line.goals(),line.assists());
                            if (!line.proposed().isEmpty()) ui.label(target,"Δηλωμένο σκορ · "+line.proposed(),15,MUTED,false);
                            if (!line.reason().isEmpty()) ui.label(target,"Αιτιολογία · "+line.reason(),15,MUTED,false);
                            View divider=new View(ui);
                            divider.setBackgroundColor(0xff303030);
                            target.addView(divider,-1,ui.dp(1));
                        }
                        if (shown>limit) ui.action(target,"Περισσότερες",()->render(pending,limit+20),false);
                        if (shown==0) ui.label(target,"Καμία αναφορά σε αναμονή.",16,MUTED,false);
                    }
                }
                Filter filter=new Filter();
                ui.group(filter.all,filter.waiting);
                ui.illustration(target);
                filter.render(false,20);
            }
            ui.button("Ανανέωση",refresh);
        });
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
