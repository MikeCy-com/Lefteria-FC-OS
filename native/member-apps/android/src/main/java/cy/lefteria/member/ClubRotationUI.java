package cy.lefteria.member;

import android.app.AlertDialog;
import android.graphics.*;
import android.os.SystemClock;
import android.view.*;
import android.widget.*;
import java.time.*;
import java.util.function.Consumer;
import static cy.lefteria.member.MemberActivity.*;

/** One foreground tick updates only the time and the next server-provided change. */
final class ClubRotationUI {
    private static final ZoneId CYPRUS=ZoneId.of("Asia/Nicosia");
    private ClubRotationUI() {}

    static void show(MemberActivity ui,String title,ClubRotation clock,ClubLineup data,
                     Runnable back,Runnable refresh,Consumer<String> command) {
        ui.section("",MemberNavigation.Route.CALENDAR);
        ui.returnTo(back);
        ui.text(title);
        if ("ready".equals(clock.status)) {
            ClubDirectory.heading(ui,"Πριν από τη σέντρα");
            var ids=clock.periods.get(0).field();
            if (data!=null) ClubLineupUI.rotationPitch(ui,data,ids);
            else ui.title(clock.names(ids));
            ui.accent(clock.sheet.format+" × "+clock.sheet.format+" · "+clock.sheet.duration+" λεπτά · "+
                    clock.players.size()+" παρόντες");
            if (clock.allows("start",0,LocalDate.now(CYPRUS)))
                ui.primary("Έναρξη στη σέντρα",()->command.accept("start"));
            else ui.text("Η έναρξη είναι διαθέσιμη την ημέρα του αγώνα στην Κύπρο.");
        } else if ("finished".equals(clock.status)) {
            ClubDirectory.heading(ui,"Ο αγώνας έληξε");
        } else {
            ClubDirectory.heading(ui,"Χρονόμετρο αλλαγών");
            Face face=new Face(ui,clock);
            ui.illustration(face);
            LinearLayout next=ClubDirectory.column(ui);
            ui.illustration(next);
            var change=clock.next();
            TextView label=ui.label(next,"",19,ACCENT,true);
            if (change!=null) {
                changes(ui,next,clock,change.in(),true);
                changes(ui,next,clock,change.out(),false);
            }
            Button confirm=ui.primary("Έγινε η αλλαγή",()->command.accept("confirm"));
            TextView field=ui.label("Στο γήπεδο · "+clock.names(clock.periods.get(clock.step).field()),15,MUTED,false);
            boolean paused=clock.status.equals("paused");
            String action=paused?"resume":"pause";
            Button pause=ui.button(paused?"Συνέχεια":"Παύση",()->command.accept(action));
            Button finish=ui.button("Λήξη αγώνα",()->{
                if (ui.dialogOpen()) return;
                ui.showClubDialog(new AlertDialog.Builder(ui).setTitle("Λήξη αγώνα;")
                    .setMessage("Ο αγώνας «"+title+"» θα σημειωθεί ως ολοκληρωμένος. Ανοίγει το ιδιωτικό παράθυρο αναφορών για 48 ώρες. Δεν γίνεται δημόσια ανάρτηση.")
                    .setNegativeButton("Ακύρωση",null)
                    .setPositiveButton("Οριστική λήξη",(dialog,index)->{
                        if (ui.dialogOpen() && ((AlertDialog)dialog).isShowing() && face.isAttachedToWindow() && face.isShown()) {
                            ui.dismissClubDialog();
                            command.accept("finish");
                        }
                    }));
            });
            ui.group(pause,finish);
            face.update=()->{
                int at=face.seconds;
                LocalDate today=LocalDate.now(CYPRUS);
                boolean due=clock.allows("confirm",at,today);
                if (change!=null) {
                    String heading=(due?"Ώρα για αλλαγή":"Επόμενη αλλαγή")+" · "+ClubRotation.time(change.start());
                    if (!heading.contentEquals(label.getText())) label.setText(heading);
                }
                next.setVisibility(change!=null && at<clock.duration ? View.VISIBLE:View.GONE);
                field.setVisibility(at<clock.duration ? View.VISIBLE:View.GONE);
                confirm.setVisibility(due?View.VISIBLE:View.GONE);
                pause.setVisibility(clock.allows(action,at,today)?View.VISIBLE:View.GONE);
            };
            face.tick();
        }
        ui.button("Συγχρονισμός",refresh);
    }

