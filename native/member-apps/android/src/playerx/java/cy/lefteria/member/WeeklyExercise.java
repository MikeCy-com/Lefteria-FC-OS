package cy.lefteria.member;

import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipDescription;
import android.content.ClipboardManager;
import android.graphics.Typeface;
import android.os.*;
import android.view.Gravity;
import android.view.View;
import android.view.ViewTreeObserver;
import android.widget.*;
import java.time.Instant;
import java.util.Locale;
import java.util.UUID;
import org.json.JSONObject;
import static cy.lefteria.member.MemberActivity.*;
import static cy.lefteria.member.MemberApi.*;
import cy.lefteria.member.WeeklyAssignment.Position;

/** The shared member request owns the session, foreground recheck and access failures. */
final class WeeklyExercise {
    private static final String TITLE="Άσκηση εβδομάδας";
    private final MemberActivity ui;
    private final String role;

    WeeklyExercise(MemberActivity ui) { this.ui=ui; role=ui.role; }
    void open() { load(null,null); }

    private boolean allowed() {
        return ("player".equals(role) || "fan".equals(role)) && role.equals(ui.role) && ui.practiceAllowed()
                && !ui.isFinishing() && !ui.isDestroyed();
    }

    private void load(Position selected,WeeklyAssignment expected) {
        if (!allowed() || ui.dialogOpen() || !ui.hasWindowFocus()) return;
        // Leave only a read retry on screen while the write is uncertain. An
        // interrupted request can never issue a second code automatically.
        ui.section(TITLE,MemberNavigation.Route.PRACTICE);
        ui.returnTo(ui::home);
        ui.text("Η ανανέωση ελέγχει την άσκηση της σχολής χωρίς να δημιουργήσει κωδικό.");
        Button origin=ui.button("Ανανέωση άσκησης",this::open);
        // Even a brief loss of focus without onStop retires this response.
        class WindowGuard implements ViewTreeObserver.OnWindowFocusChangeListener,View.OnAttachStateChangeListener {
            private boolean retired;
            @Override public void onWindowFocusChanged(boolean focused) { if (!focused) retired=true; }
            @Override public void onViewAttachedToWindow(View view) {}
            @Override public void onViewDetachedFromWindow(View view) {
                retired=true;
                ViewTreeObserver tree=view.getViewTreeObserver();
                if (tree.isAlive()) tree.removeOnWindowFocusChangeListener(this);
                view.removeOnAttachStateChangeListener(this);
            }
        }
        WindowGuard guard=new WindowGuard();
        origin.addOnAttachStateChangeListener(guard);
        origin.getViewTreeObserver().addOnWindowFocusChangeListener(guard);
        ui.post(PX+"reading/assignment",object("position",selected==null ? JSONObject.NULL : selected.id(),
                "version",expected==null ? JSONObject.NULL : expected.version()),response->{
            if (guard.retired || !allowed() || !origin.isAttachedToWindow() || !ui.hasWindowFocus()) return;
            try {
                if (expected==null) present(WeeklyAssignment.preview(fields(response),selected));
                else {
                    WeeklyAssignment.Pass pass=expected.verify(fields(response),Instant.now());
                    present(expected);
                    show(pass);
                }
            } catch (RuntimeException changed) {
                ui.section(TITLE,MemberNavigation.Route.PRACTICE);
                ui.text("Δεν επιβεβαιώθηκε η άσκηση. Ανανέωσε τα στοιχεία πριν συνεχίσεις.");
                ui.primary("Ανανέωση άσκησης",this::open);
                ui.returnTo(ui::home);
            }
        });
    }

    private void present(WeeklyAssignment item) {
        ui.section(TITLE,MemberNavigation.Route.PRACTICE);
        ui.returnTo(ui::home);
        ui.accent("PLAYERX  /  UNITY     ·     "+item.date());
        if (item.position()!=null) {
            Position p=item.position();
            LinearLayout card=ui.card();
            SchoolPanel.playerCard(ui,card,p.art);
            card.setMinimumHeight(ui.dp(145));
            card.setGravity(Gravity.BOTTOM);
            card.setPadding(ui.dp(16),ui.dp(16),ui.dp(16),ui.dp(16));
            String size=item.size()==null ? "" : "   ·   "+item.size()+"v"+item.size();
            ui.label(card,p.label+size,15,ACCENT,true);
            ui.label(card,item.version()==null ? "Χωρίς άσκηση αυτή την εβδομάδα" : item.title(),22,PAPER,true)
                    .setAccessibilityHeading(true);
            if (item.version()!=null) {
                ui.title("Ο στόχος σου");
                ui.text(item.objective());
                ui.primary("Δημιουργία κωδικού",()->load(p,item));
                ui.text("Μία χρήση, έως 5 λεπτά. Ο νέος κωδικός αντικαθιστά τον προηγούμενο.");
            } else ui.text("Η σχολή δεν έχει προγραμματίσει άσκηση για αυτή τη θέση.");
        }
        if (!item.fixed()) {
            ui.title(item.position()==null ? "Διάλεξε θέση" : "Άλλη θέση").setAccessibilityHeading(true);
            Position[] positions=Position.values();
            for (int i=0;i<positions.length;i+=2) ui.group(choice(positions[i],item),choice(positions[i+1],item));
        }
        ui.button("Ανανέωση άσκησης",this::open);
    }

