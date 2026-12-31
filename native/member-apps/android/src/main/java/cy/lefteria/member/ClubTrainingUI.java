package cy.lefteria.member;

import android.app.AlertDialog;
import android.graphics.*;
import android.os.SystemClock;
import android.text.InputType;
import android.util.TypedValue;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import java.time.*;
import java.time.format.DateTimeFormatter;
import java.util.Locale;
import java.util.function.BiConsumer;
import java.util.function.Consumer;
import static cy.lefteria.member.MemberActivity.*;

/** Academy coaching controls. The session binds all reads and actions to the active calendar event. */
final class ClubTrainingUI {
    private ClubTrainingUI() {}
    private static final DateTimeFormatter EXPIRY=DateTimeFormatter.ofPattern("d MMM · HH:mm",
            Locale.forLanguageTag("el-GR")).withZone(ClubDay.CYPRUS);

    static void show(MemberActivity ui,String title,ClubTraining clock,Runnable back,Runnable refresh,
                     Runnable watch,Consumer<String> command) {
        if (SCHOOL || !"coach".equals(ui.role)) return;
        ui.section("",MemberNavigation.Route.CALENDAR);
        ui.returnTo(back);
        TextView anchor=ui.label(title,15,MUTED,true);
        boolean ready="ready".equals(clock.status),finished="finished".equals(clock.status);
        Consumer<String> change=action->{
            if (!active(ui,anchor) || ui.dialogOpen() || !clock.allows(action)) return;
            if ("running".equals(clock.status) && clock.seconds(SystemClock.elapsedRealtime())>=clock.current().duration()) {
                refresh.run();
                return;
            }
            command.accept(action);
        };
        if (ready || finished) {
            ClubDirectory.heading(ui,ready?"Πλάνο προπόνησης":"Η προπόνηση ολοκληρώθηκε");
            ui.accent(clock.steps.size()+" ενότητες · "+clock.total/60+" λεπτά");
            int n=0;
            for (var step:clock.steps) {
                LinearLayout row=new LinearLayout(ui);
                row.setGravity(Gravity.CENTER_VERTICAL);
                row.setPadding(0,ui.dp(8),0,ui.dp(8));
                row.setScreenReaderFocusable(true);
                TextView index=ui.label(row,String.format(Locale.ROOT,"%02d",++n),23,ACCENT,true);
                index.setLayoutParams(new LinearLayout.LayoutParams(-2,-2));
                index.setPadding(0,0,ui.dp(18),0);
                LinearLayout text=ClubDirectory.column(ui);
                row.addView(text,new LinearLayout.LayoutParams(0,-2,1));
                ui.label(text,step.title(),18,PAPER,true);
                ui.label(text,step.label()+" · "+step.duration()/60+" λεπτά",15,MUTED,false);
                ui.illustration(row);
                View divider=new View(ui);
                divider.setBackgroundColor(0xff333333);
                ui.illustration(divider);
                divider.getLayoutParams().height=ui.dp(1);
            }
            if (clock.allows("start")) ui.primary("Έναρξη προπόνησης",()->
                    confirm(ui,anchor,"Έναρξη προπόνησης;",title+"\n\nΠρώτη ενότητα · "+clock.current().title(),
                            "Έναρξη",()->change.accept("start")));
        } else {
            boolean paused="paused".equals(clock.status),rest="break".equals(clock.status);
            ClubDirectory.heading(ui,clock.current().title());
            if (rest) {
                ui.accent("Διάλειμμα · "+(clock.step+1)+" / "+clock.steps.size());
            } else {
                ui.illustration(new Face(ui,clock,refresh));
            }
            if (clock.next()!=null) {
                LinearLayout panel=ui.card();
                ui.label(panel,"ΣΤΗ ΣΥΝΕΧΕΙΑ",13,ACCENT,true);
                ui.label(panel,clock.next().title(),20,PAPER,true);
                ui.label(panel,clock.next().label()+" · "+clock.next().duration()/60+" λεπτά",15,MUTED,false);
            } else ui.text("Τελευταία ενότητα του πλάνου.");
            boolean last=clock.next()==null;
            String next=rest ? last ? "Ολοκλήρωση προπόνησης" : "Επόμενη ενότητα" :
                    "recovery".equals(clock.current().kind()) ? "Τέλος αποθεραπείας" : "Τέλος άσκησης";
            if (Integer.MAX_VALUE!=clock.version) {
                Button pause=rest?null:ui.button(paused?"Συνέχεια":"Παύση",()->change.accept(paused?"resume":"pause"));
                Button advance=ui.primary(next,()->{
                    if (rest && !last) change.accept("next");
                    else confirm(ui,anchor,next+";",title+"\n\n"+(rest ? "Η προπόνηση θα ολοκληρωθεί." :
                                    "Θα ξεκινήσει διάλειμμα μετά την ενότητα «"+clock.current().title()+"»."),
                            "Επιβεβαίωση",()->change.accept("next"));
                });
                if (pause!=null) ui.group(pause,advance);
                if (!rest && !last) ui.button("Παράλειψη",()->confirm(ui,anchor,"Παράλειψη ενότητας;",
                        "Η ενότητα «"+clock.current().title()+"» θα σταματήσει και θα ξεκινήσει η «"+
                                clock.next().title()+"».","Παράλειψη",()->change.accept("skip")));
                if (!rest || !last) ui.button("Λήξη προπόνησης",()->confirm(ui,anchor,"Λήξη προπόνησης;",
                        "Η προπόνηση «"+title+"» θα ολοκληρωθεί οριστικά.","Οριστική λήξη",()->change.accept("finish")));
            }
        }
        ui.button("Ρολόι προπονητή",watch);
        ui.button("Συγχρονισμός",refresh);
    }

