package cy.lefteria.member;

import android.app.AlertDialog;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.util.List;
import java.util.function.Consumer;
import java.util.function.Function;
import org.json.JSONObject;
import cy.lefteria.member.ClubChat.Room;
import cy.lefteria.member.ClubPrivate.Contact;
import cy.lefteria.member.ClubPrivate.Conversation;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberApi.*;
import static cy.lefteria.member.MemberNavigation.Route.MESSAGES;

/** A single Messages visit. The authenticated directory is read again for each private action. */
final class ClubPrivateUI {
    private final MemberActivity ui;
    private final ClubPrivate model;
    private final List<Room> rooms;

    ClubPrivateUI(MemberActivity ui,ClubPrivate model,List<Room> rooms) {
        this.ui=ui;
        this.model=model;
        this.rooms=rooms;
    }
    private boolean current() { return model.current(ui.directoryActor(),ui.role); }
    private boolean allowed(String owner) { return current() && ui.directoryOwner(owner); }
    private void inbox() { if (current()) ClubDirectory.inbox(ui); }

    private static String role(String role) {
        return switch (role) {
            case "coach" -> "Προπονητής";
            case "parent" -> "Γονέας";
            case "player" -> "Παίκτης";
            case "management" -> "Διοίκηση";
            default -> throw new SecurityException();
        };
    }

    private String context(Conversation item) {
        for (Room room:rooms) if (item.matches(room)) return ClubDirectory.name(room);
        // Previously approved family links may have a team outside the group chat list.
        return ClubAgenda.label(item.owner());
    }

    private void readInbox(Consumer<List<Conversation>> accept) {
        ui.directoryGet(ClubPrivate.INBOX,raw->{
            if (current()) accept.accept(model.inbox(fields(raw),ui::directoryOwner));
        });
    }

    void incoming(LinearLayout list) {
        readInbox(threads->{
            for (Conversation thread:threads) {
                if (!thread.incoming()) continue;
                if (list.getChildCount()==0)
                    ui.label(list,"Προσκλήσεις",25,PAPER,true).setAccessibilityHeading(true);
                ClubDirectory.row(ui,list,thread.peer().name(),context(thread)+" · "+role(thread.peer().role()),
                        0,()->request(thread));
            }
        });
    }

    void show(Button retry) {
        readInbox(threads->{
            retry.setVisibility(View.GONE);
            if (threads.isEmpty()) ui.text("Δεν έχεις προσκλήσεις ή ιδιωτικά μηνύματα.");
            for (boolean pending:new boolean[]{true,false}) {
                LinearLayout list=ClubDirectory.column(ui);
                for (Conversation thread:threads) {
                    if (thread.pending()!=pending) continue;
                    String detail=context(thread)+" · "+role(thread.peer().role());
                    if (pending) detail=detail+" · "+(thread.incoming() ? "Αναμένει απάντηση" : "Στάλθηκε πρόσκληση");
                    Runnable action=thread.incoming() ? ()->request(thread) :
                            thread.active() ? ()->history(thread,0) : null;
                    ClubDirectory.row(ui,list,thread.peer().name(),detail,0,action);
                }
                if (list.getChildCount()>0) {
                    TextView heading=ui.label(pending ? "ΠΡΟΣΚΛΗΣΕΙΣ" : "ΣΥΖΗΤΗΣΕΙΣ",13,ACCENT,true);
                    heading.setLetterSpacing(.08f);
                    heading.setAccessibilityHeading(true);
                    ui.illustration(list);
                }
            }
            if (model.mayInvite()) ui.button("Νέα ιδιωτική πρόσκληση",()->invite(this::inbox));
            ui.button("Ανανέωση μηνυμάτων",this::inbox);
        });
    }

