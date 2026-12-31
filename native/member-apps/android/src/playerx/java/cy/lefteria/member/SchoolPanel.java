package cy.lefteria.member;

import android.animation.ValueAnimator;
import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.*;
import android.view.*;
import android.widget.*;
import java.util.List;
import android.text.SpannableString;
import android.text.style.ForegroundColorSpan;
import org.json.JSONObject;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberNavigation.*;
import static cy.lefteria.member.MemberApi.*;
import static cy.lefteria.member.PlayerProgress.*;

/** PlayerX-only views, scoped to one screen. No static learner state or persisted results. */
final class SchoolPanel {
    private static final int GOLD=0xffffd477, PANEL=0xff151916, BORDER=0xff2b342e;
    private final MemberActivity ui;
    SchoolPanel(MemberActivity ui) { this.ui=ui; }

    private int dp(int value) { return ui.dp(value); }
    private LinearLayout box(boolean horizontal) {
        LinearLayout view=new LinearLayout(ui);
        view.setOrientation(horizontal ? LinearLayout.HORIZONTAL : LinearLayout.VERTICAL);
        view.setGravity(horizontal ? Gravity.CENTER_VERTICAL : Gravity.START);
        view.setBaselineAligned(false);
        return view;
    }
    private LinearLayout add(LinearLayout parent,boolean horizontal,int top) {
        LinearLayout item=box(horizontal);
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);
        lp.topMargin=dp(top);
        parent.addView(item,lp);
        return item;
    }
    private TextView text(LinearLayout box,String s,int size,int color,boolean bold) {
        TextView t=ui.label(box,s,size,color,bold);
        t.setPadding(0,dp(3),0,dp(3));
        t.setLineSpacing(0,1.04f);
        return t;
    }
    private void surface(View view,int fill,int stroke,int radius) {
        GradientDrawable bg=new GradientDrawable();
        bg.setColor(fill);
        bg.setCornerRadius(dp(radius));
        bg.setStroke(dp(1),stroke);
        view.setBackground(bg);
        view.setClipToOutline(true);
    }
    private void clickable(View view,String label,Runnable task) {
        view.setMinimumHeight(dp(48));
        view.setContentDescription(label);
        view.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        view.setFocusable(true);
        view.setForeground(new RippleDrawable(ColorStateList.valueOf(0x33ffffff),null,null));
        view.setOnClickListener(v->{
            if (v.isAttachedToWindow() && v.isShown() && ui.practiceAllowed()) task.run();
        });
    }
    private static int player(String id) {
        return switch (id) {
            case "goalkeeper" -> R.drawable.px_goalkeeper;
            case "defender" -> R.drawable.px_defender;
            case "midfielder" -> R.drawable.px_midfielder;
            default -> R.drawable.px_forward;
        };
    }
    private static Drawable photo(MemberActivity ui,String id,boolean small) {
        Bitmap source=BitmapFactory.decodeResource(ui.getResources(),player(id));
        BitmapDrawable person=new BitmapDrawable(ui.getResources(),source);
        person.setGravity(Gravity.FILL);
        GradientDrawable shade=new GradientDrawable(small ? GradientDrawable.Orientation.BOTTOM_TOP :
                GradientDrawable.Orientation.LEFT_RIGHT,small ? new int[]{0xf4070b08,0x44061108,0x00061006} :
                new int[]{0xfb09160f,0x980a130c,0x050c120d});
        return new LayerDrawable(new Drawable[]{person,shade}) {
            @Override public void draw(Canvas canvas) {
                int save=canvas.save();
                float radius=ui.dp(small ? 15 : 18);
                Path mask=new Path();
                mask.addRoundRect(new RectF(getBounds()),radius,radius,Path.Direction.CW);
                canvas.clipPath(mask);
                super.draw(canvas);
                canvas.restoreToCount(save);
            }
            @Override public int getMinimumHeight() { return 0; }
            @Override public int getMinimumWidth() { return 0; }
            @Override protected void onBoundsChange(Rect bounds) {
                super.onBoundsChange(bounds);
                int w=bounds.width(),h=bounds.height();
                if (w<1 || h<1) return;
                float scale=Math.max(w/(float)source.getWidth(),h/(float)source.getHeight());
                int pw=Math.round(source.getWidth()*scale),ph=Math.round(source.getHeight()*scale);
                int left=Math.round((w-pw)*.68f);
                person.setBounds(left,0,left+pw,ph);
                shade.setBounds(0,0,w,h);
            }
        };
    }
    static void playerCard(MemberActivity ui,LinearLayout card,String id) {
        playerCard(ui,card,id,false);
    }
    private static void playerCard(MemberActivity ui,LinearLayout card,String id,boolean small) {
        card.setBackground(photo(ui,id,small));
        card.setOutlineProvider(new ViewOutlineProvider(){
            @Override public void getOutline(View view,Outline outline) {
                outline.setRoundRect(0,0,view.getWidth(),view.getHeight(),ui.dp(18));
            }
        });
        card.setClipToOutline(true);
    }
    private void meter(LinearLayout parent,int n,int target,int color,String description) {
        ProgressBar bar=new ProgressBar(ui,null,android.R.attr.progressBarStyleHorizontal);
        bar.setMax(target);bar.setProgress(n);
        bar.setProgressTintList(ColorStateList.valueOf(color));
        bar.setProgressBackgroundTintList(ColorStateList.valueOf(0xff3a443e));
        bar.setContentDescription(description);
        parent.addView(bar,-1,dp(12));
    }
    private void medal(LinearLayout parent,Medal m,boolean dim,int size) {
        ImageView image=new ImageView(ui);
        image.setImageResource(switch(m) {
            case LESSON -> R.drawable.px_first_lesson;
            case TEST -> R.drawable.px_first_assessment;
            case STEADY -> R.drawable.px_learning_consistency;
            case SCHOLAR -> R.drawable.px_football_scholar;
            case IQ -> R.drawable.px_first_football_iq;
            case EXPLORER -> R.drawable.px_football_iq_explorer;
            case MASTER -> R.drawable.px_football_iq_scholar;
        });
        if (dim) {
            ColorMatrix gray=new ColorMatrix();
            gray.setSaturation(0);
            image.setColorFilter(new ColorMatrixColorFilter(gray));
            image.setAlpha(.55f);
        }
        image.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        parent.addView(image,dp(size),dp(size));
    }
    void display(LinearLayout stack,Route route,String name) {
        if (route==Route.HOME) { home(stack,name); return; }
        text(stack,route.title,27,PAPER,true).setAccessibilityHeading(true);
        if (route==Route.PROGRESS) { progress(stack); return; }
        LinearLayout slot=add(stack,false,8);
        text(slot,"Φορτώνουμε τη συλλογή σου…",15,MUTED,false);
        ui.schoolRead(false,SchoolRead.MEDALS,r->{
            slot.removeAllViews();
            PlayerProgress data=read(r);
            if (data==null) { unavailable(slot,"Η συλλογή δεν είναι διαθέσιμη.",route); return; }
            album(slot,data);
        });
    }
    private void album(LinearLayout slot,PlayerProgress data) {
        LinearLayout banner=add(slot,false,0);
        playerCard(ui,banner,"forward");
        banner.setPadding(dp(18),dp(14),dp(18),dp(17));
        text(banner,data.earned()==7 ? "ΠΛΗΡΗΣ ΣΥΛΛΟΓΗ" : "Η ΣΥΛΛΟΓΗ ΜΟΥ",12,GOLD,true);
        text(banner,data.earned()+" / 7",35,PAPER,true);
        text(banner,"Μαθήματα  "+data.section(Shelf.EARNED,false).size()+" / 4     ·     Football IQ  "+
                data.section(Shelf.EARNED,true).size()+" / 3",14,PAPER,true);
        LinearLayout track=add(banner,true,9);
        for (int i=0;i<7;i++) {
            View bar=new View(ui);
            int color=i<data.earned()?GOLD:0x55ffffff;
            surface(bar,color,color,3);
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(0,dp(5),1);
            lp.setMarginStart(i==0?0:dp(4));
            track.addView(bar,lp);
        }
        LinearLayout inbox=add(slot,false,0);
        if (data.earned()>0) {
            text(inbox,"Έλεγχος για νέα βραβεία…",14,MUTED,false);
            ui.schoolRead(true,SchoolRead.CELEBRATIONS,q -> {
                List<Award> waiting=confirmed(data,q);
                if (waiting==null) { queueUnavailable(inbox); return; }
                inbox.removeAllViews();
                if (waiting.isEmpty()) return;
                Award item=waiting.get(0);
                LinearLayout news=add(inbox,true,10);
                surface(news,0xff201f17,0xff534a32,16);
                news.setPadding(dp(12),dp(9),dp(16),dp(9));
                medal(news,item.medal(),false,49);
                LinearLayout copy=box(false);
                news.addView(copy,new LinearLayout.LayoutParams(0,-2,1));
                copy.setPadding(dp(10),0,dp(6),0);
                String heading=waiting.size()==1 ? "1 νέο βραβείο" : waiting.size()+" νέα βραβεία";
                text(copy,heading,16,GOLD,true);
                text(copy,item.medal().title,14,PAPER,false);
                text(news,"›",24,GOLD,true).getLayoutParams().width=-2;
                clickable(news,heading+" · "+item.medal().title+" · Άνοιγμα",()->
                        showWin(data,waiting,()->queueUnavailable(inbox),false));
            });
        }
        LinearLayout controls=add(slot,false,0);
        LinearLayout gallery=add(slot,false,0);
        Button[] buttons=new Button[Shelf.values().length];
        for (Shelf shelf:Shelf.values()) {
            buttons[shelf.ordinal()]=ui.action(controls,shelf.label,()->
                    gallery(gallery,data,shelf,buttons),false);
        }
        ui.group(controls,buttons);
        gallery(gallery,data,Shelf.ALL,buttons);
        ui.action(slot,"Ανανέωση συλλογής",()->ui.schoolLink(Route.AWARDS),false);
    }

    private void queueUnavailable(LinearLayout inbox) {
        inbox.removeAllViews();
        text(inbox,"Έλεγξε ξανά αν υπάρχουν νέα βραβεία.",14,MUTED,false);
        ui.action(inbox,"Έλεγχος βραβείων",()->ui.schoolLink(Route.AWARDS),false);
    }

    private void gallery(LinearLayout body,PlayerProgress data,Shelf shelf,Button[] buttons) {
        for (Shelf option:Shelf.values()) {
            boolean active=option==shelf;
            Button b=buttons[option.ordinal()];
            b.setSelected(active);
            b.setEnabled(!active);
            ui.styleChoice(b,active);
        }
        body.removeAllViews();
        boolean narrow=ui.getResources().getConfiguration().screenWidthDp<350 ||
                ui.getResources().getConfiguration().fontScale>1.18f;
        for (boolean iq:new boolean[]{false,true}) {
            List<Award> items=data.section(shelf,iq);
            if (items.isEmpty()) continue;
            LinearLayout heading=add(body,true,16);
            TextView title=text(heading,iq ? "Football IQ" : "Μαθήματα",19,PAPER,true);
            title.setAccessibilityHeading(true);
            title.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));
            String score=data.section(Shelf.EARNED,iq).size()+" / "+data.section(Shelf.ALL,iq).size();
            TextView total=text(heading,score,14,GOLD,true);
            total.setContentDescription("Κερδισμένα · "+score);
            total.getLayoutParams().width=-2;
            for (int i=0;i<items.size();i+=narrow?1:2) {
                LinearLayout row=add(body,true,9);
                tile(row,items.get(i),false);
                if (!narrow && i+1<items.size()) tile(row,items.get(i+1),true);
            }
        }
        if (body.getChildCount()==0) {
            LinearLayout empty=add(body,false,14);
            surface(empty,PANEL,BORDER,18);
            empty.setPadding(dp(16),dp(12),dp(16),dp(14));
            text(empty,shelf==Shelf.GOALS ? "Τα κέρδισες όλα!" : "Εδώ θα μπουν τα βραβεία σου.",18,PAPER,true);
            ui.action(empty,"Δες όλα τα βραβεία",()->gallery(body,data,Shelf.ALL,buttons),true);
        }
    }

    private void tile(LinearLayout row,Award item,boolean second) {
        LinearLayout tile=box(false);
        tile.setGravity(Gravity.CENTER_HORIZONTAL);
        tile.setPadding(dp(10),dp(11),dp(10),dp(12));
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(0,-1,1);
        if (second) lp.setMarginStart(dp(10));
        row.addView(tile,lp);
        surface(tile,item.earned()?0xff191b14:PANEL,item.earned()?0xff48412b:BORDER,17);
        Medal m=item.medal();
        medal(tile,m,!item.earned(),82);
        TextView title=text(tile,m.title,16,PAPER,true);
        title.setGravity(Gravity.CENTER);
        String score=item.progress()+" / "+m.target;
        if (item.earned()) {
            text(tile,"✓  "+item.status(),13,ACCENT,true).setGravity(Gravity.CENTER);
        } else {
            text(tile,score+"  ·  "+item.status(),13,MUTED,false).setGravity(Gravity.CENTER);
            meter(tile,item.progress(),m.target,GOLD,score);
        }
        clickable(tile,m.title+" · "+item.status()+" · "+score,()->{
            LinearLayout panel=popup();
            center(panel,item.iq() ? "FOOTBALL IQ" : "ΜΑΘΗΜΑΤΑ",13,GOLD);
            medal(panel,m,false,146);
            center(panel,m.title,23,PAPER);
            center(panel,item.status(),17,item.earned()?ACCENT:GOLD);
            if (!item.earned()) {
                meter(panel,item.progress(),m.target,GOLD,score);
                center(panel,score,14,PAPER);
            }
            center(panel,m.goal,16,MUTED);
            show(panel,item.iq() ? "Η πρόοδός μου" : "Η διαδρομή μου",
                    ()->ui.schoolLink(item.iq() ? Route.PROGRESS : Route.JOURNEY),"Κλείσιμο");
        });
    }



    void assessment(Assessment grade) {
        ui.section("Αποτέλεσμα",Route.JOURNEY);
        LinearLayout stack=box(false);
        ui.illustration(stack);
        LinearLayout art=add(stack,false,0);
        playerCard(ui,art,"midfielder");
        art.setPadding(dp(18),dp(15),dp(18),dp(16));
        text(art,grade.score()==grade.total() ? "ΟΛΑ ΣΩΣΤΑ!" : "ΤΟ ΣΚΟΡ ΣΟΥ",13,ACCENT,true);
        TextView score=text(art,grade.score()+" / "+grade.total(),38,PAPER,true);
        score.setContentDescription(grade.score()+" από "+grade.total());
        score.setShadowLayer(dp(4),0,dp(1),Color.BLACK);
        text(art,"σωστές απαντήσεις",16,PAPER,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
        Button next=ui.action(art,"Η διαδρομή μου   →",()->ui.schoolLink(Route.JOURNEY),true);
        next.getLayoutParams().width=ViewGroup.LayoutParams.WRAP_CONTENT;
        next.setTextSize(15);
        if (grade.decisions().isEmpty()) {
            text(add(stack,false,16),"Δεν υπάρχουν αναλυτικές εξηγήσεις για αυτή την αξιολόγηση.",16,MUTED,false);
        } else {
            text(add(stack,false,17),"Οι απαντήσεις μου",20,PAPER,true).setAccessibilityHeading(true);
            LinearLayout rows=box(false);
            if (grade.score()!=grade.total()) {
                LinearLayout filters=add(stack,false,0);
                Button[] buttons=new Button[2];
                buttons[0]=ui.action(filters,"Όλες ("+grade.total()+")",()->answers(rows,grade,false,buttons),false);
                buttons[1]=ui.action(filters,"Επανάληψη ("+(grade.total()-grade.score())+")",
                        ()->answers(rows,grade,true,buttons),false);
                ui.group(filters,buttons);
                answers(rows,grade,false,buttons);
            } else answers(rows,grade,false,new Button[0]);
            stack.addView(rows,-1,-2);
        }
        completed("Μπράβο!","Ολοκλήρωσες την αξιολόγηση.\n"+grade.score()+" / "+grade.total()+
                " σωστές απαντήσεις",true,true);
    }
    private void answers(LinearLayout rows,Assessment grade,boolean missed,Button[] filters) {
        if (!ui.practiceAllowed() || ui.dialogOpen()) return;
        for (int i=0;i<filters.length;i++) {
            boolean active=missed==(i==1);
            filters[i].setSelected(active);
            filters[i].setEnabled(!active);
            ui.styleChoice(filters[i],active);
        }
        rows.removeAllViews();
        List<Decision> decisions=grade.review(missed);
        for (int i=0;i<decisions.size();i++) {
            int index=i;
            Decision item=decisions.get(i);
            String state=item.correct() ? "Σωστά" : "Δες ξανά";
            int color=item.correct() ? ACCENT : GOLD;
            LinearLayout row=add(rows,true,10);
            row.setPadding(dp(12),dp(10),dp(14),dp(10));
            surface(row,item.correct() ? PANEL : 0xff201f17,item.correct() ? BORDER : 0xff534a32,16);
            TextView mark=text(row,item.correct() ? "✓" : "↻",18,color,true);
            mark.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            surface(mark,item.correct() ? 0xff1e3719 : 0xff3a311c,Color.TRANSPARENT,20);
            mark.setGravity(Gravity.CENTER);
            mark.setLayoutParams(new LinearLayout.LayoutParams(dp(40),dp(40)));
            mark.setPadding(0,0,0,0);
            LinearLayout body=box(false);
            body.setPadding(dp(12),0,dp(6),0);
            row.addView(body,new LinearLayout.LayoutParams(0,-2,1));
            String title="Ερώτηση "+item.number()+"  ·  "+state;
            text(body,title,13,color,true);
            text(body,item.prompt(),16,PAPER,true);
            text(row,"›",24,MUTED,true).getLayoutParams().width=-2;
            clickable(row,title+" · "+item.prompt()+" · Εξήγηση",()->{
                if (ui.quizActive(row)) explanation(decisions,index);
            });
        }
    }

    private void explanation(List<Decision> items,int index) {
        Decision item=items.get(index);
        int color=item.correct() ? ACCENT : GOLD;
        LinearLayout panel=popup();
        String status=item.correct() ? "Σωστά" : "Δες ξανά";
        text(panel,"Ερώτηση "+item.number()+"  ·  "+status,15,color,true).setAccessibilityHeading(true);
        text(panel,item.prompt(),22,PAPER,true);
        LinearLayout selection=add(panel,false,12);
        surface(selection,item.correct() ? 0xff1b2c19 : 0xff29251b,item.correct() ? BORDER : 0xff534a32,15);
        selection.setPadding(dp(14),dp(10),dp(14),dp(10));
        text(selection,"Η απάντησή σου",14,color,true);
        text(selection,item.answer(),17,PAPER,true);
        if (!item.explanation().isEmpty()) {
            text(add(panel,false,14),"Τι να θυμάσαι",15,ACCENT,true);
            text(panel,item.explanation(),17,PAPER,false);
        }
        if (items.size()>1) {
            String position=(index+1)+" / "+items.size();
            meter(add(panel,false,15),index+1,items.size(),ACCENT,"Επισκόπηση "+position);
            text(panel,position,14,MUTED,false).setGravity(Gravity.CENTER);
        }
        boolean more=index+1<items.size();
        Button next=ui.action(panel,more ? "Επόμενη" : "Τέλος",()->turnPage(panel,items,more ? index+1 : -1),true);
        if (index>0) {
            Button previous=ui.action(panel,"Προηγούμενη",()->turnPage(panel,items,index-1),false);
            ui.group(panel,previous,next);
        }
        if (more) ui.action(panel,"Κλείσιμο",()->turnPage(panel,items,-1),false);
        ScrollView scroll=new ScrollView(ui);
        scroll.setPadding(dp(12),dp(8),dp(12),dp(8));
        scroll.addView(panel,-1,-2);
        ui.schoolDialog(new AlertDialog.Builder(ui).setView(scroll));
    }
    private void turnPage(LinearLayout panel,List<Decision> items,int index) {
        if (!ui.dialogOpen() || !panel.isAttachedToWindow() || !ui.practiceAllowed()) return;
        ui.dismissClubDialog();
        if (index>=0) explanation(items,index);
    }

    private void unavailable(LinearLayout slot,String title,Route route) {
        text(slot,title,16,MUTED,false);
        ui.action(slot,"Νέα προσπάθεια",()->ui.schoolLink(route),false);
    }
    private static PlayerProgress read(JSONObject response) {
        try { return response==null ? null : new PlayerProgress(fields(response)); }
        catch (IllegalArgumentException invalid) { return null; }
    }
    private static List<Award> confirmed(PlayerProgress data,JSONObject response) {
        try { return response==null ? null : data.celebrations(fields(response),null); }
        catch (IllegalArgumentException invalid) { return null; }
    }
    private void home(LinearLayout stack,String name) {
        String first=name.trim().split("\\s+")[0].replaceFirst("(?<=[οηα])ς$","");
        String hello=first.isEmpty() ? "Πάμε για μπάλα!" : "Πάμε, "+first+"!";
        SpannableString greeting=new SpannableString(hello);
        if (!first.isEmpty()) greeting.setSpan(new ForegroundColorSpan(ACCENT),6,hello.length(),0);
        TextView welcome=text(stack,hello,26,PAPER,true);
        welcome.setText(greeting);
        welcome.setAccessibilityHeading(true);
        LinearLayout task=add(stack,false,13);
        banner(task,null);
        ui.schoolRead(false,SchoolRead.LESSON,page->banner(task,page));
        LinearLayout target=add(stack,false,14);
        text(target,"Αναζήτηση επόμενου στόχου…",14,MUTED,false);
        ui.schoolRead(true,SchoolRead.MEDALS,r->{
            target.removeAllViews();
            PlayerProgress data=read(r);
            if (data==null) {
                text(target,"Τα βραβεία δεν είναι διαθέσιμα αυτή τη στιγμή.",14,MUTED,false);
                return;
            }
            Award goal=data.goal();
            awardPreview(target,goal==null ? data.items.get(6) : goal);
        });
        LinearLayout weekly=add(stack,false,14);
        surface(weekly,PANEL,BORDER,17);
        weekly.setPadding(dp(15),dp(10),dp(15),dp(12));
        text(weekly,"PLAYERX  /  UNITY",12,ACCENT,true);
        text(weekly,"Άσκηση εβδομάδας  ›",19,PAPER,true);
        text(weekly,"Δες την αποστολή σου και παίξε στο γήπεδο.",14,MUTED,false);
        clickable(weekly,"Άσκηση εβδομάδας στο PlayerX Unity",()->new WeeklyExercise(ui).open());
        Practice previous=ui.lastPractice();
        if (previous!=null) {
            LinearLayout resume=add(stack,false,15);
            text(resume,"Συνέχισε ως "+previous.label().toLowerCase(java.util.Locale.forLanguageTag("el")),18,PAPER,true);
            ui.action(resume,"Προτεινόμενη φάση",()->ui.resumePractice(previous,PracticeTarget.NEXT),true);
            ui.action(resume,previous.listTitle(previous.position()),()->ui.resumePractice(previous,PracticeTarget.TRACK),false);
        }
        LinearLayout positions=add(stack,false,15);
        text(positions,"Εξάσκηση ανά θέση",19,PAPER,true).setAccessibilityHeading(true);
        positions(positions,null);
        LinearLayout more=add(stack,false,12);
        boolean club="player".equals(ui.role);
        ui.action(more,club ? "Τάξεις και εβδομαδιαίο κουίζ" : "Επόμενο μάθημα",
                ()->ui.schoolLink(club ? Route.CLASSES : Route.LESSON),false);
        ui.action(more,"Καθοδήγηση και βίντεο ανά θέση",()->ui.schoolLink(Route.PRACTICE),false);
    }
    private void positions(LinearLayout positions,ReadingGuide guide) {
        int cols=ui.getResources().getConfiguration().fontScale>1.3f ||
                ui.getResources().getConfiguration().screenWidthDp<350 ? 1 : 2;
        LinearLayout row=null;
        int col=0;
        for (Quick item:new Quick[]{Quick.GOALKEEPER,Quick.DEFENDER,Quick.MIDFIELDER,Quick.FORWARD}) {
            if (col==0) row=add(positions,true,9);
            LinearLayout tile=box(false);
            tile.setGravity(Gravity.BOTTOM);
            tile.setPadding(dp(9),dp(10),dp(9),dp(8));
            playerCard(ui,tile,item.target.position,true);
            TextView label=text(tile,item.title,14,PAPER,true);
            label.setShadowLayer(dp(4),0,dp(1),Color.BLACK);
            if (guide==null) clickable(tile,item.title,()->ui.openTask(item));
            else {
                ReadingGuide.Track path=guide.track(item.target.position);
                int count=path.reviewCount();
                String caption=count==0 ? "Όλες οι φάσεις" : count==1 ? "1 για επανάληψη" : count+" για επανάληψη";
                text(tile,caption,13,count>0 ? ACCENT : PAPER,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
                clickable(tile,item.title+" · "+caption,()->new Reading(ui).fromProgress(path.position(),count>0));
            }
            tile.setMinimumHeight(dp(cols==1 ? 93 : 119));
            LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-2,1);
            if (col>0) p.leftMargin=dp(10);
            row.addView(tile,p);
            col=(col+1)%cols;
        }
    }
    private void banner(LinearLayout box,JSONObject unit) {
        box.removeAllViews();
        Journey plan=unit==null ? null : journey(fields(unit),java.time.Instant.now());
        if (plan!=null) {
            journeyCard(box,plan,true);
            return;
        }
        boolean first=unit!=null && "not_started".equals(value(unit,"status"));
        LinearLayout art=hero(box,"forward","ΣΧΟΛΗ",first ? "Το πρώτο σου μάθημα" : "Η διαδρομή μου");
        homeAction(art,first ? "Δες τη σχολή" : "Άνοιγμα διαδρομής",Route.JOURNEY);
    }
    private LinearLayout hero(LinearLayout parent,String player,String meta,String title) {
        surface(parent,0xff121a15,BORDER,21);
        LinearLayout art=add(parent,false,0);
        playerCard(ui,art,player);
        art.setPadding(dp(17),dp(17),dp(16),dp(17));
        art.setMinimumHeight(dp(165));
        art.setGravity(Gravity.CENTER_VERTICAL);
        text(art,"//  "+meta,12,ACCENT,true);
        TextView heading=text(art,title,27,PAPER,true);
        heading.setPadding(0,dp(7),dp(title.length()>42 || narrow() ? 0 : 84),dp(7));
        heading.setShadowLayer(dp(5),0,dp(2),Color.BLACK);
        heading.setAccessibilityHeading(true);
        return art;
    }
    void intro(String title,String detail) {
        LinearLayout panel=box(false);
        ui.illustration(panel);
        LinearLayout art=hero(panel,"midfielder","ΣΧΟΛΗ",title);
        text(art,detail,16,PAPER,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
    }
    private boolean narrow() {
        var config=ui.getResources().getConfiguration();
        return config.screenWidthDp<355 || config.fontScale>1.16f;
    }
    private void homeAction(LinearLayout box,String title,Route route) {
        Button cta=ui.action(box,title+"   →",()->ui.schoolLink(route),true);
        cta.getLayoutParams().width=ViewGroup.LayoutParams.WRAP_CONTENT;
        cta.setTextSize(15);
    }
    private void journeyCard(LinearLayout parent,Journey plan,boolean home) {
        LinearLayout art=hero(parent,plan.step()==0 ? "defender" : plan.step()==1 ? "forward" : "midfielder",
                plan.heading(),plan.title());
        if (plan.step()!=0) {
            String result=plan.result().isEmpty() ? "✓  Ολοκλήρωσες το μάθημα" : "✓  "+plan.result();
            text(art,result,14,ACCENT,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
        }
        if (home) {
            if (plan.step()!=0) timing(art,plan);
            String action=switch (plan.stage()) {
                case READ -> "Διάβασε το μάθημα";
                case TEST -> "Πήγαινε στο τεστ";
                case CHECK_NEXT -> "Άνοιξε τη διαδρομή";
                default -> plan.schedule().isEmpty() ? "Έλεγχος διαθεσιμότητας" : "Πάμε για εξάσκηση";
            };
            boolean practice=plan.waiting() && !plan.schedule().isEmpty();
            homeAction(art,action,practice ? Route.PRACTICE : Route.JOURNEY);
            if (practice) {
                Button link=ui.action(parent,"Η διαδρομή μου   ›",()->ui.schoolLink(Route.JOURNEY),false);
                link.setTextSize(15);
                link.setMinHeight(dp(48));
            }
        }
        steps(parent,plan.step());
    }
    private void steps(LinearLayout parent,int current) {
        boolean column=narrow();
        LinearLayout row=add(parent,!column,0);
        row.setPadding(dp(13),dp(10),dp(13),dp(10));
        String[] labels={"Μάθημα","Τεστ","Συνέχεια"};
        for (int i=0;i<3;i++) {
            boolean done=i<current, active=i==current;
            if (i>0 && !column) {
                View line=new View(ui);
                line.setBackgroundColor(i<=current ? 0xff70ad40 : 0xff39433b);
                LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(0,dp(2),1);
                lp.setMargins(dp(6),0,dp(6),0);
                row.addView(line,lp);
            }
            LinearLayout step=box(true);
            row.addView(step,-2,-2);
            step.setPadding(0,dp(2),0,dp(2));
            TextView mark=text(step,done ? "✓" : String.valueOf(i+1),12,done ? Color.BLACK : active ? ACCENT : MUTED,true);
            mark.setGravity(Gravity.CENTER);
            mark.setPadding(0,0,0,0);
            int size=dp(column ? 30 : 22);
            mark.setMinWidth(size);
            mark.setMinHeight(size);
            surface(mark,done ? ACCENT : active ? 0xff22351a : PANEL,i<=current ? ACCENT : 0xff525d54,24);
            TextView label=text(step,labels[i],13,active ? PAPER : MUTED,active);
            label.setPadding(dp(5),0,0,0);
            step.setContentDescription(labels[i]+(done ? " · ολοκληρώθηκε" : active ? " · τρέχον βήμα" : ""));
            step.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        }
    }
    private void timing(LinearLayout parent,Journey plan) {
        text(parent,plan.message(),15,PAPER,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
        if (!plan.schedule().isEmpty())
            text(parent,plan.schedule()+"  (ώρα Κύπρου)",15,GOLD,true).setShadowLayer(dp(4),0,dp(1),Color.BLACK);
    }
    private LinearLayout note(LinearLayout parent) {
        LinearLayout card=add(parent,false,12);
        surface(card,PANEL,BORDER,17);
        card.setPadding(dp(15),dp(12),dp(15),dp(12));
        return card;
    }
    void unit(JSONObject page,boolean completed,Runnable complete,Runnable test,Runnable advance) {
        Journey plan=journey(fields(page),java.time.Instant.now());
        if (plan==null || completed && plan.stage()==Stage.READ) {
            ui.text("Δεν επιβεβαιώθηκε η πρόοδος. Πάτησε Ανανέωση για νέο έλεγχο.");
            return;
        }
        LinearLayout stack=box(false);
        ui.illustration(stack);
        journeyCard(add(stack,false,6),plan,false);
        if (plan.step()==1 && Boolean.TRUE.equals(page.opt("quiz_reminder")))
            text(stack,"Έχεις μια αξιολόγηση σε εκκρεμότητα.",15,ACCENT,true);
        else if (plan.stage()==Stage.TEST && Boolean.TRUE.equals(page.opt("quiz_ready_notice")))
            text(stack,"Η αξιολόγησή σου είναι διαθέσιμη.",15,ACCENT,true);
        else if (plan.stage()==Stage.READ && Boolean.TRUE.equals(page.opt("lesson_ready_notice")))
            text(stack,"Το νέο σου μάθημα είναι διαθέσιμο.",15,ACCENT,true);
        if (plan.stage()==Stage.READ) {
            lesson(stack,plan);
            ui.action(stack,"Ολοκλήρωση μαθήματος",complete,true);
            return;
        }
        LinearLayout card=note(stack);
        timing(card,plan);
        if (plan.waiting()) text(card,plan.schedule().isEmpty() ? "Πάτησε Ανανέωση για νέο έλεγχο." :
                "Μέχρι τότε, δοκίμασε μια φάση στη θέση σου.",14,MUTED,false);
        if (plan.stage()==Stage.TEST) ui.action(card,"Έναρξη αξιολόγησης",test,true);
        if (plan.stage()==Stage.CHECK_NEXT) ui.action(card,"Έλεγχος επόμενης ενότητας",advance,true);
        ui.action(card,"Εξάσκηση ανά θέση",()->ui.schoolLink(Route.PRACTICE),plan.waiting());
        Button review=ui.action(stack,"Δες ξανά το μάθημα  +",()->{},false);
        LinearLayout reread=add(stack,false,0);
        reread.setVisibility(View.GONE);
        review.setOnClickListener(v->{
            if (!ui.quizActive(v)) return;
            boolean open=reread.getVisibility()==View.GONE;
            if (open && reread.getChildCount()==0) lesson(reread,plan);
            reread.setVisibility(open ? View.VISIBLE : View.GONE);
            review.setText(open ? "Κλείσιμο μαθήματος  −" : "Δες ξανά το μάθημα  +");
        });
        if (completed) completed("Μπράβο!","Ολοκλήρωσες το μάθημα «"+plan.title()+"».",true,false);
    }
    private void lesson(LinearLayout parent,Journey plan) {
        LinearLayout panel=note(parent);
        text(panel,"ΣΤΟΧΟΣ",12,ACCENT,true);
        text(panel,plan.objective(),17,PAPER,true);
        View rule=new View(ui);
        rule.setBackgroundColor(BORDER);
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,dp(1));
        lp.setMargins(0,dp(10),0,dp(10));
        panel.addView(rule,lp);
        text(panel,plan.body(),17,PAPER,false).setLineSpacing(0,1.25f);
    }
    private void awardPreview(LinearLayout parent,Award item) {
        Medal m=item.medal();
        LinearLayout row=add(parent,true,0);
        row.setPadding(dp(11),dp(7),dp(11),dp(7));
        surface(row,0xff201f17,0xff443a22,18);
        medal(row,m,false,75);
        LinearLayout info=box(false);
        info.setPadding(dp(12),0,dp(4),0);
        row.addView(info,new LinearLayout.LayoutParams(0,-2,1));
        text(info,item.earned() ? "ΟΛΑ ΤΑ ΒΡΑΒΕΙΑ" : "ΕΠΟΜΕΝΟ ΒΡΑΒΕΙΟ",11,GOLD,true);
        text(info,m.title,17,PAPER,true);
        String label=item.earned() ? "✓  Το κέρδισες" : item.progress()+" / "+m.target;
        if (item.earned()) text(info,"7 / 7  ·  Πλήρης συλλογή",13,ACCENT,false);
        else {
            LinearLayout line=add(info,true,1);
            LinearLayout bar=box(false);
            line.addView(bar,new LinearLayout.LayoutParams(0,-2,1));
            meter(bar,item.progress(),m.target,GOLD,label);
            TextView amount=text(line,"   "+label,13,GOLD,true);
            amount.getLayoutParams().width=-2;
        }
        TextView end=text(row,"›",22,MUTED,false);
        end.getLayoutParams().width=-2;
        clickable(row,m.title+" · "+label,()->{
            LinearLayout panel=popup();
            medal(panel,m,false,133);
            center(panel,item.earned()?"ΤΟ ΚΕΡΔΙΣΕΣ":"ΣΕ ΕΞΕΛΙΞΗ",13,GOLD);
            center(panel,m.title,23,PAPER);
            center(panel,m.goal,16,MUTED);
            meter(panel,item.progress(),m.target,GOLD,label);
            center(panel,label,15,PAPER);
            show(panel,"Η συλλογή μου",()->ui.schoolLink(Route.AWARDS),"Κλείσιμο");
        });
    }
    private void progress(LinearLayout parent) {
        LinearLayout practice=add(parent,false,12);
        surface(practice,PANEL,BORDER,18);
        practice.setPadding(dp(15),dp(12),dp(15),dp(14));
        text(practice,"Εξάσκηση στο γήπεδο",18,PAPER,true);
        LinearLayout stats=add(practice,false,6);
        text(stats,"Φόρτωση φάσεων…",14,MUTED,false);
        ui.schoolRead(false,SchoolRead.PRACTICE,r->{
            stats.removeAllViews();
            try {
                ReadingGuide guide=new ReadingGuide(r);
                int n=guide.lessons.size(),tried=0,good=0;
                for (ReadingLesson l:guide.lessons) {
                    if (l.lastCorrect!=null) tried++;
                    if (Boolean.TRUE.equals(l.lastCorrect)) good++;
                }
                if (n==0) { text(stats,"Δεν υπάρχουν ακόμη διαθέσιμες φάσεις.",15,MUTED,false); return; }
                String caption=tried+" / "+n+" φάσεις";
                text(stats,caption,20,ACCENT,true);
                meter(stats,tried,n,ACCENT,caption);
                if (tried>0) text(stats,"Τελευταίες επιλογές · "+good+" σωστές σε "+tried+" φάσεις",14,MUTED,false);
                if (guide.tracks.stream().anyMatch(track->track.reviewCount()>0)) {
                    text(stats,"Επανάληψη ανά θέση",17,PAPER,true).setAccessibilityHeading(true);
                    text(stats,"Η ίδια φάση μπορεί να εμφανίζεται σε περισσότερες θέσεις.",13,MUTED,false);
                    positions(stats,guide);
                } else {
                    text(stats,"Δεν έχεις φάσεις για επανάληψη τώρα.",14,MUTED,false);
                    ui.action(stats,"Διάλεξε θέση",()->ui.schoolLink(Route.PRACTICE),false);
                }
            } catch (RuntimeException invalid) { unavailable(stats,"Δεν φορτώθηκαν οι φάσεις.",Route.PROGRESS); }
        });
        LinearLayout title=add(parent,false,19);
        text(title,"Football IQ",22,PAPER,true);
        text(title,"Τελευταίες 30 ημέρες  ·  Έως 100 προσπάθειες",13,MUTED,false);
        LinearLayout statsIQ=add(parent,false,8);
        text(statsIQ,"Φόρτωση προσπαθειών…",14,MUTED,false);
        ui.schoolRead(true,SchoolRead.PASSING,r->{
            statsIQ.removeAllViews();
            List<Sample> samples;
            try { samples=history(fields(r)); }
            catch (RuntimeException invalid) { unavailable(statsIQ,"Το ιστορικό δεν είναι διαθέσιμο.",Route.PROGRESS); return; }
            if (samples.isEmpty()) text(statsIQ,"Δεν υπάρχουν καταγεγραμμένες προσπάθειες σε αυτό το διάστημα.",16,MUTED,false);
            int i=0;
            for (Sample s:samples) {
                LinearLayout tile=add(statsIQ,false,9);
                surface(tile,PANEL,BORDER,17);
                tile.setPadding(dp(15),dp(12),dp(15),dp(14));
                text(tile,"Έκδοση άσκησης "+(++i)+"  ·  Προσπάθειες "+s.runs(),14,MUTED,true);
                text(tile,s.received()+" / "+s.opportunities()+" επιτυχημένες πάσες",18,PAPER,true);
                if (s.decision()==null) text(tile,"Για ποσοστά χρειάζονται 2 προσπάθειες και 5 ευκαιρίες στην ίδια έκδοση.",14,MUTED,false);
                else {
                    percentage(tile,"Απόφαση",s.decision(),ACCENT);
                    percentage(tile,"Εκτέλεση",s.execution(),0xffd5f8ca);
                }
            }
            ui.action(statsIQ,"Ανανέωση",()->ui.schoolLink(Route.PROGRESS),false);
        });
    }
    private void percentage(LinearLayout parent,String name,int value,int tint) {
        String label=name+"   "+value+"%";
        text(parent,label,15,PAPER,true);
        meter(parent,value,100,tint,label);
    }
    private LinearLayout popup() {
        LinearLayout panel=box(false);
        panel.setGravity(Gravity.CENTER_HORIZONTAL);
        panel.setPadding(dp(17),dp(20),dp(17),dp(13));
        surface(panel,0xff141914,0xff534a32,22);
        return panel;
    }
    private void center(LinearLayout panel,String label,int size,int color) {
        TextView t=text(panel,label,size,color,color!=MUTED);
        t.setGravity(Gravity.CENTER);
        t.setPadding(0,dp(6),0,dp(6));
    }
    private void show(LinearLayout panel,String action,Runnable task,String dismiss) {
        ScrollView scroll=new ScrollView(ui);
        scroll.addView(panel,-1,-2);
        if (task!=null) ui.action(panel,action,()->{
            if (!ui.dialogOpen() || !ui.practiceAllowed() || !panel.isAttachedToWindow()) return;
            ui.dismissClubDialog();
            task.run();
        },true);
        ui.action(panel,dismiss,ui::dismissClubDialog,task==null);
        ui.schoolDialog(new AlertDialog.Builder(ui).setView(scroll));
        if (ValueAnimator.areAnimatorsEnabled()) {
            panel.setScaleX(.94f);panel.setScaleY(.94f);
            panel.animate().scaleX(1).scaleY(1).setDuration(240).start();
        }
    }
    private void showWin(PlayerProgress data,List<Award> waiting,Runnable consume,boolean stayOnPage) {
        Award item=waiting.get(0);
        Medal m=item.medal();
        LinearLayout panel=popup();
        center(panel,"✦   ΝΕΟ ΒΡΑΒΕΙΟ   ✦",13,GOLD);
        LinearLayout shine=add(panel,false,0);
        shine.setGravity(Gravity.CENTER_HORIZONTAL);
        shine.setBackground(new GradientDrawable() {
            @Override public void draw(Canvas canvas) {
                float x=getBounds().exactCenterX(), y=getBounds().exactCenterY();
                if (y<=0) return;
                Paint light=new Paint(Paint.ANTI_ALIAS_FLAG);
                light.setShader(new RadialGradient(x,y,y,0x88ffb91e,0x00ffca31,Shader.TileMode.CLAMP));
                canvas.drawCircle(x,y,y,light);
                light.setShader(null);
                for (int i=0;i<24;i++) {
                    double angle=i*Math.PI/12;
                    float a=(float)Math.cos(angle), b=(float)Math.sin(angle), r=(.78f+i%4*.06f)*y;
                    light.setColor(i%4==0 ? ACCENT : GOLD);
                    canvas.drawCircle(x+r*a*1.35f,y+r*b,dp(1+i%2),light);
                }
            }
        });
        medal(shine,m,false,150);
        center(panel,"Συγχαρητήρια!",25,PAPER);
        center(panel,m.title,20,GOLD);
        center(panel,data.earned()+" / 7 βραβεία στη συλλογή σου",15,PAPER);
        if (waiting.size()>1) center(panel,waiting.size()==2 ? "Άλλο 1 νέο βραβείο σε περιμένει." :
                "Έχεις ακόμη "+(waiting.size()-1)+" νέα βραβεία.",15,MUTED);
        show(panel,"Το είδα",()->{
            // A lost response must lead to a new read, never to replaying this write.
            consume.run();
            ui.post(QUEUE+"/acknowledge",object("code",m.code),r->{
                try { data.pending(fields(r),m.code); }
                catch (RuntimeException invalid) { ui.hint("Άνοιξε ξανά τη συλλογή για έλεγχο."); return; }
                if (!stayOnPage) ui.schoolLink(Route.AWARDS);
            });
        },"Αργότερα");
    }
    void completed(String title,String detail,boolean personal) {
        completed(title,detail,personal,false);
    }
    private void completed(String title,String detail,boolean personal,boolean assessment) {
        LinearLayout panel=popup();
        boolean retry=title.startsWith("Δες");
        center(panel,retry?"↺":"✓",43,retry?GOLD:ACCENT);
        center(panel,title,24,PAPER);
        center(panel,detail,16,MUTED);
        show(panel,null,null,assessment ? "Δες το αποτέλεσμα" : personal ? "Πίσω στη διαδρομή" : "Συνέχεια");
        if (!personal) return;
        ui.schoolRead(false,SchoolRead.CELEBRATIONS,q->{
            if (!panel.isAttachedToWindow() || q==null || q.optJSONArray("pending")==null || q.optJSONArray("pending").length()==0) return;
            ui.schoolRead(true,SchoolRead.MEDALS,r->{
                PlayerProgress data=read(r);
                if (data==null || !panel.isAttachedToWindow() || !panel.isShown()) return;
                List<Award> waiting=confirmed(data,q);
                if (waiting!=null && !waiting.isEmpty()) showWin(data,waiting,()->{},true);
            });
        });
    }
}