    private static void changes(MemberActivity ui,LinearLayout parent,ClubRotation clock,
                                java.util.List<String> ids,boolean entering) {
        LinearLayout row=new LinearLayout(ui);
        row.setGravity(Gravity.CENTER_VERTICAL);
        parent.addView(row,-1,-2);
        ui.label(row,entering?"↗  ":"↙  ",19,ACCENT,true).setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        LinearLayout lines=ClubDirectory.column(ui);
        row.addView(lines,new LinearLayout.LayoutParams(0,-2,1));
        ui.label(lines,clock.names(ids),17,PAPER,true);
        ui.label(lines,entering?"Μπαίνουν":"Βγαίνουν",14,MUTED,false);
        lines.setScreenReaderFocusable(true);
        if (ids.size()<=2 && ui.getResources().getConfiguration().fontScale<1.4f) {
            for (String id:ids) {
                ImageView shirt=new ImageView(ui);
                shirt.setImageDrawable(ClubLineupUI.shirt(ui,clock.players.get(id).number,entering,36));
                shirt.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
                row.addView(shirt,ui.dp(36),ui.dp(36));
            }
        }
    }

    private static final class Face extends View {
        final ClubRotation clock;
        final MemberActivity ui;
        private final Paint brush=new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Runnable timer=this::tick;
        private int seconds;
        private Runnable update;

        Face(MemberActivity ui,ClubRotation clock) {
            super(ui);
            this.ui=ui;
            this.clock=clock;
            setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_YES);
        }
        @Override protected void onMeasure(int width,int height) {
            int w=MeasureSpec.getSize(width);
            setMeasuredDimension(w,Math.min(w,ui.dp(266)));
        }
        @Override protected void onAttachedToWindow() { super.onAttachedToWindow(); tick(); }
        @Override protected void onDetachedFromWindow() { removeCallbacks(timer); super.onDetachedFromWindow(); }
        @Override protected void onWindowVisibilityChanged(int visibility) {
            super.onWindowVisibilityChanged(visibility);
            if (clock==null) return;
            if (visibility==VISIBLE) tick(); else removeCallbacks(timer);
        }
        private String state() {
            return seconds>=clock.duration?"Ο ΧΡΟΝΟΣ ΕΛΗΞΕ":"paused".equals(clock.status)?"ΠΑΥΣΗ":"ΣΕ ΕΞΕΛΙΞΗ";
        }
        void tick() {
            removeCallbacks(timer);
            if (update==null) return;
            long time=SystemClock.elapsedRealtime();
            seconds=clock.seconds(time);
            setContentDescription(state()+" · "+ClubRotation.time(seconds)+" · Απομένουν "+ClubRotation.time(clock.duration-seconds));
            update.run();
            invalidate();
            if (isAttachedToWindow() && getWindowVisibility()==VISIBLE && seconds<clock.duration && "running".equals(clock.status))
                postDelayed(timer,1000-(time-clock.sampled)%1000);
        }
        private void line(Canvas canvas,String value,float y,int color,int size,String font) {
            brush.setColor(color);
            brush.setStyle(Paint.Style.FILL);
            brush.setTextAlign(Paint.Align.CENTER);
            brush.setTypeface(ui.clubFont(font));
            brush.setTextSize(size*getResources().getDisplayMetrics().scaledDensity);
            float max=getHeight()*.65f;
            if (brush.measureText(value)>max) brush.setTextSize(brush.getTextSize()*max/brush.measureText(value));
            canvas.drawText(value,getWidth()/2f,y-(brush.ascent()+brush.descent())/2,brush);
        }
        @Override protected void onDraw(Canvas canvas) {
            float x=getWidth()/2f,y=getHeight()/2f,r=y-ui.dp(15);
            if (r<=0) return;
            brush.setStyle(Paint.Style.STROKE);
            brush.setStrokeWidth(ui.dp(11)); brush.setStrokeCap(Paint.Cap.ROUND);
            brush.setColor(0xff262626); canvas.drawCircle(x,y,r,brush);
            brush.setColor(ACCENT);
            if (seconds>0) canvas.drawArc(x-r,y-r,x+r,y+r,-90,360f*seconds/clock.duration,false,brush);
            canvas.save();
            brush.setStrokeWidth(ui.dp(1));
            for (int i=0;i<60;i++) {
                brush.setColor(i%5==0?0xff737373:0xff343434);
                canvas.drawLine(x,y-r+ui.dp(12),x,y-r+ui.dp(i%5==0?19:16),brush);
                canvas.rotate(6,x,y);
            }
            canvas.restore();
            line(canvas,state(),y-r*.39f,ACCENT,13,"club_bold");
            line(canvas,ClubRotation.time(seconds),y,PAPER,57,"club_display");
            line(canvas,"Απομένουν "+ClubRotation.time(clock.duration-seconds),y+r*.4f,MUTED,15,"club_body");
        }
    }
}