    private void request(Conversation thread) {
        if (!thread.incoming() || !allowed(thread.owner()) || ui.dialogOpen()) return;
        LinearLayout sheet=ClubDirectory.column(ui);
        int outer=ui.dp(16);
        sheet.setPadding(outer,outer,outer,outer);
        sheet.setBackgroundColor(0xff171717);
        ui.label(sheet,"Πρόσκληση συνομιλίας",25,PAPER,true).setAccessibilityHeading(true);
        ClubDirectory.row(ui,sheet,thread.peer().name(),context(thread)+" · "+role(thread.peer().role()),0,null);
        ui.label(sheet,"Η συνομιλία ανοίγει μετά την αποδοχή σου.",15,MUTED,false);
        Button decline=ui.action(sheet,"Απόρριψη",()->answer(thread,false),false);
        Button accept=ui.action(sheet,"Αποδοχή",()->answer(thread,true),true);
        ui.group(sheet,decline,accept);
        ui.action(sheet,"Άκυρο",ui::dismissClubDialog,false);
        ScrollView scroll=new ScrollView(ui);
        scroll.addView(sheet);
        ui.showClubDialog(new AlertDialog.Builder(ui).setView(scroll));
    }

    // Retire controls before the preflight. Unknown acknowledgements only offer a new authenticated read.
    private void pending() {
        ui.section("Ιδιωτικά μηνύματα",MESSAGES);
        ui.returnTo(this::inbox);
        ui.button("Έλεγχος προσκλήσεων",this::inbox);
    }
    private void verify(Conversation expected,Runnable valid) {
        readInbox(fresh->{
            if (!allowed(expected.owner()) || !fresh.contains(expected)) {
                ui.hint("Η συνομιλία άλλαξε. Έλεγξε ξανά τα ιδιωτικά μηνύματα.");
                return;
            }
            valid.run();
        });
    }
    private void answer(Conversation item,boolean accept) {
        if (!ui.dialogOpen() || !item.incoming() || !allowed(item.owner())) return;
        ui.dismissClubDialog();
        pending();
        verify(item,()->ui.directoryPost(item.respond(),object("accept",accept),raw->{
            if (!allowed(item.owner())) return;
            try { model.answered(fields(raw),item,accept); }
            catch (RuntimeException invalid) {
                ui.hint("Δεν επιβεβαιώθηκε η απάντηση. Έλεγξε τις προσκλήσεις.");
                return;
            }
            inbox();
        }));
    }

