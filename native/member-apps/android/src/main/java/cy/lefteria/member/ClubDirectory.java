package cy.lefteria.member;

import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.*;
import android.text.InputFilter;
import android.text.InputType;
import android.text.SpannableString;
import android.text.style.ForegroundColorSpan;
import android.text.style.RelativeSizeSpan;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.function.Consumer;
import static cy.lefteria.member.MemberApi.*;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberNavigation.Route.MESSAGES;

/** Live member rooms and message controls. Drafts and row labels belong only to the current view. */
final class ClubDirectory {
    private static final int PANEL=0xff1c1c1c;
    private static final int INPUT=InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;
    static void open(MemberActivity ui) { list(ui,false); }
    static void inbox(MemberActivity ui) { list(ui,true); }

    private static void list(MemberActivity ui,boolean personal) {
        if (SCHOOL) return;
        ui.section("",MESSAGES);
        if (ui.directoryActor()==null) return;
        ClubPrivate model=new ClubPrivate(ui.directoryActor(),ui.role);
        heading(ui,personal ? "Ιδιωτικά μηνύματα" : "Μηνύματα");
        tabs(ui,"Ομάδες","Ιδιωτικά",personal,()->open(ui),()->inbox(ui));
        if (personal) ui.returnTo(()->open(ui));
        // A failed private read must leave the group directory independently available.
        Button retry=ui.button("Ανανέωση",()->list(ui,personal));
        ui.directoryGet(ClubChat.GROUPS,raw->{
            if (!model.current(ui.directoryActor(),ui.role)) return;
            var rooms=ClubChat.rooms(fields(raw),ui::directoryOwner);
            if (rooms.isEmpty()) {
                ui.text("Δεν υπάρχουν διαθέσιμες συνομιλίες για την επιλογή σου.");
                return;
            }
            ClubPrivateUI conversations=new ClubPrivateUI(ui,model,rooms);
            if (personal) {
                conversations.show(retry);
                return;
            }
            retry.setVisibility(View.GONE);
            EditText search=field(ui,"Αναζήτηση ομάδας",INPUT,120);
            search.setBackground(surface(ui,PANEL,16));
            search.setPadding(ui.dp(15),0,ui.dp(15),0);
            Drawable lens=ui.getDrawable(android.R.drawable.ic_menu_search).mutate();
            lens.setTint(MUTED);
            lens.setBounds(0,0,ui.dp(22),ui.dp(22));
            search.setCompoundDrawablesRelative(lens,null,null,null);
            search.setCompoundDrawablePadding(ui.dp(10));
            search.setMinHeight(ui.dp(52));
            search.setSingleLine(true);
            ui.illustration(search);
            LinearLayout rows=column(ui);
            ui.illustration(rows);
            List<Button> entries=new ArrayList<>();
            for (var room:rooms) {
                String title=name(room);
                entries.add(row(ui,rows,title,"Κοινή συζήτηση",room.owner().equals(ClubAgenda.TEAM)
                        ? R.drawable.crest : R.drawable.member_shirt,
                        ()->show(ui,model,room,false,0,()->open(ui))));
            }
            TextView empty=ui.label(rows,"Δεν βρέθηκε ομάδα.",15,MUTED,false);
            empty.setVisibility(View.GONE);
            MemberActivity.watch(search,()->{
                String term=ClubAnnouncements.folded(search.getText().toString());
                int found=0;
                for (Button entry:entries) {
                    boolean match=ClubAnnouncements.folded(entry.getText().toString()).contains(term);
                    entry.setVisibility(match ? View.VISIBLE : View.GONE);
                    if (match) found++;
                }
                empty.setVisibility(found>0 ? View.GONE : View.VISIBLE);
            });
            LinearLayout invitations=column(ui);
            ui.illustration(invitations);
            conversations.incoming(invitations);
            if (model.mayInvite()) ui.button("Νέα ιδιωτική πρόσκληση",()->conversations.invite(()->open(ui)));
            ui.button("Ανανέωση ομάδων",()->open(ui));
        });
    }

    static void fromTeams(MemberActivity ui,ClubChat.Room room,Runnable back) {
        if (SCHOOL || !"management".equals(ui.role)) return;
        ui.section("",MESSAGES);
        ui.returnTo(back);
        if (ui.directoryActor()==null || !ui.directoryOwner(room.owner())) {
            ui.hint("Η ομάδα δεν είναι διαθέσιμη για την επιλογή σου.");
            return;
        }
        ClubPrivate model=new ClubPrivate(ui.directoryActor(),ui.role);
        // A fresh membership, group ID and name have just been checked in teamDirectory.
        show(ui,model,room,false,0,back);
    }

