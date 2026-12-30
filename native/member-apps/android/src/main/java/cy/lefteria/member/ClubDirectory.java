package cy.lefteria.member;

import android.text.InputFilter;
import android.text.InputType;
import android.widget.EditText;
import android.widget.LinearLayout;
import static cy.lefteria.member.MemberApi.*;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberNavigation.Route.MESSAGES;

/** Group rooms are reloaded on entry. No draft or conversation outlives the signed-in screen. */
final class ClubDirectory {
    static void open(MemberActivity ui) {
        if (SCHOOL) return;
        ui.section("Μηνύματα",MESSAGES);
        ui.button("Ανανέωση ομάδων",()->open(ui));
        ui.directoryGet(ClubChat.GROUPS,raw->{
            var rooms=ClubChat.rooms(fields(raw),ui::directoryOwner);
            if (rooms.isEmpty()) ui.text("Δεν υπάρχουν διαθέσιμες συνομιλίες για την επιλογή σου.");
            for (String owner:new String[]{ClubAgenda.ACADEMY,ClubAgenda.TEAM}) {
                boolean first=true;
                for (var room:rooms) if (owner.equals(room.owner())) {
                    if (first) ui.title(ClubAgenda.label(owner));
                    first=false;
                    ui.button(room.name(),()->show(ui,room,false,0));
                }
            }
        });
    }

    private static void show(MemberActivity ui,ClubChat.Room room,boolean teamOnly,int offset) {
        if (SCHOOL || !ui.directoryOwner(room.owner()) || offset<0 || offset>100000) return;
        String path=room.path(ui.role,teamOnly);
        ui.section(room.name(),MESSAGES);
        ui.returnTo(()->open(ui));
        ui.accent(ClubAgenda.label(room.owner())+" · "+(teamOnly?"Παίκτες":"Κοινή συζήτηση"));
        if (ClubChat.players(ui.role))
            ui.button(teamOnly?"Κοινή συζήτηση":"Κανάλι παικτών",()->show(ui,room,!teamOnly,0));
        ui.button("Ανανέωση συζήτησης",()->show(ui,room,teamOnly,0));
        ui.directoryGet(path+"&offset="+offset,raw->{
            if (!ui.directoryOwner(room.owner())) return;
            var page=ClubChat.page(fields(raw),room,teamOnly,offset);
            if (offset==0) {
                EditText draft=ui.input("Νέο μήνυμα",InputType.TYPE_CLASS_TEXT |
                        InputType.TYPE_TEXT_FLAG_CAP_SENTENCES | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
                draft.setFilters(new InputFilter[]{new InputFilter.LengthFilter(10000)});
                ui.primary("Αποστολή",()->{
                    String content=draft.getText().toString().trim();
                    if (!ClubChat.validBody(content)) {
                        draft.setError("Γράψε ένα μήνυμα σε μία γραμμή.");
                        return;
                    }
                    if (!ui.directoryOwner(room.owner())) return;
                    ui.directoryPost(path,object("content",content),sent->{
                        if (!ui.directoryOwner(room.owner())) return;
                        var echo=ClubChat.message(fields(sent),room,teamOnly);
                        if (!content.equals(echo.body())) throw new SecurityException();
                        show(ui,room,teamOnly,0);
                    });
                });
            } else ui.button("Πιο πρόσφατα",()->show(ui,room,teamOnly,0));
            if (page.items().isEmpty()) ui.text("Δεν υπάρχουν ακόμη μηνύματα.");
            for (ClubChat.Message item:page.items()) {
                LinearLayout card=ui.card();
                ui.label(card,item.author()+" · "+item.time(),14,ACCENT,true);
                ui.label(card,item.deleted()?"Το μήνυμα διαγράφηκε.":item.body(),16,item.deleted()?MUTED:PAPER,false);
            }
            if (page.next()!=null) ui.button("Παλαιότερα μηνύματα",()->show(ui,room,teamOnly,page.next()));
        });
    }
}