    private <T> void pick(String label,List<T> choices,Function<T,String> display,Consumer<T> select) {
        if (!current() || ui.dialogOpen() || choices.isEmpty()) return;
        String[] names=new String[choices.size()];
        for (int i=0;i<names.length;i++) names[i]=display.apply(choices.get(i));
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(label).setItems(names,(dialog,index)->{
            if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !current()) return;
            ui.dismissClubDialog();
            select.accept(choices.get(index));
        }));
    }

    void invite(Runnable back) {
        if (!current() || !model.mayInvite()) return;
        form(back,rooms.size()==1 ? rooms.get(0) : null);
    }

    private void form(Runnable back,Room selected) {
        if (!current() || !model.mayInvite()) return;
        ui.section("",MESSAGES);
        ui.returnTo(back);
        ClubDirectory.heading(ui,"Νέα πρόσκληση");
        ui.title("Κοινή ομάδα");
        ui.button((selected==null ? "Επιλογή ομάδας" : ClubDirectory.name(selected))+"  ⌄",
                ()->pick("Κοινή ομάδα",rooms,ClubDirectory::name,room->form(back,room)));
        if (selected==null || !allowed(selected.owner())) return;
        ui.title("Παραλήπτης");
        Button refresh=ui.button("Ανανέωση επαφών",()->form(back,selected));
        readInbox(open->contacts(selected,open,choices->{
            if (choices.isEmpty()) {
                ui.text("Δεν υπάρχουν νέες διαθέσιμες επαφές σε αυτή την ομάδα.");
                ui.button("Ιδιωτικά μηνύματα",this::inbox);
                return;
            }
            refresh.setVisibility(View.GONE);
            LinearLayout body=ClubDirectory.column(ui);
            ui.illustration(body);
            recipient(body,selected,choices,null);
        }));
    }

    private void contacts(Room room,List<Conversation> open,Consumer<List<Contact>> available) {
        if (!model.mayInvite() || !allowed(room.owner()) || !rooms.contains(room)) return;
        ui.directoryGet(model.contactsPath(room),raw->{
            if (!allowed(room.owner())) return;
            available.accept(model.available(fields(raw),room,open));
        });
    }

    private static String display(Contact person) { return person.name()+" · "+role(person.role()); }
    private void recipient(LinearLayout body,Room room,List<Contact> choices,Contact recipient) {
        if (!allowed(room.owner())) return;
        body.removeAllViews();
        ui.action(body,(recipient==null ? "Επιλογή επαφής" : display(recipient))+"  ⌄",
                ()->pick("Παραλήπτης",choices,ClubPrivateUI::display,person->recipient(body,room,choices,person)),false);
        ui.label(body,"Εμφανίζονται μόνο οι διαθέσιμες επαφές της συγκεκριμένης ομάδας.",15,MUTED,false);
        if (recipient!=null) ui.action(body,"Αποστολή πρόσκλησης",()->
                ClubDirectory.confirm(ui,"Αποστολή πρόσκλησης",display(recipient)+" · "+ClubDirectory.name(room),
                        "Αποστολή",()->sendInvitation(room,recipient)),true);
    }

    private void sendInvitation(Room room,Contact recipient) {
        if (!model.mayInvite() || !allowed(room.owner())) return;
        pending();
        readInbox(open->contacts(room,open,people->{
            if (!people.contains(recipient)) {
                ui.hint("Η επαφή δεν είναι πλέον διαθέσιμη. Έλεγξε τις προσκλήσεις.");
                return;
            }
            JSONObject command=object("organization_id",room.owner(),"group_id",room.group(),
                    "recipient_id",recipient.id().toString());
            ui.directoryPost(ClubPrivate.INVITE,command,raw->{
                if (!allowed(room.owner())) return;
                try { model.invited(fields(raw),room,recipient); }
                catch (RuntimeException invalid) {
                    ui.hint("Δεν επιβεβαιώθηκε η πρόσκληση. Έλεγξε τα ιδιωτικά μηνύματα.");
                    return;
                }
                inbox();
            });
        }));
    }

    private void history(Conversation thread,int offset) {
        if (!thread.active() || !allowed(thread.owner()) || offset<0 || offset>100000) return;
        Runnable latest=()->history(thread,0);
        ui.section("",MESSAGES);
        ui.returnTo(offset==0 ? this::inbox : latest);
        ClubDirectory.heading(ui,thread.peer().name());
        ui.accent(context(thread)+" · "+role(thread.peer().role()));
        ui.button(offset==0 ? "Ανανέωση συζήτησης" : "Πιο πρόσφατα",latest);
        ui.directoryGet(thread.messages()+"?offset="+offset,raw->{
            if (!allowed(thread.owner())) return;
            var page=model.messages(fields(raw),thread,offset);
            if (page.next()!=null) ui.button("Παλαιότερα μηνύματα",()->history(thread,page.next()));
            if (page.items().isEmpty()) ui.text("Δεν υπάρχουν μηνύματα σε αυτή τη σελίδα.");
            for (int i=page.items().size()-1;i>=0;i--) {
                var item=page.items().get(i);
                ClubDirectory.bubble(ui,item.mine(),item.author(),item.time(),item.body(),item.deleted());
            }
            if (offset==0) ClubDirectory.composer(ui,display(thread.peer())+" · "+context(thread),
                    content->send(thread,content));
        });
    }

    private void send(Conversation thread,String content) {
        if (!thread.active() || !allowed(thread.owner()) || !ClubChat.validBody(content)) return;
        Runnable reload=()->history(thread,0);
        ClubDirectory.sending(ui,this::inbox,()->verify(thread,reload));
        verify(thread,()->ui.directoryPost(thread.messages(),object("content",content),raw->{
            if (!allowed(thread.owner())) return;
            try { model.sent(fields(raw),thread,content); }
            catch (RuntimeException invalid) {
                ui.hint("Δεν επιβεβαιώθηκε η αποστολή. Έλεγξε τη συζήτηση.");
                return;
            }
            reload.run();
        }));
    }
}