    static String name(ClubChat.Room room) { return room.name()+" · "+ClubAgenda.label(room.owner()); }

    private static void show(MemberActivity ui,ClubPrivate model,ClubChat.Room room,
                             boolean teamOnly,int offset,Runnable back) {
        if (!model.current(ui.directoryActor(),ui.role) || !ui.directoryOwner(room.owner()) ||
                offset<0 || offset>100000) return;
        String path=room.path(ui.role,teamOnly);
        Runnable latest=()->show(ui,model,room,teamOnly,0,back);
        ui.section("",MESSAGES);
        ui.returnTo(offset==0 ? back : latest);
        heading(ui,name(room));
        if (ClubChat.players(ui.role))
            tabs(ui,"Κοινή συζήτηση","Παίκτες",teamOnly,
                    ()->show(ui,model,room,false,0,back),()->show(ui,model,room,true,0,back));
        else ui.accent("Κοινή συζήτηση");
        ui.button(offset==0 ? "Ανανέωση συζήτησης" : "Πιο πρόσφατα",latest);
        ui.directoryGet(path+"&offset="+offset,raw->{
            if (!model.current(ui.directoryActor(),ui.role) || !ui.directoryOwner(room.owner())) return;
            Map<String,Object> data=fields(raw);
            var page=ClubChat.page(data,room,teamOnly,offset);
            var source=ClubDay.rows(data,"messages",50);
            List<Boolean> own=new ArrayList<>();
            for (var item:source) own.add(model.mine(item.get("sender_id")));
            if (page.next()!=null)
                ui.button("Παλαιότερα μηνύματα",()->show(ui,model,room,teamOnly,page.next(),back));
            if (page.items().isEmpty()) ui.text("Δεν υπάρχουν μηνύματα σε αυτή τη σελίδα.");
            for (int i=page.items().size()-1;i>=0;i--) {
                var item=page.items().get(i);
                bubble(ui,own.get(i),item.author(),item.time(),item.body(),item.deleted(),
                        ClubPrivate.groupReactions(source.get(i)));
            }
            if (offset==0) composer(ui,name(room)+(teamOnly ? " · Παίκτες" : " · Κοινή συζήτηση"),content->{
                if (!model.current(ui.directoryActor(),ui.role) || !ui.directoryOwner(room.owner())) return;
                sending(ui,back,latest);
                if (teamOnly) ui.button("Κοινή συζήτηση",()->show(ui,model,room,false,0,back));
                ui.directoryPost(path,object("content",content),sent->{
                    if (!model.current(ui.directoryActor(),ui.role) || !ui.directoryOwner(room.owner())) return;
                    try {
                        var echo=ClubChat.message(fields(sent),room,teamOnly);
                        if (!model.mine(sent.opt("sender_id")) || echo.deleted() || !content.equals(echo.body()))
                            throw new SecurityException();
                    } catch (RuntimeException invalid) {
                        ui.hint("Δεν επιβεβαιώθηκε η αποστολή. Έλεγξε τη συζήτηση.");
                        return;
                    }
                    latest.run();
                });
            });
        });
    }

    static void sending(MemberActivity ui,Runnable back,Runnable reload) {
        ui.section("Αποστολή",MESSAGES);
        ui.returnTo(back);
        ui.button("Έλεγχος συζήτησης",reload);
    }

    static void heading(MemberActivity ui,String title) {
        TextView heading=ui.label(title,34,PAPER,true);
        heading.setPadding(0,0,0,ui.dp(12));
        heading.setAccessibilityHeading(true);
    }

    static LinearLayout column(MemberActivity ui) {
        LinearLayout body=new LinearLayout(ui);
        body.setOrientation(LinearLayout.VERTICAL);
        return body;
    }

    private static GradientDrawable surface(MemberActivity ui,int color,int radius) {
        GradientDrawable background=new GradientDrawable();
        background.setColor(color);
        background.setCornerRadius(ui.dp(radius));
        return background;
    }