    private static boolean active(MemberActivity ui,View anchor) {
        return !SCHOOL && "coach".equals(ui.role) && anchor.isAttachedToWindow() && anchor.isShown();
    }
    private static void confirm(MemberActivity ui,View anchor,String title,String message,String action,Runnable run) {
        if (ui.dialogOpen() || !active(ui,anchor)) return;
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(title).setMessage(message)
                .setNegativeButton("Ακύρωση",null)
                .setPositiveButton(action,(dialog,index)->{
                    if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !active(ui,anchor)) return;
                    ui.dismissClubDialog();
                    run.run();
                }));
    }

    /** The masked input is detached and cleared before leaving the event. Never include a code in the dialog. */
    static void watch(MemberActivity ui,String title,boolean training,ClubTraining.Watch state,boolean canPair,
                      Runnable back,Runnable refresh,BiConsumer<String,String> command) {
        if (SCHOOL || !"coach".equals(ui.role)) return;
        ui.section("",MemberNavigation.Route.CALENDAR);
        ui.returnTo(back);
        TextView anchor=ui.label(title,15,MUTED,true);
        ClubDirectory.heading(ui,"Ρολόι προπονητή");
        LinearLayout panel=ui.card();
        ui.label(panel,training?"Σύνδεση για την προπόνηση":"Σύνδεση για τον αγώνα",19,PAPER,true);
        TextView status=ui.label(panel,state.paired ? "Συνδεδεμένο έως "+EXPIRY.format(state.expires)+" · Κύπρος" :
                "Δεν υπάρχει ενεργή σύνδεση.",16,ACCENT,true);
        ui.label(panel,training?"Το ρολόι ελέγχει το χρονόμετρο αυτής της προπόνησης." :
                "Το ρολόι εμφανίζει και επιβεβαιώνει τις αλλαγές αυτού του αγώνα.",15,MUTED,false);
        if (canPair) {
            EditText field=new EditText(ui) {
                @Override protected void onDetachedFromWindow() {
                    getText().clear();
                    super.onDetachedFromWindow();
                }
                @Override protected void onWindowVisibilityChanged(int visibility) {
                    super.onWindowVisibilityChanged(visibility);
                    if (visibility!=VISIBLE && getText()!=null) getText().clear();
                }
                @Override public void onWindowFocusChanged(boolean focused) {
                    super.onWindowFocusChanged(focused);
                    if (!focused && !ui.dialogOpen()) getText().clear();
                }
            };
            field.setId(View.generateViewId());
            ui.label("Κωδικός από το ρολόι",16,PAPER,true).setLabelFor(field.getId());
            field.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            field.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
            field.setSaveEnabled(false);
            field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
            if (android.os.Build.VERSION.SDK_INT>=29)
                field.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO);
            field.setSingleLine(true);
            field.setMinHeight(ui.dp(56));
            field.setTextColor(PAPER);
            field.setHintTextColor(MUTED);
            field.setHint("•••• •••• •••• •••• •••• ••••");
            field.setGravity(Gravity.CENTER);
            field.setTypeface(Typeface.MONOSPACE);
            field.setTextSize(15);
            field.setBackgroundColor(0xff202020);
            ui.illustration(field);
            ui.text("Γράψε τις έξι ομάδες των τεσσάρων χαρακτήρων που εμφανίζονται στο ρολόι.");
            String caption=state.paired?"Αντικατάσταση ρολογιού":"Σύνδεση ρολογιού";
            ui.primary(caption,()->{
                if (!active(ui,field) || ui.dialogOpen()) return;
                if (!state.valid(Instant.now())) { refresh.run(); return; }
                try { ClubTraining.Watch.normalize(field.getText().toString()); }
                catch (SecurityException invalid) {
                    field.setError("Χρειάζονται 24 χαρακτήρες από 0 έως 9 ή A έως F.");
                    field.requestFocus();
                    return;
                }
                ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(caption+";").setMessage(title+
                        "\n\nΗ σύνδεση ισχύει έως τέσσερις ώρες και αντικαθιστά τυχόν προηγούμενο ρολόι για αυτή τη δραστηριότητα.")
                        .setNegativeButton("Ακύρωση",(dialog,index)->field.getText().clear())
                        .setOnCancelListener(ignored->field.getText().clear())
                        .setPositiveButton("Σύνδεση",(dialog,index)->{
                            if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !active(ui,field)) return;
                            String code;
                            try { code=ClubTraining.Watch.normalize(field.getText().toString()); }
                            catch (SecurityException invalid) { field.setError("Γράψε ξανά τον κωδικό."); return; }
                            field.getText().clear();
                            ui.dismissClubDialog();
                            if (state.valid(Instant.now())) command.accept("pair",code); else refresh.run();
                        }));
            });
        }
        if (state.paired) {
            ui.button("Αποσύνδεση ρολογιού",()->confirm(ui,anchor,"Αποσύνδεση ρολογιού;",
                    "Το ρολόι θα χάσει την πρόσβαση στη δραστηριότητα «"+title+"».","Αποσύνδεση",()->{
                        if (state.valid(Instant.now())) command.accept("revoke",null); else refresh.run();
                    }));
            Runnable expiry=()->{
                if (active(ui,status)) status.setText("Η σύνδεση έληξε. Ανανέωσε την κατάσταση.");
            };
            status.addOnAttachStateChangeListener(new View.OnAttachStateChangeListener(){
                @Override public void onViewAttachedToWindow(View view) {}
                @Override public void onViewDetachedFromWindow(View view) { view.removeCallbacks(expiry); }
            });
            status.postDelayed(expiry,Math.max(1,Duration.between(Instant.now(),state.expires).toMillis()+1));
        }
        ui.button("Ανανέωση κατάστασης",refresh);
    }

    private static final class Face extends View {
        private final MemberActivity ui;
        private final ClubTraining clock;
        private final Runnable refresh;
        private final Paint brush=new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Runnable timer=this::tick;
        private int remaining;
        private boolean requested;
        Face(MemberActivity ui,ClubTraining clock,Runnable refresh) {
            super(ui);
            this.ui=ui;
            this.clock=clock;
            this.refresh=refresh;
            remaining=clock.current().duration()-clock.elapsed;
            setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_YES);
        }
        @Override protected void onMeasure(int width,int height) {
            int w=MeasureSpec.getSize(width);
            setMeasuredDimension(w,Math.min(w,ui.dp(264)));
        }
        @Override protected void onAttachedToWindow() { super.onAttachedToWindow(); post(timer); }
        @Override protected void onDetachedFromWindow() { removeCallbacks(timer); super.onDetachedFromWindow(); }
        @Override public void onWindowFocusChanged(boolean focus) {
            super.onWindowFocusChanged(focus);
            if (timer==null) return;
            removeCallbacks(timer);
            if (focus) post(timer);
        }
        private String label() {
            return "paused".equals(clock.status) ? "ΠΑΥΣΗ" :
                    clock.current().label().toUpperCase(Locale.forLanguageTag("el-GR"))+" "+(clock.step+1)+" / "+clock.steps.size();
        }
        private void tick() {
            removeCallbacks(timer);
            if (!active(ui,this) || !hasWindowFocus()) return;
            long now=SystemClock.elapsedRealtime();
            remaining=clock.current().duration()-clock.seconds(now);
            setContentDescription(label()+" · Απομένουν "+ClubTraining.time(remaining));
            invalidate();
            if (!"running".equals(clock.status)) return;
            if (remaining==0) {
                if (!requested && !ui.dialogOpen()) { requested=true; refresh.run(); }
            } else postDelayed(timer,1000-(now-clock.sampled)%1000);
        }
        private void text(Canvas canvas,String value,float y,int size,int tint,String font) {
            brush.setStyle(Paint.Style.FILL);
            brush.setTextAlign(Paint.Align.CENTER);
            brush.setColor(tint);
            brush.setTypeface(ui.clubFont(font));
            brush.setTextSize(TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP,size,getResources().getDisplayMetrics()));
            float max=getHeight()*.66f;
            if (brush.measureText(value)>max) brush.setTextSize(brush.getTextSize()*max/brush.measureText(value));
            canvas.drawText(value,getWidth()/2f,y-(brush.ascent()+brush.descent())/2,brush);
        }
        @Override protected void onDraw(Canvas canvas) {
            float x=getWidth()/2f,y=getHeight()/2f,r=y-ui.dp(14);
            if (r<=0) return;
            brush.setStyle(Paint.Style.STROKE);
            brush.setStrokeWidth(ui.dp(11));
            brush.setStrokeCap(Paint.Cap.ROUND);
            brush.setColor(0xff272727);
            canvas.drawCircle(x,y,r,brush);
            brush.setColor(ACCENT);
            canvas.drawArc(x-r,y-r,x+r,y+r,-90,360f*remaining/clock.current().duration(),false,brush);
            text(canvas,label(),y-r*.39f,13,ACCENT,"club_bold");
            text(canvas,ClubTraining.time(remaining),y,56,PAPER,"club_display");
            text(canvas,"Απομένουν",y+r*.4f,15,MUTED,"club_body");
        }
    }
}