    private Button choice(Position position,WeeklyAssignment item) {
        boolean active=position==item.position();
        Button button=ui.button((active ? "✓ " : "")+position.label,()->load(position,null));
        button.setSelected(active);
        button.setEnabled(!active);
        return button;
    }

    // Only the secure dialog holds the code. MemberActivity dismisses that
    // window on pause, route change, sign-out and destruction.
    private void show(WeeklyAssignment.Pass pass) {
        long left=pass.remaining(Instant.now());
        if (left<=0) { ui.hint("Ο κωδικός έληξε."); return; }
        long deadline=SystemClock.elapsedRealtime()+left;
        LinearLayout panel=new LinearLayout(ui);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(ui.dp(19),ui.dp(20),ui.dp(19),ui.dp(14));
        panel.setBackgroundColor(0xff151916);
        panel.setSaveEnabled(false);
        ui.label(panel,"PLAYERX  /  UNITY",13,ACCENT,true);
        ui.label(panel,"Κωδικός μιας χρήσης",20,PAPER,true).setAccessibilityHeading(true);
        TextView digits=ui.label(panel,pass.grouped(),22,PAPER,true);
        digits.setTextDirection(View.TEXT_DIRECTION_LTR);
        digits.setGravity(Gravity.CENTER);
        digits.setTypeface(Typeface.MONOSPACE,Typeface.BOLD);
        digits.setSaveEnabled(false);
        digits.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        if (Build.VERSION.SDK_INT>=29) digits.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO);
        if (Build.VERSION.SDK_INT>=34) digits.setAccessibilityDataSensitive(View.ACCESSIBILITY_DATA_SENSITIVE_YES);
        TextView timer=ui.label(panel,"",15,ACCENT,true);
        timer.setGravity(Gravity.CENTER);
        Button copy=ui.action(panel,"Αντιγραφή κωδικού",()->{},true);
        ui.label(panel,"Άνοιξε το PlayerX Unity, πάτησε «Άσκηση εβδομάδας» και βάλε τον κωδικό. Μην τον μοιραστείς.",15,MUTED,false);
        ui.action(panel,"Κλείσιμο",ui::dismissClubDialog,false);
        ScrollView scroll=new ScrollView(ui);
        scroll.addView(panel,-1,-2);
        ui.schoolDialog(new AlertDialog.Builder(ui).setView(scroll));
        if (!ui.dialogOpen()) return;
        class Clock implements Runnable,View.OnAttachStateChangeListener {
            private boolean stopped;
            private long remaining() {
                return Math.min(deadline-SystemClock.elapsedRealtime(),pass.remaining(Instant.now()));
            }
            @Override public void run() {
                if (stopped || !panel.isAttachedToWindow() || !ui.dialogOpen()) return;
                long seconds=(remaining()+999)/1000;
                if (!allowed() || seconds<=0) {
                    if (allowed()) ui.hint("Ο κωδικός έληξε. Μπορείς να δημιουργήσεις νέο.");
                    ui.dismissClubDialog();
                    return;
                }
                timer.setText(String.format(Locale.ROOT,"Λήγει σε %d:%02d",seconds/60,seconds%60));
                panel.postDelayed(this,Math.min(1000,Math.max(1,remaining())));
            }
            void copy() {
                if (stopped || !allowed() || !panel.isAttachedToWindow() || !panel.hasWindowFocus() ||
                        !ui.dialogOpen() || remaining()<=0) return;
                boolean done=clipboard(pass.code,remaining());
                copy.setText(done ? "Αντιγράφηκε ✓" : "Δοκίμασε ξανά την αντιγραφή");
                copy.setEnabled(!done);
            }
            @Override public void onViewAttachedToWindow(View item) {}
            @Override public void onViewDetachedFromWindow(View item) {
                stopped=true;
                panel.removeCallbacks(this);
                panel.removeOnAttachStateChangeListener(this);
                digits.setText("");
                copy.setOnClickListener(null);
            }
        }
        Clock clock=new Clock();
        panel.addOnAttachStateChangeListener(clock);
        copy.setOnClickListener(v->clock.copy());
        panel.post(clock);
    }

    private static final String CLIP_ID="cy.lefteria.playerx.weekly";
    private boolean clipboard(String code,long millis) {
        if (millis<=0) return false;
        try {
            ClipboardManager manager=ui.getApplicationContext().getSystemService(ClipboardManager.class);
            ClipData clip=ClipData.newPlainText("PlayerX",code);
            PersistableBundle extras=new PersistableBundle();
            String id=UUID.randomUUID().toString();
            extras.putString(CLIP_ID,id);
            extras.putBoolean(ClipDescription.EXTRA_IS_SENSITIVE,true);
            clip.getDescription().setExtras(extras);
            manager.setPrimaryClip(clip);
            // Android restricts background clipboard access. Only remove our own
            // unchanged clip when permitted. The timer never holds the code.
            new Handler(Looper.getMainLooper()).postDelayed(()->expire(manager,id),millis);
            return true;
        } catch (RuntimeException unavailable) { return false; }
    }

    private static void expire(ClipboardManager manager,String id) {
        try {
            ClipDescription saved=manager.getPrimaryClipDescription();
            if (saved!=null && saved.getExtras()!=null && id.equals(saved.getExtras().getString(CLIP_ID)))
                manager.clearPrimaryClip();
        } catch (RuntimeException unavailable) { /* The server still enforces expiry. */ }
    }
}