    private static void tabs(MemberActivity ui,String a,String b,boolean second,Runnable first,Runnable next) {
        LinearLayout shell=column(ui);
        shell.setBackground(surface(ui,PANEL,16));
        int gap=ui.dp(4);
        shell.setPadding(gap,gap,gap,gap);
        Button left=ui.action(shell,a,first,!second),right=ui.action(shell,b,next,second);
        left.setSelected(!second);
        right.setSelected(second);
        left.setTextSize(15);
        right.setTextSize(15);
        left.setMinHeight(ui.dp(48));
        right.setMinHeight(ui.dp(48));
        ui.group(shell,left,right);
        ((LinearLayout.LayoutParams)shell.getChildAt(0).getLayoutParams()).topMargin=0;
        LinearLayout wrap=column(ui);
        wrap.setPadding(0,0,0,ui.dp(16));
        wrap.addView(shell,-1,-2);
        ui.illustration(wrap);
    }

    private static Drawable avatar(MemberActivity ui,String title) {
        String[] parts=title.trim().split("\\s+");
        String initials=parts[0].substring(0,parts[0].offsetByCodePoints(0,1));
        String last=parts[parts.length-1];
        if (parts.length>1) initials+=last.substring(0,last.offsetByCodePoints(0,1));
        String mark=initials.toUpperCase(Locale.ROOT);
        return new Drawable() {
            final Paint brush=new Paint(Paint.ANTI_ALIAS_FLAG);
            public int getIntrinsicWidth() { return ui.dp(42); }
            public int getIntrinsicHeight() { return ui.dp(42); }
            public void draw(Canvas canvas) {
                Rect frame=getBounds();
                brush.setColor(0xff262626);
                canvas.drawCircle(frame.exactCenterX(),frame.exactCenterY(),frame.width()/2f,brush);
                brush.setColor(PAPER);
                brush.setTextAlign(Paint.Align.CENTER);
                brush.setTextSize(ui.dp(15));
                brush.setTypeface(ui.clubFont("club_bold"));
                canvas.drawText(mark,frame.exactCenterX(),frame.exactCenterY()-(brush.ascent()+brush.descent())/2,brush);
            }
            public void setAlpha(int alpha) {}
            public void setColorFilter(ColorFilter filter) {}
            public int getOpacity() { return PixelFormat.TRANSLUCENT; }
        };
    }

    static Button row(MemberActivity ui,LinearLayout list,String title,String detail,int icon,Runnable open) {
        String description=title+"\n"+detail;
        SpannableString display=new SpannableString(description);
        display.setSpan(new ForegroundColorSpan(MUTED),title.length()+1,display.length(),0);
        display.setSpan(new RelativeSizeSpan(.84f),title.length()+1,display.length(),0);
        Button button=ui.action(list,description,open!=null ? open : ()->{},false);
        button.setText(display);
        button.setSingleLine(false);
        button.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        button.setMinHeight(ui.dp(72));
        button.setTextSize(17);
        button.setPadding(0,ui.dp(12),0,ui.dp(12));
        ColorDrawable line=new ColorDrawable(0xff343434);
        // Draw the separator inside the searchable target so hidden rows leave no gaps.
        LayerDrawable layers=new LayerDrawable(new Drawable[]{line,surface(ui,INK,0)});
        layers.setLayerInset(1,0,0,0,ui.dp(1));
        button.setBackground(new RippleDrawable(ColorStateList.valueOf(0x33ffffff),layers,null));
        Drawable mark=icon==0 ? avatar(ui,title) : ui.getDrawable(icon).mutate();
        if (icon!=0 && icon!=R.drawable.crest) {
            mark.setTint(ACCENT);
            mark=new InsetDrawable(mark,ui.dp(9));
        }
        mark.setBounds(0,0,ui.dp(42),ui.dp(42));
        Drawable arrow=null;
        if (open!=null) {
            arrow=ui.getDrawable(R.drawable.member_arrow).mutate();
            arrow.setTint(MUTED);
            arrow.setBounds(0,0,ui.dp(18),ui.dp(18));
        } else {
            button.setOnClickListener(null);
            button.setClickable(false);
        }
        button.setCompoundDrawablesRelative(mark,null,arrow,null);
        button.setCompoundDrawablePadding(ui.dp(12));
        ((LinearLayout.LayoutParams)button.getLayoutParams()).topMargin=0;
        return button;
    }

    static void bubble(MemberActivity ui,boolean own,String author,String time,String body,boolean deleted) {
        bubble(ui,own,author,time,body,deleted,"");
    }

    private static void bubble(MemberActivity ui,boolean own,String author,String time,String body,
                               boolean deleted,String reactions) {
        LinearLayout line=new LinearLayout(ui);
        line.setGravity(own ? Gravity.END : Gravity.START);
        int gap=ui.dp(30);
        line.setPadding(own ? gap : 0,ui.dp(12),own ? 0 : gap,0);
        LinearLayout message=column(ui);
        message.setScreenReaderFocusable(true);
        message.setPadding(ui.dp(14),ui.dp(9),ui.dp(14),ui.dp(7));
        boolean highlighted=own && !deleted;
        GradientDrawable shape=surface(ui,highlighted ? ACCENT : PANEL,18);
        int radius=ui.dp(18),small=ui.dp(4);
        shape.setCornerRadii(new float[]{radius,radius,radius,radius,own?small:radius,own?small:radius,
                own?radius:small,own?radius:small});
        message.setBackground(shape);
        if (!own) ui.label(message,author,14,ACCENT,true);
        ui.label(message,deleted ? "Το μήνυμα διαγράφηκε." : body,16,deleted ? MUTED : own ? INK : PAPER,false);
        if (!deleted && !reactions.isEmpty()) ui.label(message,reactions,14,own ? INK : ACCENT,true);
        TextView stamp=ui.label(message,time,12,highlighted ? 0xff493200 : MUTED,false);
        if (own) stamp.setContentDescription("Δικό σου μήνυμα · "+time);
        stamp.setGravity(Gravity.END);
        stamp.setPadding(0,0,0,0);
        line.addView(message,-2,-2);
        ui.illustration(line);
    }

    private static EditText field(MemberActivity ui,String purpose,int type,int limit) {
        EditText input=new EditText(ui);
        input.setInputType(type);
        input.setHint(purpose);
        input.setContentDescription(purpose);
        input.setTypeface(ui.clubFont("club_body"));
        input.setTextColor(PAPER);
        input.setHintTextColor(MUTED);
        input.setTextSize(16);
        input.setSaveEnabled(false);
        input.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        input.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
        input.setFilters(new InputFilter[]{new InputFilter.LengthFilter(limit)});
        return input;
    }

    static void composer(MemberActivity ui,String recipient,Consumer<String> send) {
        LinearLayout wrap=column(ui);
        wrap.setPadding(0,ui.dp(16),0,0);
        LinearLayout bar=new LinearLayout(ui);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        bar.setPadding(ui.dp(14),ui.dp(5),ui.dp(5),ui.dp(5));
        bar.setBackground(surface(ui,PANEL,28));
        EditText draft=field(ui,"Γράψε μήνυμα…",INPUT|InputType.TYPE_TEXT_FLAG_CAP_SENTENCES,10000);
        draft.setBackground(null);
        draft.setMinHeight(ui.dp(48));
        draft.setSingleLine(true);
        draft.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        bar.addView(draft,new LinearLayout.LayoutParams(0,-2,1));
        Button submit=ui.action(bar,"↑",()->{
            String content=draft.getText().toString().trim();
            if (!ClubChat.validBody(content)) {
                draft.setError("Γράψε ένα μήνυμα σε μία γραμμή.");
                return;
            }
            confirm(ui,"Αποστολή μηνύματος",recipient,"Αποστολή",()->{
                if (draft.isAttachedToWindow() && content.equals(draft.getText().toString().trim())) send.accept(content);
            });
        },true);
        submit.setContentDescription("Αποστολή μηνύματος");
        submit.setTooltipText("Αποστολή μηνύματος");
        submit.setTextSize(24);
        submit.setPadding(0,0,0,0);
        submit.setLayoutParams(new LinearLayout.LayoutParams(ui.dp(48),ui.dp(48)));
        submit.setBackground(surface(ui,ACCENT,24));
        wrap.addView(bar,-1,-2);
        ui.illustration(wrap);
        bar.post(()->{
            if (bar.isAttachedToWindow() && bar.isShown())
                bar.requestRectangleOnScreen(new Rect(0,0,bar.getWidth(),bar.getHeight()),true);
        });
    }

    static void confirm(MemberActivity ui,String title,String detail,String positive,Runnable proceed) {
        if (ui.dialogOpen()) return;
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(title).setMessage(detail)
                .setNegativeButton("Άκυρο",null).setPositiveButton(positive,(dialog,index)->{
                    if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || ui.directoryActor()==null) return;
                    ui.dismissClubDialog();
                    proceed.run();
                }));
    }
}
