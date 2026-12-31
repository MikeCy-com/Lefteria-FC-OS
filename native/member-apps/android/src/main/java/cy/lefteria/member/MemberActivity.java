package cy.lefteria.member;

import android.app.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.content.pm.verify.domain.DomainVerificationManager;
import android.content.pm.verify.domain.DomainVerificationUserState;
import android.graphics.*;
import android.net.Uri;
import android.os.*;
import android.text.InputType;
import android.view.*;
import android.widget.*;
import org.json.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Consumer;
import java.util.function.Supplier;
import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import cy.lefteria.member.ClubDay.Filter;
import java.time.YearMonth;
import java.time.ZoneId;
import static cy.lefteria.member.MemberApi.*;
import cy.lefteria.member.MemberNavigation.Route;
import cy.lefteria.member.MemberNavigation.Child;
import cy.lefteria.member.MemberNavigation.PlayerOption;
import cy.lefteria.member.MemberNavigation.Roster;
import cy.lefteria.member.MemberNavigation.Practice;
import cy.lefteria.member.MemberNavigation.PracticeTarget;

/** The two packages never import credentials from one another. */
public final class MemberActivity extends Activity {
    interface IntroHost { void dismissIntro(); }
    static final boolean SCHOOL = BuildConfig.PLAYER_X;
    static final int ACCENT = SCHOOL ? 0xff3ffc10 : 0xfff6bb38;
    static final int INK = SCHOOL ? 0xff000000 : 0xff080808, PAPER = 0xffffffff, MUTED = 0xffbdbdbd;
    private static final String[] CLUB_ROLES = {"player", "parent", "coach", "management"};
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private LinearLayout stack;
    private MemberChrome chrome;
    private Route section;
    private boolean subscriptionActive;
    private Child familyChoice;
    // The active fees read can differ from the last confirmed choice after an offline switch.
    private String financeChild;
    private Practice lastPractice;
    private void forgetChoices() {
        familyChoice=null;
        lastPractice=null;
    }
    private String calendarChild() {
        return "parent".equals(role) && familyChoice!=null ? familyChoice.id() : null;
    }
    Practice lastPractice() { return practiceAllowed() ? lastPractice : null; }
    void rememberPractice(Practice choice) { if (practiceAllowed()) lastPractice=choice; }
    private ScrollView scroll;
    private TextView message;
    private AlertDialog clubDialog;
    private Runnable removeClubBack;
    private boolean foreground, clubSubpage;
    private Runnable dismissSchoolReview;
    private SessionVault vault;
    private String bearer, name = "";
    String role = "";
    private JSONArray available = new JSONArray();
    private ClubAgenda.Workspace management;
    private List<String> organizationOptions = Collections.emptyList();
    private String organizationFilter;
    private Runnable returnToParent;
    private Runnable calendarAttendance, openMonth;
    private NoticeList noticeList;
    private String identity = "";
    private String schoolCode = "";
    private int revision;
    private boolean busy, recheck, quiz;
    private Handoff pending;
    private String[] consent;
    private String deferredLink;
    private long consentAt;
    private final Learning learning = new Learning(this);
    private final ClientActions client = new ClientActions(this);
    int dp(int px) { return Math.round(px * getResources().getDisplayMetrics().density); }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        scroll = new ScrollView(this);
        scroll.setBackgroundColor(INK);
        chrome = new MemberChrome(this,scroll);
        chrome.root.setOnApplyWindowInsetsListener((view, insets) -> {
            boolean keyboard=Build.VERSION.SDK_INT>=30 ? insets.isVisible(WindowInsets.Type.ime())
                    : insets.getSystemWindowInsetBottom()>dp(128);
            chrome.keyboard(keyboard);
            view.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(),
                    insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            return insets;
        });
        stack = new LinearLayout(this);
        stack.setOrientation(LinearLayout.VERTICAL);
        if (!SCHOOL) {
            stack.setClipToPadding(false);
            stack.setClipChildren(false);
        }
        stack.setGravity(Gravity.CENTER_HORIZONTAL);
        scroll.addOnLayoutChangeListener((v,l,t,r,b,oldL,oldT,oldR,oldB) -> {
            int gutter = Math.max(dp(20), (r - l - dp(620))/2);
            stack.setPadding(gutter, dp(18), gutter, dp(28));
        });
        scroll.addView(stack);
        setContentView(chrome.root);
        vault = new SessionVault(this);
        try { bearer = vault.restore(); } catch (Exception e) { vault.clear(); }
        String link = getIntent().getDataString();
        setIntent(new Intent());
        if (link != null) handleLink(link);
        else if (bearer == null) login(false);
        else refresh();
    }
    @Override protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        if (SCHOOL && getApplication() instanceof IntroHost host) host.dismissIntro();
        if (intent.getData() == null) return;
        if (busy) deferredLink = intent.getDataString(); else handleLink(intent.getDataString());
    }
    @Override protected void onResume() {
        super.onResume();
        client.foreground(true);
        if (choice!=null) safe(this::returnedFromPicker);
        foreground = true;
        bindClubBack();
    }
    @Override protected void onPause() {
        dismissClubDialog();
        foreground = false;
        if (dismissSchoolReview!=null) dismissSchoolReview.run();
        unbindClubBack();
        ++exportVersion;
        client.foreground(false);
        super.onPause();
    }
    @Override protected void onStop() {
        super.onStop();
        // Keep answers only in foreground. Recheck the actor after returning.
        if (bearer != null && !isChangingConfigurations()) {
            forgetChoices();
            recheck = true;
            chrome.root.setVisibility(View.INVISIBLE);
            if (!SCHOOL || quiz) page("Έλεγχος σύνδεσης");
        }
    }
    @Override protected void onStart() {
        super.onStart();
        if (recheck && choice==null) {
            if (!busy) { recheck = false; refresh(); }
            else page("Έλεγχος σύνδεσης");
        }
        chrome.root.setVisibility(View.VISIBLE);
    }
    @Override protected void onDestroy() {
        dismissClubDialog();
        foreground = false;
        unbindClubBack();
        client.detach();
        ++revision;
        ++exportVersion;
        cancelExpiry();
        summaryWorker.shutdownNow();
        worker.shutdownNow();
        super.onDestroy();
    }
    // Both apps use the platform dispatcher from API 33, with the older Activity fallback.
    @android.annotation.SuppressLint("GestureBackNavigation")
    @Override public void onBackPressed() {
        if (Build.VERSION.SDK_INT >= 33 || !navigateBack()) super.onBackPressed();
    }
    private boolean navigateBack() {
        if (busy || recheck || choice!=null) return true;
        if (quiz) { confirmDiscard(); return true; }
        if (dismissSchoolReview!=null) { dismissSchoolReview.run(); return true; }
        if (returnToParent != null) { safe(returnToParent); return true; }
        if (bearer == null || identity.isEmpty() || !clubSubpage || onHome) return false;
        consent = null;
        home();
        return true;
    }
    private void unbindClubBack() {
        if (removeClubBack != null) {
            removeClubBack.run();
            removeClubBack = null;
        }
    }
    private boolean handlesClubBack() {
        if (!foreground || onHome || recheck) return false;
        if (bearer==null) return returnToParent!=null;
        return clubSubpage && (SCHOOL || clubRole(role)) && !identity.isEmpty();
    }
    private void bindClubBack() {
        unbindClubBack();
        if (Build.VERSION.SDK_INT >= 33 && handlesClubBack()) {
            TextView origin = message;
            removeClubBack = ClubBackApi33.register(this, () -> {
                if (message == origin && handlesClubBack()) navigateBack();
            });
        }
    }
    private static final class ClubBackApi33 {
        static Runnable register(Activity activity, Runnable navigate) {
            if (Build.VERSION.SDK_INT < 33) return null;
            android.window.OnBackInvokedDispatcher dispatcher = activity.getOnBackInvokedDispatcher();
            android.window.OnBackInvokedCallback callback = navigate::run;
            dispatcher.registerOnBackInvokedCallback(
                    android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, callback);
            return () -> dispatcher.unregisterOnBackInvokedCallback(callback);
        }
    }
    private void confirmDiscard() {
        TextView origin=message;
        showClubDialog(new AlertDialog.Builder(this).setTitle("Θέλεις να φύγεις από το κουίζ;")
            .setMessage("Οι απαντήσεις που δεν υπέβαλες θα χαθούν.")
            .setNegativeButton("Συνέχεια", null).setPositiveButton("Έξοδος", (d, n) -> {
                if (clubDialog==d && message==origin && foreground && !recheck && !busy && quiz) {
                    quiz=false;
                    navigateBack();
                }
            }));
    }
    // Dialogs own a separate window. Clear it before hiding or replacing the private page.
    void dismissClubDialog() {
        AlertDialog current = clubDialog;
        clubDialog = null;
        if (current != null) current.dismiss();
    }
    AlertDialog showClubDialog(AlertDialog.Builder builder) {
        if (!foreground || busy || recheck || bearer == null || isFinishing() || isDestroyed()) return null;
        dismissClubDialog();
        AlertDialog dialog = builder.create();
        Window window = dialog.getWindow();
        if (window == null) return null;
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.setOnDismissListener(closed -> {
            if (clubDialog == closed) clubDialog = null;
        });
        clubDialog = dialog;
        dialog.show();
        return dialog;
    }
    boolean dialogOpen() { return clubDialog!=null; }
    void schoolDialog(AlertDialog.Builder builder) {
        if (!SCHOOL) return;
        showClubDialog(builder);
        if (clubDialog!=null && clubDialog.getWindow()!=null)
            clubDialog.getWindow().setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(android.graphics.Color.TRANSPARENT));
    }
    private boolean onHome;
    void page(String title) { page(title,true); }
    private void page(String title,boolean subpage) { page(title,subpage,null); }
    void section(String title,Route route) { page(title,route!=Route.HOME,route); }
    private void page(String title, boolean subpage,Route route) {
        dismissClubDialog();
        dismissSchoolReview=null;
        client.detach();
        cancelExpiry();
        if (summaryWork!=null) { summaryWork.cancel(true); summaryWork=null; }
        if (badgeWork!=null) { badgeWork.cancel(true); badgeWork=null; }
        returnToParent = null;
        calendarAttendance = null;
        openMonth = null;
        noticeList = null;
        quiz = false;
        onHome = route==Route.HOME;
        section = route;
        financeChild = null;
        chrome.clear();
        stack.removeAllViews();
        scroll.scrollTo(0,0);
        if (bearer!=null && !identity.isEmpty() && (subpage || onHome) && consent==null && !recheck) {
            String caption=SCHOOL ? ("fan".equals(role) ? "Συνδρομή" : "Σχολή ποδοσφαίρου") : roleLabel(role);
            chrome.show(caption,navigation(),route,this::directory,() -> safe(this::navigateBack),this::go);
        } else if (SCHOOL) {
            ImageView wordmark = new ImageView(this);
            wordmark.setImageResource(R.drawable.member_header);
            wordmark.setContentDescription("PlayerX");
            wordmark.setScaleType(ImageView.ScaleType.FIT_CENTER);
            stack.addView(wordmark, -1, dp(bearer == null ? 144 : 84));
        } else clubSignature();
        if (!title.isEmpty()) {
            TextView heading=label(title,26,PAPER,true);
            heading.setAccessibilityHeading(true);
            if (onHome) heading.setPadding(0,0,0,dp(8));
        }
        message = label("", 16, ACCENT, false);
        message.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        message.setVisibility(View.GONE);
        clubSubpage = subpage;
        bindClubBack();
    }
    private void clubSignature() {
        LinearLayout row = new LinearLayout(this);
        row.setGravity(SCHOOL ? Gravity.CENTER : Gravity.CENTER_VERTICAL);
        if (SCHOOL) row.setPadding(0,dp(22),0,0);
        ImageView crest = new ImageView(this);
        crest.setImageResource(R.drawable.crest);
        row.addView(crest,dp(SCHOOL ? 34 : 42),dp(SCHOOL ? 38 : 52));
        TextView brand = new TextView(this);
        brand.setText(SCHOOL ? "ΛΕΥΤΕΡΙΑ FC ACADEMY" : "ΛΕΥΤΕΡΙΑ FC OS");
        brand.setTextColor(SCHOOL ? MUTED : ACCENT);
        brand.setTypeface(Typeface.DEFAULT_BOLD);
        brand.setPadding(dp(12),0,0,0);
        brand.setTextSize(SCHOOL ? 14 : 20);
        row.addView(brand);
        stack.addView(row, -1, -2);
    }
    void illustration(View view) { stack.addView(view,-1,-2); }
    void markQuiz() { quiz = true; }
    boolean quizActive(View panel) {
        return SCHOOL && panel.isAttachedToWindow() && panel.isShown() && foreground && !busy &&
                !recheck && deferredLink==null && clubDialog==null && bearer!=null && !identity.isEmpty() &&
                ("player".equals(role) || "fan".equals(role) && subscriptionActive);
    }
    void hint(String value) {
        message.setText(value);
        message.setVisibility(value.isEmpty() ? View.GONE : View.VISIBLE);
        if (!value.isEmpty() && !(noticeList!=null && busy)) scroll.smoothScrollTo(0,0);
    }
    TextView label(String value, int size, int color, boolean bold) {
        return label(stack,value,size,color,bold);
    }
    TextView label(LinearLayout parent,String value,int size,int color,boolean bold) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextSize(size);
        text.setTextColor(color);
        if (bold || !SCHOOL) text.setTypeface(clubFont(bold ? size>=23 ? "club_display" : "club_bold" : "club_body"));
        text.setPadding(0, dp(parent==stack ? (bold ? 18 : 8) : 5), 0, dp(parent==stack ? 8 : 5));
        text.setLineSpacing(dp(2),1);
        parent.addView(text,-1,-2);
        return text;
    }
    TextView title(String value) { return label(value,19,PAPER,true); }
    void focusQuiz(TextView heading) {
        heading.setAccessibilityHeading(true);
        heading.post(()-> {
            if (!quizActive(heading)) return;
            scroll.scrollTo(0,0);
            heading.performAccessibilityAction(android.view.accessibility.AccessibilityNodeInfo.ACTION_ACCESSIBILITY_FOCUS,null);
        });
    }
    void text(String value) { label(value,16,MUTED,false); }
    void showSchoolCode() {
        if (SCHOOL && !schoolCode.isEmpty()) text("Κωδικός μαθητή · " + schoolCode);
    }
    void accent(String value) { label(value,16,ACCENT,true); }
    EditText input(String prompt, int type) {
        TextView label = label(prompt,15,MUTED,false);
        EditText field = new EditText(this);
        field.setInputType(type);
        field.setId(View.generateViewId());
        chrome.style(field);
        field.setMinHeight(dp(52));
        field.setSaveEnabled(false);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        label.setLabelFor(field.getId());
        stack.addView(field,-1,-2);
        return field;
    }
    Button button(String text, Runnable click) { return action(text,click,false); }
    Button primary(String text, Runnable click) { return action(text,click,true); }
    private Button action(String text, Runnable click, boolean primary) {
        return action(stack,text,click,primary);
    }
    void styleChoice(Button button,boolean primary) {
        button.setTextColor(primary ? INK : PAPER);
        chrome.style(button,primary);
    }
    Button action(LinearLayout parent,String text,Runnable click,boolean primary) {
        Button b = new Button(this);
        b.setText(text); b.setTextSize(16); b.setAllCaps(false);
        styleChoice(b,primary);
        b.setMinHeight(dp(52));
        b.setPadding(dp(14),dp(10),dp(14),dp(10));
        b.setOnClickListener(v -> { if (!busy && !recheck && foreground && v.isAttachedToWindow() && v.isShown()) safe(click); });
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1,-2);
        params.topMargin = dp(10);
        parent.addView(b,params);
        return b;
    }
    LinearLayout card() { return chrome.card(stack); }
    LinearLayout feature(String heading,String title) { return chrome.feature(stack,heading,title); }
    void group(Button... choices) { group(stack,choices); }
    boolean practiceAllowed() {
        return SCHOOL && bearer!=null && !recheck && !identity.isEmpty() && navigation().allowed.contains(Route.PRACTICE);
    }
    void progress(int tried,int total,String description) {
        progress(stack,tried,total,description);
    }
    void progress(LinearLayout parent,int tried,int total,String description) {
        ProgressBar bar=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);
        bar.setIndeterminate(false);
        bar.setProgressTintList(android.content.res.ColorStateList.valueOf(ACCENT));
        bar.setProgressBackgroundTintList(android.content.res.ColorStateList.valueOf(0xff343434));
        bar.setMax(total);
        bar.setProgress(tried);
        bar.setContentDescription(description);
        parent.addView(bar,-1,dp(14));
    }

    /** Keep full labels and minimum tap targets, even on narrow displays with large fonts. */
    void group(LinearLayout parent,Button... choices) {
        LinearLayout row=new LinearLayout(this) {
            @Override protected void onMeasure(int widthSpec,int heightSpec) {
                int width=MeasureSpec.getSize(widthSpec), longest=0, visible=0;
                for (Button choice:choices) {
                    if (choice.getVisibility()==GONE) continue;
                    visible++;
                    longest=Math.max(longest,(int)Math.ceil(choice.getPaint().measureText(choice.getText().toString())));
                }
                boolean compact=width>=visible*Math.max(dp(48),longest+dp(22));
                setOrientation(compact ? HORIZONTAL : VERTICAL);
                int index=0;
                for (Button choice:choices) {
                    if (choice.getVisibility()==GONE) continue;
                    LayoutParams params=(LayoutParams)choice.getLayoutParams();
                    params.width=compact ? 0 : -1;
                    params.weight=compact ? 1 : 0;
                    params.setMarginStart(compact && index>0 ? dp(6) : 0);
                    params.resolveLayoutDirection(getLayoutDirection());
                    params.topMargin=!compact && index>0 ? dp(6) : 0;
                    index++;
                }
                super.onMeasure(widthSpec,heightSpec);
            }
        };
        for (Button choice:choices) {
            parent.removeView(choice);
            choice.setPadding(dp(7),dp(10),dp(7),dp(10));
            row.addView(choice,new LinearLayout.LayoutParams(-1,-2));
        }
        LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
        params.topMargin=dp(10);
        parent.addView(row,params);
    }
    void choices(JSONArray options, Consumer<Integer> selected) {
        RadioGroup group = new RadioGroup(this);
        for (int i=0; i<options.length(); i++) {
            RadioButton radio = new RadioButton(this);
            radio.setId(View.generateViewId());
            radio.setText(options.optString(i)); radio.setTextColor(PAPER);
            radio.setTextSize(16); radio.setMinHeight(dp(52)); radio.setSaveEnabled(false);
            radio.setPaddingRelative(dp(8),dp(10),dp(12),dp(10));
            chrome.answerStyle(radio,false);
            radio.setOnCheckedChangeListener((control,checked)->chrome.answerStyle(control,checked));
            int index = i;
            radio.setOnClickListener(v -> { if (!busy && !recheck && v.isAttachedToWindow()) selected.accept(index); });
            RadioGroup.LayoutParams params=new RadioGroup.LayoutParams(-1,-2);
            params.topMargin=dp(6);
            group.addView(radio,params);
        }
        stack.addView(group,-1,-2);
    }
    private void safe(Runnable run) {
        try { run.run(); }
        catch (RuntimeException e) {
            page("Δεν μπορέσαμε να συνεχίσουμε");
            button("Δοκιμή ξανά", () -> { if (bearer == null) login(false); else refresh(); });
        }
    }
    void get(String path, Consumer<JSONObject> show) { send("GET",path,null,show); }
    void post(String path, JSONObject data, Consumer<JSONObject> show) { send("POST",path,data,show); }
    private void send(String method, String path, JSONObject data, Consumer<JSONObject> show) {
        if (busy) return;
        busy = true;
        hint("Παρακαλώ περίμενε…");
        String token = bearer;
        int at = ++revision;
        worker.execute(() -> {
            JSONObject response = null;
            int status = 0;
            boolean needsLogin=false;
            try { response = MemberApi.send(method,path,data,token); }
            catch (ChannelSignIn e) { needsLogin=true; }
            catch (Failure e) { status = e.status; }
            catch (Exception ignored) { /* Generic error, never log member data or codes. */ }
            JSONObject result = response;
            boolean channelLogin=needsLogin;
            int error = status;
            runOnUiThread(() -> {
                if (revision != at) return;
                busy = false;
                hint("");
                if (error == 401 && token != null) { clear(); hint("Η σύνδεση έληξε."); return; }
                if (channelLogin) {
                    if (section==Route.MESSAGES && !recheck && Objects.equals(token,bearer))
                        hint("Συνδέσου ξανά για αυτή τη συνομιλία. Μπορείς να επιστρέψεις στις ομάδες σου.");
                } else if (result==null && !SCHOOL && token!=null && !recheck && Objects.equals(token,bearer) &&
                        ((path.startsWith("/api/mobile/calendar/") && (path.endsWith("/training-clock") ||
                                path.endsWith("/training-watch") || path.endsWith("/rotation-watch") ||
                                path.endsWith("/matchday") || path.endsWith("/matchday/open"))) ||
                                path.startsWith("/api/mobile/profile/matchday-awards"))) {
                    hint(error==409 ? "Τα στοιχεία άλλαξαν. Ανανέωσε πριν συνεχίσεις." :
                            (error==403 || error==400 || error==404) && path.endsWith("/training-clock") ?
                                    "Δεν υπάρχει διαθέσιμο δημοσιευμένο πλάνο για τη σημερινή προπόνηση." :
                            error==403 ? "Η ενέργεια δεν είναι διαθέσιμη για τον ρόλο σου." :
                            "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τα στοιχεία.");
                } else if (error==403 && "GET".equals(method) && path.startsWith("/api/mobile/calendar/match/")
                        && path.endsWith("/matchday/staff") && !recheck && Objects.equals(token,bearer)) {
                    // A completed match can lack final attendance. Do not retry or fall back to another role.
                    hint("Η αναφορά δεν είναι διαθέσιμη για αυτόν τον αγώνα ή τον ρόλο σου.");
                } else if (result==null && error!=403 && "POST".equals(method) && section==Route.OVERSIGHT
                        && path.startsWith("/api/mobile/calendar/match/") && path.endsWith("/matchday/staff")
                        && !recheck && Objects.equals(token,bearer)) {
                    hint(error==409 ? "Τα στοιχεία άλλαξαν. Ανανέωσε τις αναφορές και έλεγξε ξανά το σκορ." :
                            "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τις αναφορές.");
                } else if (result==null && token!=null && !recheck && Objects.equals(token,bearer)
                        && path.startsWith("/api/mobile/calendar/match/") &&
                        (path.endsWith("/workspace") || path.endsWith("/rotation-clock"))) {
                    hint(switch(error) {
                        case 403 -> "Η ενέργεια δεν είναι διαθέσιμη για τον αγώνα ή τον ρόλο σου.";
                        case 409 -> "Ο αγώνας άλλαξε. Ανανέωσε τα στοιχεία πριν συνεχίσεις.";
                        case 400 -> "Έλεγξε τα στοιχεία του αγώνα και ανανέωσε.";
                        default -> "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τον αγώνα.";
                    });
                } else if (result != null) safe(() -> show.accept(result));
                else {
                    if (token != null && (error == 403 || error == 409)) {
                        forgetChoices();
                        subscriptionActive=false;
                        page("Έλεγχος πρόσβασης",false);
                        if (!path.endsWith("/me") && !path.endsWith("/logout")) {
                            button("Επανέλεγχος λογαριασμού",this::refresh);
                            button("Αποσύνδεση",this::logout);
                        }
                    }
                    hint(switch (error) {
                        case 400,401,422 -> "Έλεγξε τα στοιχεία σου ή ζήτησε νέο κωδικό.";
                        case 403 -> "Δεν έχεις πρόσβαση σε αυτή την επιλογή.";
                        case 409 -> "Τα δεδομένα άλλαξαν. Ανανέωσε τη σελίδα.";
                        case 429 -> "Περίμενε λίγο πριν δοκιμάσεις ξανά.";
                        default -> "Η υπηρεσία δεν απάντησε. Έλεγξε τη σύνδεσή σου.";
                    });
                    if (path.equals("/api/mobile/management/workspace")) {
                        resetWorkspace();
                        home();
                        hint("Δεν μπορέσαμε να επιβεβαιώσουμε τον οργανισμό σου.");
                    } else if (path.endsWith("/me") || path.endsWith("/logout")) {
                        button("Επανάληψη", path.endsWith("/logout") ? this::logout : this::refresh);
                        button("Διαγραφή σύνδεσης μόνο από αυτή τη συσκευή", this::clear);
                    }
                }
                if (!busy && recheck && chrome.root.getVisibility() == View.VISIBLE && bearer != null) {
                    recheck = false;
                    refresh();
                }
                if (!busy && deferredLink != null) {
                    String link = deferredLink; deferredLink = null; handleLink(link);
                }
            });
        });
    }
    private void clear() {
        forgetChoices();
        ++exportVersion; choice=null; receiptDestination=null;
        ++revision; vault.clear(); pending = null; consent = null; deferredLink = null;
        schoolCode = ""; subscriptionActive=false;
        bearer = null; role = ""; name = ""; identity = ""; resetWorkspace();
        available = new JSONArray(); recheck = false; login(false);
    }
    void logout() {
        forgetChoices();
        consent = null; pending = null;
        page("Αποσύνδεση", false);
        post(SCHOOL ? PX+"auth/logout" : AUTH+"training-session/logout",null,response -> clear());
    }
    static void watch(EditText field,Runnable update) {
        field.addTextChangedListener(new android.text.TextWatcher() {
            public void beforeTextChanged(CharSequence value,int start,int count,int after) {}
            public void onTextChanged(CharSequence value,int start,int before,int count) {}
            public void afterTextChanged(android.text.Editable value) { update.run(); }
        });
    }
    private void backToSignIn() {
        returnToParent=()->login(false);
        bindClubBack();
    }
    private void login(boolean register) {
        page(register ? "Δημιουργία λογαριασμού" : "Σύνδεση", false);
        if (register) backToSignIn();
        if (SCHOOL && !register) {
            text("Παίζεις στη ΛΕΥΤΕΡΙΑ; Η σχολή είναι δωρεάν για τους παίκτες μας.");
            primary("Συνέχεια με ΛΕΥΤΕΡΙΑ FC OS", this::begin);
            title("Σύνδεση με συνδρομή");
        }
        EditText phone = input("Κινητό με κωδικό χώρας", InputType.TYPE_CLASS_PHONE);
        EditText first = register ? input("Όνομα", InputType.TYPE_CLASS_TEXT) : null;
        EditText last = register ? input("Επώνυμο", InputType.TYPE_CLASS_TEXT) : null;
        EditText born = register ? input("Ημερομηνία γέννησης (ΕΕΕΕ-ΜΜ-ΗΗ)",
            InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS) : null;
        TextView guidance=label("",15,MUTED,false);
        guidance.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        Button submit=action("Αποστολή κωδικού SMS", () -> {
            pending = null;
            JSONObject body = object("phone", phone.getText().toString().trim());
            if (register) body = object("phone", require(body,"phone"),"first_name",first.getText().toString().trim(),
                    "last_name",last.getText().toString().trim(),"birthday",born.getText().toString().trim());
            post(AUTH+(register ? "register-fan" : "request-otp"),body,r -> verifyScreen(require(r,"phone")));
        },true);
        Runnable validate=() -> {
            String missing=MemberForm.missing(phone.getText().toString(),register,
                register ? first.getText().toString() : "",register ? last.getText().toString() : "",
                register ? born.getText().toString() : "");
            guidance.setText(missing);
            guidance.setVisibility(missing.isEmpty() ? View.GONE : View.VISIBLE);
            submit.setEnabled(missing.isEmpty());
            submit.setAlpha(missing.isEmpty() ? 1f : .55f);
        };
        watch(phone,validate);
        if (register) { watch(first,validate); watch(last,validate); watch(born,validate); }
        validate.run();
        if (SCHOOL) button(register ? "Πίσω στη σύνδεση" : "Δημιουργία λογαριασμού", () -> login(!register));
        if (SCHOOL) clubSignature();
        else if (consent == null && deferredLink == null) client.attach(stack);
    }
    private void verifyScreen(String phone) {
        page("Έλεγχος κινητού");
        backToSignIn();
        EditText code = input("Εξαψήφιος κωδικός SMS", InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_VARIATION_PASSWORD);
        TextView progress=label("",15,MUTED,false);
        progress.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        Button submit=action("Σύνδεση",() -> verify(phone,code.getText().toString(),null),true);
        Runnable update=() -> {
            String value=code.getText().toString();
            progress.setText(MemberForm.codeHint(value));
            submit.setEnabled(value.matches("[0-9]{6}"));
            submit.setAlpha(submit.isEnabled() ? 1f : .55f);
        };
        watch(code,update);
        update.run();
        button("Άλλος αριθμός ή νέος κωδικός",() -> login(false));
    }
    private void verify(String phone, String code, String choice) {
        if (!code.matches("[0-9]{6}")) { hint("Συμπλήρωσε τον εξαψήφιο κωδικό."); return; }
        JSONObject body = object("phone",phone,"code",code,"role",choice);
        post(SCHOOL ? PX+"auth/verify-otp" : AUTH+"verify-otp",body,r -> {
            if (!SCHOOL && r.optBoolean("multi_role")) {
                page("Επίλεξε ρόλο");
                backToSignIn();
                JSONArray identities = array(r,"identities");
                for (int i=0;i<identities.length();i++) {
                    JSONObject identity = identities.optJSONObject(i);
                    String selected = require(identity,"role");
                    if (clubRole(selected)) button(roleLabel(selected)+" · "+require(identity,"name"),
                            () -> verify(phone,code,selected));
                }
                button("Επιστροφή",() -> login(false));
            } else accept(r, SCHOOL ? "fan" : choice);
        });
    }
    private static boolean clubRole(String value) { return Arrays.asList(CLUB_ROLES).contains(value); }
    private String roleLabel(String selected) {
        return switch (selected) {
            case "player" -> "Παίκτης";
            case "parent" -> "Γονέας";
            case "coach" -> "Προπονητής";
            case "management" -> "Διοίκηση";
            default -> "Συνδρομή";
        };
    }
    private void accept(JSONObject r, String expected) {
        String received = require(r,"role");
        if (expected != null && !expected.equals(received) || !SCHOOL && !clubRole(received)) {
            clear(); hint("Χρειάζεσαι ενεργό ρόλο στον σύλλογο."); return;
        }
        String credential = require(r,"token");
        if (SCHOOL != credential.startsWith("px1.")) throw new SecurityException();
        bearer = credential;
        try { vault.store(bearer); } catch (Exception e) { clear(); hint("Η ασφαλής αποθήκευση απέτυχε."); return; }
        refresh();
    }
    private void refresh() {
        forgetChoices();
        subscriptionActive=false;
        page("Έλεγχος σύνδεσης", false);
        get(SCHOOL ? PX+"auth/me" : AUTH+"me",r -> {
            String actual = require(r,"role");
            if (SCHOOL ? !actual.equals("player") && !actual.equals("fan") :
                    !clubRole(actual) || !r.optBoolean("current_role_available")) {
                clear(); hint("Ο λογαριασμός δεν είναι διαθέσιμος."); return;
            }
            role = actual; name = value(r,"name");
            available = r.optJSONArray("available_roles");
            identity = require(r,SCHOOL ? "identity_id" : "id");
            String code = value(r, "school_code");
            schoolCode = SCHOOL && code.matches("PX-[0-9A-F]{12}") ? code : "";
            resetWorkspace();
            if (!SCHOOL && role.equals("management")) {
                consent = null;
                get("/api/mobile/management/workspace",this::workspace);
                return;
            }
            if (!SCHOOL && consent != null && !role.equals("player")) {
                consent = null;
                home(); hint("Η σύνδεση στο PlayerX απαιτεί ενεργό λογαριασμό παίκτη.");
            } else if (consent != null) approval();
            else home();
        });
    }
    private void open(String url, boolean school) {
        String target = school ? "cy.lefteria.playerx" : "cy.lefteria.os";
        Uri uri = Uri.parse(url);
        Intent link = new Intent(Intent.ACTION_VIEW, uri).addCategory(Intent.CATEGORY_BROWSABLE);
        try {
            // Do not hand approval codes to an unverified default browser or a package that merely claims a link.
            if (Build.VERSION.SDK_INT >= 31) {
                DomainVerificationManager manager = getSystemService(DomainVerificationManager.class);
                DomainVerificationUserState state = manager == null ? null : manager.getDomainVerificationUserState(target);
                if (state == null || !state.isLinkHandlingAllowed() ||
                    !Integer.valueOf(DomainVerificationUserState.DOMAIN_STATE_VERIFIED)
                        .equals(state.getHostToStateMap().get(uri.getHost()))) throw new SecurityException();
            } else {
                ComponentName destination = link.resolveActivity(getPackageManager());
                if (destination == null || !target.equals(destination.getPackageName())) throw new SecurityException();
            }
            startActivity(link.setPackage(target));
        } catch (PackageManager.NameNotFoundException | ActivityNotFoundException | SecurityException e) {
            hint("Εγκατάστησε την άλλη εφαρμογή και ενεργοποίησε το άνοιγμα επαληθευμένων συνδέσμων.");
        }
    }
    private void begin() {
        pending = new Handoff(SystemClock.elapsedRealtime());
        open(pending.start(),false);
    }
    private void handleLink(String link) {
        try {
            if (!SCHOOL) {
                if ((BuildConfig.CLUB + "/app/open").equals(link)) {
                    consent = null;
                    if (bearer == null) login(false); else refresh();
                    return;
                }
                consent = Handoff.consent(link);
                consentAt = SystemClock.elapsedRealtime();
                if (bearer == null) login(false); else refresh();
            } else if (Handoff.START.equals(link)) {
                if (bearer == null) { login(false); begin(); }
                else refresh();
            } else {
                if (pending == null || bearer != null) throw new SecurityException();
                String[] params = pending.consume(link,SystemClock.elapsedRealtime());
                pending = null; login(false);
                post(PX+"auth/exchange",object("code",params[0],"state",params[1],"verifier",params[2],
                        "client","android"),r -> accept(r,"player"));
            }
        } catch (SecurityException e) {
            consent = null;
            if (bearer == null) { login(false); hint("Η σύνδεση έληξε. Ξεκίνησε ξανά."); }
            else refresh();
        }
    }
    private void approval() {
        String[] request = consent;
        page("Σύνδεση στο PlayerX");
        text(name + ", θέλεις να χρησιμοποιήσεις τον λογαριασμό παίκτη σου για δωρεάν πρόσβαση στη σχολή;");
        primary("Έγκριση σύνδεσης", () -> {
            if (request != consent || SystemClock.elapsedRealtime() - consentAt > 300_000) {
                consent = null; home(); hint("Η αίτηση έληξε. Ξεκίνησε ξανά από το PlayerX."); return;
            }
            consent = null;
            post(AUTH+"playerx/authorize",object("client","android","state",request[0],
                    "challenge",request[1],"consent",true),r -> {
                home();
                open(Handoff.callback(require(r,"redirect_uri"),require(r,"code"),require(r,"state"),request[0]),true);
            });
        });
        button("Ακύρωση", () -> { consent = null; home(); });
    }
    private void resetWorkspace() {
        management = null;
        organizationOptions = Collections.emptyList();
        organizationFilter = null;
    }
    private static String nullableId(JSONObject data, String key) {
        if (data.opt(key) == JSONObject.NULL) return null;
        if (!(data.opt(key) instanceof String)) throw new SecurityException();
        return require(data,key);
    }
    private void workspace(JSONObject result) {
        resetWorkspace();
        List<String> ids = new ArrayList<>();
        JSONArray options = array(result,"available_organizations");
        for (int i=0;i<options.length();i++) ids.add(require(options.optJSONObject(i),"id"));
        management = ClubAgenda.workspace(value(result,"scope_mode"),result.opt("requires_organization_selection"),
                nullableId(result,"organization_id"),ids);
        if (management != null) organizationOptions = ids;
        home();
    }
    private boolean agendaReady() {
        return !SCHOOL && clubRole(role) && (!role.equals("management") ||
                management!=null && management!=ClubAgenda.Workspace.CHOOSE);
    }
    private void workspaceActions(LinearLayout target) {
        if (management==null) {
            button("Έλεγχος οργανισμού",this::refresh);
            return;
        }
        if (management==ClubAgenda.Workspace.BOTH) {
            // This workspace returns both organizations on each request. The filter
            // only narrows already validated pages, never the active server grant.
            List<Button> options=new ArrayList<>();
            options.add(action(target,"Όλα",()->{ organizationFilter=null; home(); },organizationFilter==null));
            for (String id:organizationOptions)
                options.add(action(target,ClubAgenda.label(id),()->{ organizationFilter=id; home(); },id.equals(organizationFilter)));
            for (int i=0;i<options.size();i++) {
                Button b=options.get(i);
                boolean current=i==0 ? organizationFilter==null : organizationOptions.get(i-1).equals(organizationFilter);
                b.setSelected(current);
                if (current) b.setText("✓ "+b.getText());
            }
            chrome.filters(target,options.toArray(new Button[0]));
        } else {
            if (management.owner==null) title("Επίλεξε οργανισμό");
            for (String id : organizationOptions) if (!id.equals(management.owner))
                action(target,"Αλλαγή · "+ClubAgenda.label(id),() -> post("/api/mobile/management/organization",
                    object("organization_id",id),r -> {
                        if (!id.equals(value(r,"organization_id"))) throw new SecurityException();
                        workspace(r);
                    }),false);
        }
    }
    private void selectRole(String selected) {
        consent = null;
        post(AUTH+"switch-role",object("role",selected),r -> {
            if (r.optBoolean("noop")) refresh(); else accept(r,selected);
        });
    }
    private MemberNavigation navigation() {
        return MemberNavigation.forMember(SCHOOL,role,agendaReady(),subscriptionActive,!schoolCode.isEmpty());
    }
    private boolean canNavigate() {
        return section!=null && foreground && bearer!=null && !identity.isEmpty() && consent==null &&
                deferredLink==null && !busy && !recheck && !quiz && choice==null && dismissSchoolReview==null;
    }
    private void directory() {
        if (!canNavigate() || clubDialog!=null) return;
        TextView origin=message;
        Child child=familyChoice;
        String filter=organizationFilter;
        LinearLayout menu=chrome.directory(navigation(),section,this::dismissClubDialog,destination -> {
            if (message!=origin || clubDialog==null || !canNavigate()) return;
            dismissClubDialog();
            go(destination);
        },task -> {
            if (message!=origin || clubDialog==null || !canNavigate() || !Objects.equals(child,familyChoice)
                    || !Objects.equals(filter,organizationFilter) || !navigation().shortcuts.contains(task)) return;
            dismissClubDialog();
            safe(()->openTask(task));
        });
        showClubDialog(new AlertDialog.Builder(this).setView(menu));
    }
    // Unlike reselecting a tab, a task applies its own filter even in the current section.
    void openTask(MemberNavigation.Quick task) {
        if (!canNavigate() || !navigation().shortcuts.contains(task)) return;
        switch (task) {
            case PENDING -> calendar(ClubAgenda.current(Clock.systemUTC()),calendarChild(),0,Filter.PENDING);
            case UNREAD -> alerts(0,true,"");
            case DUE, RECEIPTS -> finance(section==Route.FINANCE ? financeChild : calendarChild(),
                    task==MemberNavigation.Quick.DUE ? ClubFinance.Filter.DUE : ClubFinance.Filter.RECEIPTS);
            case GOALKEEPER, DEFENDER, MIDFIELDER, FORWARD -> {
                if ("fan".equals(role)) loadSubscription(Route.PRACTICE,task.target);
                else practice(task.target);
            }
        }
    }
    private void shortcut(Route destination) {
        if (!navigation().allowed.contains(destination)) return;
        String label=destination==Route.CALENDAR ? ClubAgenda.schedule(role) : destination.title;
        Button tile=chrome.shortcut(destination,label,()->go(destination));
        LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
        params.topMargin=dp(8);
        stack.addView(tile,params);
    }
    private void go(Route destination) {
        if (!canNavigate() || !navigation().allowed.contains(destination)) return;
        if (section==destination) {
            if (destination==Route.CALENDAR && openMonth!=null) safe(openMonth);
            else scroll.smoothScrollTo(0,0);
            return;
        }
        safe(()->{
            // The server decides again when a subscriber enters a learning area from another tab.
            if (SCHOOL && "fan".equals(role) &&
                    (destination==Route.JOURNEY || destination==Route.PRACTICE || destination==Route.LESSON || destination==Route.UPDATES ||
                     destination==Route.PROGRESS || destination==Route.AWARDS)) {
                loadSubscription(destination);
                return;
            }
            openSection(destination);
        });
    }
    private void openSection(Route destination) {
        switch (destination) {
            case HOME -> home();
            case TODAY, CALENDAR -> calendar(ClubAgenda.current(Clock.systemUTC()),calendarChild(),0,destination==Route.TODAY ? Filter.TODAY : Filter.ALL);
            case ALERTS -> alerts(0);
            case NEWS -> notices(0);
            case FINANCE -> finance(calendarChild());
            case REPORT -> {
                if (calendarAttendance!=null) calendarAttendance.run();
                else report(ClubAgenda.current(Clock.systemUTC()));
            }
            case PARENTS, LESSON -> learning.article(ClassroomOwner.ACADEMY);
            case PLAYER_X -> open(Handoff.START,true);
            case AWARDS, PROGRESS -> {
                if (practiceAllowed() && getApplication() instanceof Learning.ReadingHost school) {
                    section("",destination);
                    school.display(this,stack,destination,name);
                }
            }
            case JOURNEY -> learning.journey();
            case PRACTICE -> practice(PracticeTarget.POSITIONS);
            case CLASSES -> learning.classes();
            case UPDATES -> schoolNotices(0,false,"",SchoolNotices.Topic.ALL);
            case ACCOUNT -> account();
            case MENU -> directory();
            case MESSAGES -> ClubDirectory.open(this);
            case POLLS -> ClubPollScreen.open(this);
            case CHILDREN, TEAM, PLAYERS, OVERSIGHT -> roleHub(destination);
            case KIT -> kit();
        }
    }
    private void account() {
        section(Route.ACCOUNT.title,Route.ACCOUNT);
        LinearLayout identityCard=chrome.feature(stack,SCHOOL ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS",
                name.isEmpty() ? roleLabel(role) : name);
        if (!name.isEmpty()) label(identityCard,roleLabel(role),16,ACCENT,true);
        if (SCHOOL) {
            showSchoolCode();
            if ("fan".equals(role)) {
                shortcut(Route.UPDATES);
                button("Η συνδρομή μου",this::home);
            }
        } else if (available!=null) {
            for (int i=0;i<available.length();i++) {
                String choice=available.optString(i);
                if (clubRole(choice) && !role.equals(choice))
                    button("Αλλαγή ρόλου · "+roleLabel(choice),() -> selectRole(choice));
            }
        }
        button("Αποσύνδεση",this::logout);
    }
    private void loadSubscription(Route destination) {
        loadSubscription(destination,PracticeTarget.POSITIONS);
    }
    private void loadSubscription(Route destination,PracticeTarget target) {
        subscriptionActive=false;
        page("Η συνδρομή μου",false);
        button("Ανανέωση κατάστασης",this::home);
        button("Αποσύνδεση",this::logout);
        learning.subscription(destination,target);
    }
    void home() {
        if (SCHOOL && "fan".equals(role)) {
            loadSubscription(null);
            return;
        }
        section(SCHOOL || agendaReady() ? "" : name.isEmpty() ? "Αρχική" : name,Route.HOME);
        if (SCHOOL) {
            schoolHome();
            return;
        }
        if (role.equals("management") && !agendaReady()) workspaceActions(stack);
        if (agendaReady()) glance();
        if (consent==null && deferredLink==null) client.attach(stack);
    }
    boolean subscriptionHome(boolean active) {
        if (!SCHOOL || !"fan".equals(role) || recheck || bearer==null) return false;
        subscriptionActive=active;
        if (!active) lastPractice=null;
        section("Η συνδρομή μου",Route.HOME);
        return true;
    }
    void continueLearning(Route destination,PracticeTarget target) {
        if (destination==null || !foreground || !onHome || !(subscriptionActive || destination==Route.UPDATES)) return;
        if (destination==Route.PRACTICE) practice(target);
        else if (canNavigate() && navigation().allowed.contains(destination)) openSection(destination);
    }
    private void practice(PracticeTarget target) {
        if (!canNavigate() || !practiceAllowed() || !(getApplication() instanceof Learning.ReadingHost school)) return;
        school.practice(this,target);
    }
    void resumePractice(Practice expected,PracticeTarget target) {
        if (!onHome || !canNavigate() || !expected.equals(lastPractice())) return;
        if ("fan".equals(role)) loadSubscription(Route.PRACTICE,target);
        else practice(target);
    }
    void schoolHome() {
        if (practiceAllowed() && getApplication() instanceof Learning.ReadingHost school)
            school.display(this,stack,Route.HOME,name);
    }
    void schoolLink(Route route) {
        if (!practiceAllowed() || !navigation().allowed.contains(route) || !foreground || busy || quiz ||
                consent!=null || deferredLink!=null || choice!=null || dismissSchoolReview!=null) return;
        if ("fan".equals(role) && route!=Route.HOME) loadSubscription(route);
        else openSection(route);
    }
    void schoolCompleted(String title,String detail,boolean personal) {
        if (foreground && !busy && practiceAllowed() && getApplication() instanceof Learning.ReadingHost school)
            school.completed(this,title,detail,personal);
    }
    enum SchoolRead { LESSON, MEDALS, CELEBRATIONS, PASSING, PRACTICE }
    // Nonblocking, read-only slots share the same cancellation and screen lifetime as the club previews.
    void schoolRead(boolean second,SchoolRead kind,Consumer<JSONObject> display) {
        if (!practiceAllowed() || isDestroyed() || isFinishing()) return;
        TextView origin=message;
        String token=bearer,actor=identity,owner=role;
        int sent=revision;
        Future<?> old=second ? badgeWork : summaryWork;
        if (old!=null) old.cancel(true);
        Future<?> next=summaryWorker.submit(()->{
            JSONObject response=null;
            int status=0;
            try {
                String medals=HUB+"training-achievements";
                response=switch (kind) {
                    case LESSON -> {
                        JSONObject enrollment=MemberApi.send("GET",HUB+"training-enrollment",null,token);
                        yield "enrolled".equals(value(enrollment,"status")) && !Thread.currentThread().isInterrupted()
                                ? MemberApi.schoolPreview(token) : enrollment;
                    }
                    case MEDALS -> MemberApi.send("GET",medals,null,token);
                    case CELEBRATIONS -> MemberApi.send("GET",medals+"/celebrations",null,token);
                    case PASSING -> MemberApi.send("GET",HUB+"football-iq/passing/history",null,token);
                    case PRACTICE -> MemberApi.send("GET",PX+"reading/guided",null,token);
                };
            } catch (Failure e) { status=e.status; }
            catch (Exception unavailable) { /* An optional panel never fabricates a score. */ }
            JSONObject result=response;
            int error=status;
            runOnUiThread(()->{
                if (message!=origin || revision!=sent || !token.equals(bearer) || !actor.equals(identity) ||
                        !owner.equals(role) || !practiceAllowed() || isDestroyed() || isFinishing() ||
                        deferredLink!=null || consent!=null) return;
                if (error==401) { clear(); hint("Η σύνδεση έληξε."); return; }
                if (error==403 || error==409) {
                    forgetChoices(); subscriptionActive=false;
                    page("Έλεγχος πρόσβασης",false);
                    button("Επανέλεγχος λογαριασμού",this::refresh);
                    button("Αποσύνδεση",this::logout);
                    return;
                }
                display.accept(result);
            });
        });
        if (second) badgeWork=next; else summaryWork=next;
    }
    private Runnable classAction(Runnable run) {
        return () -> { if (section==Route.CLASSES && canNavigate()) safe(run); };
    }
    void classActions(ClassroomOwner owner,Runnable classroom,Runnable lesson,Runnable weekly) {
        title(owner.label);
        for (Button item:Arrays.asList(chrome.shortcut(Route.CLASSES,"Η τάξη μου",classAction(classroom)),
                chrome.shortcut(Route.LESSON,"Επόμενο μάθημα",classAction(lesson)),
                chrome.shortcut(Route.REPORT,"Εβδομαδιαίο κουίζ",classAction(weekly)))) {
            item.setContentDescription(owner.label+" · "+item.getText());
            LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
            params.topMargin=dp(8);
            stack.addView(item,params);
        }
    }
    void returnTo(Runnable destination) { returnToParent=destination; }
    private final ExecutorService summaryWorker=Executors.newFixedThreadPool(2);
    private Future<?> summaryWork, badgeWork;
    private Runnable expireAgenda;
    private void cancelExpiry() {
        if (expireAgenda!=null) chrome.root.removeCallbacks(expireAgenda);
        expireAgenda=null;
    }
    private void goals(PlayerOption option) {
        Child target=option.child();
        boolean parent="parent".equals(role);
        if (!(onHome || section==Route.CHILDREN || section==Route.TEAM) || !agendaReady() || !target.academy() ||
                !(parent ? target.equals(familyChoice) : "player".equals(role))) return;
        String id=target.id();
        if (id.length()>128 || !id.trim().equals(id) || id.equals(".") || id.contains("..") ||
                id.contains("/") || id.contains("\\") || id.chars().anyMatch(Character::isISOControl))
            throw new SecurityException();
        String path=parent ? "/api/mobile/family/children/"+Uri.encode(id)+"/athletic-goals"
                : "/api/mobile/player/athletic-goals";
        page("Αθλητικοί στόχοι");
        // A retry starts at Home to revalidate identity and the roster before another read.
        button("Επιστροφή στην αρχική",this::home);
        clubRequest(path,null,data->{
            if (parent && !target.equals(familyChoice)) return;
            List<ClubDay.Goal> goals;
            try { goals=ClubDay.goals(identity,target.id(),fields(data)); }
            catch (RuntimeException invalid) { hint("Δεν επιβεβαιώθηκαν οι στόχοι. Δοκίμασε ξανά από την αρχική."); return; }
            page("Αθλητικοί στόχοι");
            accent(option.label()+" · Ακαδημία");
            if (goals.isEmpty()) text("Δεν υπάρχουν δημοσιευμένοι στόχοι.");
            for (ClubDay.Goal goal:goals) {
                LinearLayout item=card();
                label(item,goal.title(),18,PAPER,true).setAccessibilityHeading(true);
                label(item,goal.progress()==100 ? "Ολοκληρώθηκε" : "Πρόοδος · "+goal.progress()+"%",15,ACCENT,true);
                progress(item,goal.progress(),100,goal.title()+" · "+goal.progress()+"%");
                if (goal.target()!=null)
                    label(item,"Έως "+goal.target().format(java.time.format.DateTimeFormatter.ofPattern("dd/MM/yyyy",Locale.ROOT)),15,MUTED,false);
            }
            button("Επιστροφή στην αρχική",this::home);
        });
    }

    private Roster roster(JSONObject page,Child requested) {
        List<PlayerOption> choices=new ArrayList<>();
        JSONArray players=array(page,"players");
        for (int i=0;i<players.length();i++) {
            JSONObject child=players.optJSONObject(i);
            choices.add(new PlayerOption(new Child(nullableId(child,"id"),nullableId(child,"organization_id")),
                    ClubDay.text(child.opt("name"),200).trim()));
        }
        return Roster.read(role,choices,nullableId(page,"selected_player_id"),nullableId(page,"organization_id"),requested);
    }

    private void children(LinearLayout parent,Roster roster,Consumer<Child> choose) {
        TextView heading=label(parent,"Τα παιδιά μου",19,PAPER,true);
        heading.setAccessibilityHeading(true);
        if (roster.selected()==null) {
            label(parent,"Δεν βρέθηκε συνδεδεμένο παιδί.",16,MUTED,false);
            action(parent,"Ανανέωση",this::home,false);
            return;
        }
        List<Button> buttons=new ArrayList<>();
        for (PlayerOption option:roster.choices()) {
            Child child=option.child();
            Button entry=chrome.child(option.label(),ClubAgenda.label(child.organization()),
                    option.equals(roster.selected()),()->{
                        if (canNavigate() && "parent".equals(role)) safe(()->choose.accept(child));
                    });
            if (!onHome && option.equals(roster.selected())) {
                entry.setContentDescription(option.label()+" · "+ClubAgenda.label(child.organization()));
                entry.setClickable(false);
            }
            buttons.add(entry);
        }
        chrome.tiles(parent,buttons.toArray(new Button[0]));
    }

    private void glance() {
        LinearLayout slot=new LinearLayout(this);
        slot.setOrientation(LinearLayout.VERTICAL);
        slot.setClipChildren(false);
        stack.addView(slot,-1,-2);
        glance(slot);
    }
    private void glance(LinearLayout slot) { glance(slot,null); }
    private void glance(LinearLayout slot,JSONObject validated) {
        Child expected="parent".equals(role) ? familyChoice : null;
        String requested=expected==null ? null : expected.id();
        cancelExpiry();
        slot.removeAllViews();
        Clock clock=Clock.fixed(java.time.Instant.now(),java.time.ZoneOffset.UTC);
        java.time.LocalDate day=ClubDay.today(clock);
        YearMonth month=YearMonth.from(day);
        TextView summary=label(slot,"Έλεγχος προγράμματος…",16,MUTED,false);
        summary.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        homeActions(slot,null);
        String token=bearer, viewer=role, actor=identity, filter=organizationFilter;
        ClubAgenda.Workspace scope=management;
        TextView origin=message;
        // A combined unread total is never valid for a narrowed management view.
        if (filter==null && badgeWork==null) badgeWork=summaryWorker.submit(()->{
            try {
                JSONObject raw=MemberApi.send("GET","/api/mobile/app/notifications?offset=0",null,token);
                ClubDay.Inbox inbox=new ClubDay.Inbox(fields(raw),0,viewer,scope,null);
                if (inbox.enabled && inbox.unread>0) runOnUiThread(()->{
                    if (onHome && message==origin && !recheck && viewer.equals(role) && actor.equals(identity) &&
                            Objects.equals(bearer,token) && scope==management && organizationFilter==null)
                        chrome.badge(inbox.unread);
                });
            } catch (Exception unavailable) { /* Leave the bell unnumbered on unknown or denied data. */ }
        });
        String path=calendarPath(month,requested,0);
        Consumer<JSONObject> render=page->{
            if (!onHome || message!=origin || summary.getParent()!=slot || recheck || !viewer.equals(role) || !actor.equals(identity) ||
                    !Objects.equals(bearer,token) || scope!=management || !Objects.equals(filter,organizationFilter)) return;
            try {
                if (!day.equals(ClubDay.today(Clock.systemUTC()))) { glance(slot); return; }
                if (page==null) throw new SecurityException();
                List<JSONObject> visible=calendarRows(page,month,requested);
                String selected=nullableId(page,"selected_player_id");
                if (expected!=null && !expected.matches(selected,nullableId(page,"organization_id")))
                    throw new SecurityException();
                Clock now=Clock.fixed(java.time.Instant.now(),java.time.ZoneOffset.UTC);
                int cancelled=0;
                for (JSONObject event:visible) {
                    if (ClubDay.onDay(require(event,"date"),require(event,"end_date"),day)) {
                        if (event.optBoolean("is_cancelled",true)) cancelled++;
                    }
                }
                Roster roster=ClubAgenda.member(viewer) ? roster(page,expected) : null;
                PlayerOption player=roster==null ? null : roster.selected();
                slot.removeAllViews();
                if (viewer.equals("parent")) {
                    Child verified=player==null ? null : player.child();
                    if (!Objects.equals(verified,familyChoice)) {
                        dismissClubDialog();
                        familyChoice=verified;
                    }
                }
                boolean partial=!page.has("next_offset") || !page.isNull("next_offset");
                JSONObject next=upcoming(visible,now);
                JSONObject match="coach".equals(viewer) && next!=null && "match".equals(value(next,"kind")) ? next : null;
                long expiry=day.plusDays(1).atStartOfDay(ClubDay.CYPRUS).toInstant().toEpochMilli();
                if (next!=null) {
                    var start=LocalDate.parse(require(next,"date")).atTime(java.time.LocalTime.parse(require(next,"start_time")));
                    expiry=Math.min(expiry,start.atZone(ClubDay.CYPRUS).toInstant().toEpochMilli());
                }
                if ("management".equals(viewer)) {
                    String owner=filter==null ? scope.owner : filter;
                    chrome.clubHero(slot,viewer,"",null,ClubAgenda.dateLabel(day.toString()),
                            owner==null ? "Όλος ο σύλλογος" : ClubAgenda.label(owner),null);
                    workspaceActions(slot);
                    int count=0;
                    for (JSONObject event:visible) {
                        if (event.optBoolean("is_cancelled",true) ||
                                !ClubDay.onDay(require(event,"date"),require(event,"end_date"),day)) continue;
                        if (++count>3) break;
                        String time=value(event,"start_time");
                        String location=value(event,"location");
                        String detail=ClubAgenda.label(require(event,"organization_id"))+
                                (location.isEmpty() ? "" : " · "+location);
                        chrome.timeline(slot,time.substring(0,Math.min(time.length(),5)),require(event,"title"),detail,count==1,()->{
                            if (onHome && canNavigate()) safe(()->responses(event,month,0,0,Filter.TODAY));
                        });
                    }
                    if (count==0) label(slot,"Δεν υπάρχουν δραστηριότητες σήμερα"+(partial ? " σε αυτή τη σελίδα." : "."),16,MUTED,false);
                    homeActions(slot,null);
                } else if (roster==null || player!=null) {
                    String date=next==null ? day.toString() : require(next,"date");
                    String when=date.equals(day.toString()) ? "Σήμερα" : ClubAgenda.dateLabel(date);
                    String heading=next==null ? "Χωρίς επόμενη δραστηριότητα" : require(next,"title");
                    Runnable detail=next==null ? null : ()->openPreview(day,selected,Route.CALENDAR,next);
                    boolean isPlayer="player".equals(viewer);
                    String who=player==null ? "" : player.label();
                    chrome.clubHero(slot,viewer,who,"parent".equals(viewer) ? ()->chooseChild(roster) : null,
                            isPlayer ? ClubAgenda.label(player.child().organization()) : when,
                            isPlayer ? who : heading,isPlayer ? null : detail);
                    if (isPlayer) monthCounts(slot,visible,month);
                    if (isPlayer && next!=null) {
                        Button activity=chrome.shortcut(Route.CALENDAR,heading+" · "+when,detail);
                        slot.addView(activity,-1,-2);
                    }
                    if (next!=null) {
                        chrome.clubTimes(slot,value(next,"arrival_time"),require(next,"start_time"));
                        String location=value(next,"location");
                        if (!location.isEmpty()) chrome.fact(slot,false,location,detail);
                        if (player!=null && (!isPlayer || player.child().academy()))
                            chrome.fact(slot,true,"Επίσημη εμφάνιση",()->go(Route.KIT));
                        if (player!=null) {
                            label(slot,isPlayer ? "Θα συμμετάσχεις;" : "Συμμετοχή · "+who,18,PAPER,true).setAccessibilityHeading(true);
                            replyControls(slot,next,month,0,selected,()->Filter.ALL,true,true);
                        } else {
                            coachReplies(slot,next,month);
                        }
                    } else {
                        if (isPlayer) label(slot,heading,16,MUTED,false);
                        if (player!=null && (!isPlayer || player.child().academy()))
                            chrome.fact(slot,true,"Επίσημη εμφάνιση",()->go(Route.KIT));
                    }
                    homeActions(slot,player,match);
                } else {
                    label(slot,"Δεν βρέθηκε ενεργό προφίλ παίκτη.",16,MUTED,false);
                    action(slot,"Ανανέωση",this::home,true);
                    homeActions(slot,null);
                }
                if (partial) label(slot,"Στοιχεία πρώτης σελίδας",15,MUTED,false);
                if (cancelled>0) label(slot,"Ακυρώσεις σήμερα · "+cancelled,15,ACCENT,true);
                // Refresh just this card. Retain the menu if its child context still matches.
                expireAgenda=()->{
                    if (onHome && message==origin && !recheck && slot.getParent()==stack &&
                            viewer.equals(role) && actor.equals(identity) && Objects.equals(bearer,token) &&
                            scope==management && Objects.equals(filter,organizationFilter)) glance(slot);
                };
                chrome.root.postDelayed(expireAgenda,Math.max(1,expiry-System.currentTimeMillis()+1));
            } catch (RuntimeException invalid) {
                // Discard any partially rendered child controls. Only reset may change the choice.
                slot.removeAllViews();
                LinearLayout recovery=chrome.feature(slot,"Σήμερα",ClubAgenda.dateLabel(day.toString()));
                label(recovery,"Δεν επιβεβαιώθηκε το πρόγραμμα. Δοκίμασε ξανά.",16,PAPER,false)
                        .setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
                action(recovery,"Ανανέωση προγράμματος",()->glance(slot),true);
                if (expected!=null) {
                    action(recovery,"Επιλογή από την αρχή",()->{ familyChoice=null; glance(slot); },false);
                } else action(recovery,"Πρόγραμμα ημέρας",()->go(Route.TODAY),false);
                if ("management".equals(viewer)) workspaceActions(slot);
                homeActions(slot,null);
            }
        };
        if (validated!=null) { render.accept(validated); return; }
        summaryWork=summaryWorker.submit(()->{
            JSONObject response=null;
            try { response=MemberApi.send("GET",path,null,token); }
            catch (Exception unavailable) { /* Other home actions stay usable. */ }
            JSONObject page=response;
            runOnUiThread(()->render.accept(page));
        });
    }

    private boolean unanswered(JSONObject item,String selected,Clock now) {
        String kind=value(item,"kind");
        return ClubAgenda.canReply(role,selected,item.opt("is_cancelled"),kind) &&
                !ClubDay.finished(kind,value(item,"status")) && ClubAgenda.outstanding(role,selected,false,
                        kind,value(item,"end_date"),ownReply(item,selected),now);
    }
    private JSONObject upcoming(List<JSONObject> visible,Clock now) {
        java.time.LocalDateTime earliest=null;
        JSONObject candidate=null;
        for (JSONObject item:visible) {
            var start=ClubDay.upcoming(value(item,"date"),value(item,"end_date"),value(item,"start_time"),
                    value(item,"kind"),value(item,"status"),item.opt("is_cancelled"),now);
            if (start!=null && (earliest==null || start.isBefore(earliest))) {
                earliest=start;
                candidate=item;
            }
        }
        return candidate;
    }

    private void openPreview(LocalDate day,String selected,Route route,JSONObject next) {
        if (!onHome || !canNavigate() || !navigation().allowed.contains(route)) return;
        readPreview(day,selected,route,next,null);
    }

    /** Re-enter through the same scoped read after an explicit RSVP. Never infer success from a tap. */
    private void readPreview(LocalDate day,String selected,Route route,JSONObject next,String saved) {
        if (!day.equals(ClubDay.today(Clock.systemUTC()))) { home(); return; }
        boolean pending=route==Route.CALENDAR && next==null;
        if (pending && (!ClubAgenda.member(role) || selected==null)) return;
        YearMonth month=YearMonth.from(day);
        String child="parent".equals(role) ? selected : null;
        clubRequest(calendarPath(month,child,0),null,page -> {
            if (!day.equals(ClubDay.today(Clock.systemUTC()))) { home(); return; }
            List<JSONObject> visible=calendarRows(page,month,child);
            if (!Objects.equals(selected,nullableId(page,"selected_player_id")) ||
                    familyChoice!=null && !familyChoice.matches(selected,nullableId(page,"organization_id"))) {
                home(); return;
            }
            JSONObject focus=next==null ? null : upcoming(visible,Clock.systemUTC());
            if (focus!=null && !ClubDay.sameActivity(fields(next),fields(focus))) focus=null;
            showCalendar(page,month,0,visible,pending ? Filter.PENDING : route==Route.TODAY ? Filter.TODAY : Filter.ALL,focus);
            if (next!=null && focus==null) hint("Το πρόγραμμα άλλαξε. Δες τις ενημερωμένες δραστηριότητες.");
            else if (saved!=null && focus!=null) hint(saved.equals(ownReply(focus,selected))
                    ? "Η απάντηση καταχωρίστηκε." : "Η απάντηση άλλαξε. Έλεγξε τη συμμετοχή σου.");
        });
    }

    /** Discard late reads on every page, role, account, organization or lifecycle change. */
    private void clubRequest(String path,JSONObject command, Consumer<JSONObject> consume) {
        if (!agendaReady() || bearer==null || identity.isEmpty() || recheck || busy) return;
        String actor=identity, viewer=role, filter=organizationFilter;
        ClubAgenda.Workspace scope=management;
        TextView origin=message;
        send(command==null ? "GET" : "POST",path,command,r -> {
            if (origin!=message || recheck || bearer==null || !agendaReady() || !actor.equals(identity) ||
                    !viewer.equals(role) || scope!=management || !Objects.equals(filter,organizationFilter)) return;
            consume.accept(r);
        });
    }

    /** A local filter over the currently authorized page. No keystroke triggers a request. */
    private final class InboxSearch {
        private LinearLayout searchRow;
        final EditText field;
        final TextView count;
        final Button clear;
        final List<View> bulk=new ArrayList<>();
        final List<java.util.function.Predicate<String>> rows=new ArrayList<>();

        InboxSearch(String query,String prompt) { this(query,prompt,false); }
        InboxSearch(String query,String prompt,boolean compact) {
            int type=InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;
            if (compact) {
                field=new EditText(MemberActivity.this);
                chrome.style(field);
                field.setMinHeight(dp(52));
                field.setInputType(type);
                field.setSingleLine(true);
                field.setHint(prompt);
                field.setContentDescription(prompt);
                field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
                field.setSaveEnabled(false);
                searchRow=new LinearLayout(MemberActivity.this);
                searchRow.setGravity(Gravity.CENTER_VERTICAL);
                searchRow.addView(field,new LinearLayout.LayoutParams(0,-2,1));
                LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
                params.topMargin=dp(10);
                stack.addView(searchRow,params);
            } else field=input(prompt,type);
            field.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING |
                android.view.inputmethod.EditorInfo.IME_ACTION_DONE);
            field.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(120)});
            field.setText(query);
            clear=button("Καθαρισμός αναζήτησης",() -> field.setText(""));
            count=label("",15,MUTED,false);
            count.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        }
        void kinds(ClubDay.Kind selected,Consumer<ClubDay.Kind> choose) {
            ImageButton filter=new ImageButton(MemberActivity.this);
            filter.setImageResource(android.R.drawable.ic_menu_sort_by_size);
            filter.setColorFilter(selected==ClubDay.Kind.ALL ? MUTED : ACCENT);
            filter.setBackgroundResource(android.R.drawable.list_selector_background);
            filter.setContentDescription("Είδος δραστηριότητας · "+selected.label);
            filter.setTooltipText("Φίλτρα");
            TextView origin=message;
            filter.setOnClickListener(v -> {
                if (!v.isShown() || !canNavigate() || origin!=message) return;
                ClubDay.Kind[] kinds=ClubDay.Kind.values();
                String[] labels=new String[kinds.length];
                for (int i=0;i<kinds.length;i++) labels[i]=kinds[i].label;
                showClubDialog(new AlertDialog.Builder(MemberActivity.this)
                    .setTitle("Είδος δραστηριότητας")
                    .setSingleChoiceItems(labels,selected.ordinal(),(dialog,index)->{
                        if (dialog!=clubDialog || message!=origin || !canNavigate()) return;
                        dismissClubDialog();
                        safe(()->choose.accept(kinds[index]));
                    }).setNegativeButton("Ακύρωση",null));
            });
            searchRow.addView(filter,dp(48),dp(52));
            if (selected!=ClubDay.Kind.ALL) {
                Button chip=action(selected.label+"   ×",()->choose.accept(ClubDay.Kind.ALL),true);
                chip.setContentDescription(selected.label+" · Εμφάνιση όλων των δραστηριοτήτων");
                chip.setSelected(true);
            }
        }
        void add(java.util.function.Predicate<String> match,View... views) {
            rows.add(query -> {
                boolean show=match.test(query);
                for (View part:views) part.setVisibility(show ? View.VISIBLE : View.GONE);
                return show;
            });
        }
        String query() { return field.getText().toString(); }
        void start() { watch(field,this::filter); filter(); }
        void filter() {
            String term=query();
            boolean filtered=!term.isEmpty();
            int found=0;
            for (java.util.function.Predicate<String> row:rows) if (row.test(term)) found++;
            clear.setVisibility(filtered ? View.VISIBLE : View.GONE);
            count.setText(found==0 ? "Δεν βρέθηκε αποτέλεσμα σε αυτή τη σελίδα." :
                    "Αποτελέσματα · "+found+" από "+rows.size());
            count.setVisibility(filtered ? View.VISIBLE : View.GONE);
            for (View action:bulk) action.setVisibility(filtered ? View.GONE : View.VISIBLE);
        }
    }

    // Keep filters in the current screen. Page replacement invalidates every button.
    private <T> void listFilter(String title,T[] options,T selected,
            java.util.function.Function<T,String> label,Consumer<T> choose) {
        TextView origin=message;
        List<Button> choices=new ArrayList<>();
        Button toggle=button(label.apply(selected),() -> {
            boolean open=choices.get(0).getVisibility()==View.VISIBLE;
            for (Button choice:choices) choice.setVisibility(open ? View.GONE : View.VISIBLE);
        });
        toggle.setContentDescription(title+" · "+label.apply(selected));
        for (T option:options) {
            if (option==selected) continue;
            Button choice=button(label.apply(option),() -> {
                if (message==origin && foreground && !recheck && bearer!=null) choose.accept(option);
            });
            choice.setVisibility(View.GONE);
            choices.add(choice);
        }
    }

    void schoolNoticesEntry() { shortcut(Route.UPDATES); }
    private void schoolNotices(long through, boolean onlyUnread, String query, SchoolNotices.Topic topic) {
        if (!SCHOOL || !"fan".equals(role) || busy || recheck || !foreground ||
                bearer==null || identity.isEmpty() || schoolCode.isEmpty() ||
                through>0 && (topic!=SchoolNotices.Topic.ALL || !query.isEmpty())) return;
        String actor=identity, expected=schoolCode;
        section("Ενημερώσεις συνδρομής",Route.UPDATES);
        button("Ανανέωση",() -> schoolNotices(0,onlyUnread,query,topic));
        TextView origin=message;
        Consumer<JSONObject> consume=response -> {
            if (origin!=message || recheck || bearer==null || !"fan".equals(role) ||
                    !actor.equals(identity) || !expected.equals(schoolCode)) return;
            renderSchoolNotices(new SchoolNotices(fields(response),expected,through),onlyUnread,query,topic);
        };
        if (through>0) post(PX+"subscription/center",object("action","seen","through",through),consume);
        else get(PX+"subscription/center",consume);
    }
    private void renderSchoolNotices(SchoolNotices data, boolean onlyUnread, String query, SchoolNotices.Topic topic) {
        section("Ενημερώσεις συνδρομής",Route.UPDATES);
        text("Έως 30 πρόσφατες ενημερώσεις · Ώρα Κύπρου");
        accent("Αδιάβαστες στις πρόσφατες · "+data.unread+" από "+data.items.size());
        InboxSearch search=new InboxSearch(query,"Αναζήτηση στις πρόσφατες ενημερώσεις");
        button(onlyUnread ? "Όλες οι ενημερώσεις" : "Μόνο αδιάβαστες",() -> renderSchoolNotices(data,!onlyUnread,search.query(),topic));
        listFilter("Κατηγορία ενημερώσεων",SchoolNotices.Topic.values(),topic,
            option -> option.label+" ("+data.filtered(option,onlyUnread).size()+")",
            option -> renderSchoolNotices(data,onlyUnread,search.query(),option));
        button("Ανανέωση",() -> schoolNotices(0,onlyUnread,search.query(),topic));
        List<SchoolNotices.Item> visible=data.filtered(topic,onlyUnread);
        if (visible.isEmpty()) text(topic!=SchoolNotices.Topic.ALL ? "Δεν βρέθηκε ενημέρωση με αυτά τα φίλτρα." :
            onlyUnread ? "Δεν υπάρχουν αδιάβαστες ενημερώσεις." : "Δεν υπάρχουν ακόμη ενημερώσεις.");
        for (SchoolNotices.Item row:visible) {
            TextView date=label(row.seen ? row.date : "Νέα · "+row.date,16,row.seen ? MUTED : ACCENT,!row.seen);
            search.add(row::matches,date,label(row.text,16,MUTED,false));
        }
        if (data.unread>0 && topic==SchoolNotices.Topic.ALL) {
            search.bulk.add(button("Έλεγχος πριν από τη σήμανση όλων",() -> {
                SchoolNotices.Review review=data.review(identity,schoolCode,topic,search.query());
                if (review==null || !foreground || recheck) return;
                page("Σήμανση ως αναγνωσμένων");
                TextView origin=message;
                accent("Αδιάβαστες στις πρόσφατες · "+review.count);
                text("Τελευταία ενημέρωση · "+review.date+" · Ώρα Κύπρου");
                text("Θα σημειωθούν ως αναγνωσμένες και τυχόν παλαιότερες ενημερώσεις εκτός λίστας. Όσες φτάσουν αργότερα θα μείνουν αδιάβαστες.");
                dismissSchoolReview=() -> renderSchoolNotices(data,onlyUnread,"",topic);
                button("Ακύρωση",dismissSchoolReview);
                primary("Σήμανση όλων ως αναγνωσμένων",() -> {
                    if (origin==message && review.matches(data,identity,schoolCode,topic,search.query()))
                        schoolNotices(review.through,onlyUnread,"",topic);
                });
            }));
        }
        search.start();
    }

    private void alerts(int offset) { alerts(offset,false,""); }
    private void alerts(int offset, boolean onlyUnread,String query) {
        if (!agendaReady() || offset<0 || offset>100000 || offset%30!=0) return;
        section("Ειδοποιήσεις",Route.ALERTS);
        button("Ανανέωση",() -> alerts(offset,onlyUnread,query));
        clubRequest("/api/mobile/app/notifications?offset="+offset,null,r ->
            renderAlerts(new ClubDay.Inbox(fields(r),offset,role,management,organizationFilter),onlyUnread,query));
    }
    private void renderAlerts(ClubDay.Inbox inbox, boolean onlyUnread,String query) {
        int offset=inbox.offset;
        section("Ειδοποιήσεις",Route.ALERTS);
        if (!inbox.enabled) button("Ανανέωση",() -> alerts(offset,onlyUnread,query));
        if (!inbox.enabled) text("Οι ειδοποιήσεις είναι απενεργοποιημένες. Οι ανακοινώσεις παραμένουν διαθέσιμες.");
        else {
            if (organizationFilter!=null) title(ClubAgenda.label(organizationFilter));
            accent("Αδιάβαστες · "+inbox.unread+(organizationFilter==null ? "" : " σε αυτή τη σελίδα"));
            text("Σελίδα "+(offset/30+1)+" · Ώρα Κύπρου");
            text("Αναγνωσμένες σε αυτή τη σελίδα · "+(inbox.visible.size()-inbox.unseen.size())+" από "+inbox.visible.size());
            InboxSearch search=new InboxSearch(query,"Αναζήτηση σε αυτή τη σελίδα");
            button("Ανανέωση",() -> alerts(offset,onlyUnread,search.query()));
            button(onlyUnread ? "Όλες στη σελίδα" : "Μόνο αδιάβαστες · "+inbox.unseen.size()+" σε αυτή τη σελίδα",
                () -> renderAlerts(inbox,!onlyUnread,search.query()));
            if (onlyUnread && inbox.unseen.isEmpty()) text("Δεν υπάρχουν αδιάβαστες ειδοποιήσεις σε αυτή τη σελίδα.");
            else if (inbox.visible.isEmpty()) text("Δεν υπάρχουν ειδοποιήσεις σε αυτή τη σελίδα.");
            for (ClubAnnouncements.Notice item:inbox.visible) {
                if (onlyUnread && !inbox.unseen.contains(item.id)) continue;
                TextView meta=label(ClubAgenda.label(item.owner)+" · "+item.name+" · "+item.dateLabel,16,MUTED,false);
                Button entry=button((inbox.unseen.contains(item.id) ? "Νέα · " : "")+item.title,
                    () -> openAlert(inbox,item,onlyUnread,search.query()));
                search.add(item::matches,meta,entry);
            }
            search.start();
            if (offset>0) button("Νεότερες",() -> alerts(offset-30,onlyUnread,search.query()));
            if (inbox.next>0) button("Παλαιότερες",() -> alerts(inbox.next,onlyUnread,search.query()));
        }
        button("Όλες οι ανακοινώσεις",() -> notices(0));
    }
    private void openAlert(ClubDay.Inbox inbox,ClubAnnouncements.Notice item,boolean onlyUnread,String query) {
        if (!item.alert || !inbox.visible.contains(item)) return;
        page("Ειδοποίηση");
        returnToParent=() -> alerts(inbox.offset,onlyUnread,query);
        button("Επιστροφή στις ειδοποιήσεις",returnToParent);
        clubRequest(item.path(),null,r -> {
            JSONArray rows=array(r,"announcements");
            if (rows.length()!=1 || rows.optJSONObject(0)==null) throw new SecurityException();
            String body=item.fullText(1,r.has("next_offset") && r.isNull("next_offset"),rows.optJSONObject(0)::opt);
            title(item.title);
            accent(ClubAgenda.label(item.owner)+" · "+item.name);
            text(item.dateLabel);
            text(inbox.unseen.contains(item.id) ? "Αδιάβαστη · Η κατάσταση αλλάζει μόνο με σήμανση." : "Αναγνωσμένη");
            text(body);
            if (inbox.unseen.contains(item.id)) primary("Σήμανση ως αναγνωσμένη",() -> {
                section("Ειδοποιήσεις",Route.ALERTS);
                button("Ανανέωση",() -> alerts(inbox.offset,onlyUnread,query));
                clubRequest(item.seenPath(),object(),ack -> {
                    if (!item.id.equals(ack.opt("announcement_id")) || !Boolean.TRUE.equals(ack.opt("seen")))
                        throw new SecurityException();
                    alerts(inbox.offset,onlyUnread,query);
                });
            });
        });
    }

    private void report(YearMonth month) { report(month,null); }
    private void report(YearMonth month,Runnable back) {
        if (!"coach".equals(role) || !agendaReady()) return;
        YearMonth current=ClubAgenda.current(Clock.systemUTC());
        ClubReportUI.open(this,month.isAfter(current)?current:month,false,0,back);
    }

    void reportMonth(YearMonth month,Runnable changeBack,Runnable changeNext) {
        if (section!=Route.REPORT && section!=Route.OVERSIGHT) return;
        chrome.month(stack,ClubAgenda.monthLabel(month),
                month.getYear()==1 && month.getMonthValue()==1 ? null : ()->{ if (canNavigate()) safe(changeBack); },
                month.isBefore(ClubAgenda.current(Clock.systemUTC())) ? ()->{ if (canNavigate()) safe(changeNext); } : null);
        if ("management".equals(role)) {
            String scope=organizationFilter==null ? management.owner : organizationFilter;
            accent(scope==null ? "Όλος ο σύλλογος" : ClubAgenda.label(scope));
        }
    }

    void reportCalendar(YearMonth month) {
        if (canNavigate() && (section==Route.REPORT || section==Route.OVERSIGHT)) calendar(month,null,0);
    }

    void reportTraining(YearMonth month,Consumer<ClubDay.Report> then) {
        if (section!=Route.REPORT || !"coach".equals(role) || !canNavigate()) return;
        clubRequest("/api/mobile/coach/attendance/stats?month="+month,null,r->
                then.accept(new ClubDay.Report(role,month,fields(r))));
    }

    void reportGames(YearMonth month,int offset,java.util.function.BiConsumer<List<ClubReports.Game>,Integer> then) {
        if (!canNavigate() || !(section==Route.REPORT && "coach".equals(role) ||
                section==Route.OVERSIGHT && "management".equals(role))) return;
        clubRequest(ClubAgenda.path(month,offset),null,page->{
            List<Map<String,Object>> rows=new ArrayList<>();
            for (var item:calendarRows(page,month,null)) rows.add(fields(item));
            var games=ClubReports.games(role,management,organizationFilter,month,rows);
            then.accept(games,ClubReports.next(fields(page),offset));
        });
    }

    void readMatchReport(YearMonth month,int offset,ClubReports.Game shown,Consumer<ClubReports.Review> then) {
        reportGames(month,offset,(games,next)->{
            if (!games.contains(shown)) {
                hint("Ο αγώνας άλλαξε. Επίστρεψε στη λίστα για ανανέωση.");
                return;
            }
            clubRequest(shown.path(),null,reply->then.accept(ClubReports.read(shown,fields(reply))));
        });
    }

    String reportActor() {
        return !SCHOOL && section==Route.OVERSIGHT && "management".equals(role) && canNavigate() &&
                agendaReady() && management!=null && management!=ClubAgenda.Workspace.CHOOSE ? identity : null;
    }
    String reportFilter() { return organizationFilter; }

    void openWindow(YearMonth month,int offset,ClubReports.Review shown,String time,
                    ClubReports.Window proposed,Runnable reload) {
        var game=shown.game();
        String actor=identity,viewer=role,scope=organizationFilter;
        if (SCHOOL || !agendaReady() || !shown.unopened(Instant.now()) ||
                !proposed.equals(ClubReports.Window.propose(game.day(),time,Instant.now()))) return;
        readMatchReport(month,offset,game,fresh->{
            if (!fresh.unopened(Instant.now()) || !shown.host().equals(fresh.host())) {
                hint("Το χρονικό όριο άλλαξε. Ανανέωσε τις αναφορές."); return;
            }
            String base=game.path().substring(0,game.path().length()-"matchday/staff".length());
            clubRequest(base+"workspace",null,raw->{
                var sheet=new ClubMatch(fields(raw),game.id(),game.owner(),game.day().toString(),viewer);
                if (!canNavigate() || !agendaReady() || !actor.equals(identity) || !viewer.equals(role) ||
                        !Objects.equals(scope,organizationFilter) || !fresh.host().equals(sheet.host) ||
                        sheet.stale || !sheet.confirmed || !sheet.completed || sheet.present.isEmpty() ||
                        !proposed.equals(ClubReports.Window.propose(game.day(),time,Instant.now()))) {
                    hint("Έλεγξε ξανά την ώρα λήξης και τις παρουσίες του αγώνα."); return;
                }
                clubRequest(base+"matchday/open",object("finished_at",proposed.finished().toString()),receipt->{
                    if (!proposed.accepts(game,fields(receipt))) {
                        hint("Δεν επιβεβαιώθηκε το χρονικό όριο. Ανανέωσε τις αναφορές.");return;
                    }
                    reload.run();
                });
            });
        });
    }

    /** A fresh calendar and staff read precede an individual decision. */
    void decideReport(YearMonth month,int offset,ClubReports.Game game,ClubReports.Decision decision,
                      Consumer<ClubReports.Review> success) {
        String actor=reportActor();
        if (actor==null || !management.allows(game.owner()) ||
                organizationFilter!=null && !organizationFilter.equals(game.owner()) ||
                !decision.begin(actor,organizationFilter,game)) return;
        readMatchReport(month,offset,game,fresh->{
            if (!actor.equals(reportActor())) return;
            JSONObject command;
            try {
                command=new JSONObject(decision.claim(reportActor(),organizationFilter,fresh));
            } catch (RuntimeException changed) {
                hint("Η αναφορά άλλαξε. Ανανέωσε τη λίστα και έλεγξε ξανά τα στοιχεία.");
                return;
            }
            clubRequest(game.path(),command,reply->{
                if (!actor.equals(reportActor())) return;
                ClubReports.Review receipt;
                try {
                    receipt=ClubReports.read(game,fields(reply));
                    if (!decision.accept(reportActor(),organizationFilter,receipt)) {
                        hint("Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τις αναφορές.");
                        return;
                    }
                } catch (RuntimeException unknown) {
                    hint("Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τις αναφορές.");
                    return;
                }
                success.accept(receipt);
            });
        });
    }

    String coachActor() {
        return section==Route.PLAYERS && "coach".equals(role) && agendaReady() &&
                bearer!=null && !identity.isEmpty() && !recheck ? identity : null;
    }
    void coachRequest(String path,JSONObject command,Consumer<JSONObject> consume) {
        if (coachActor()==null || !canNavigate() || !ClubCoachFeedback.allowed(path,command!=null)) return;
        clubRequest(path,command,consume);
    }

    private void awards(PlayerOption profile,int offset,ClubAwards acknowledging) {
        boolean parent="parent".equals(role);
        Route route=parent ? Route.CHILDREN : Route.TEAM;
        Child player=profile.child();
        if (SCHOOL || section!=route || !canNavigate() || !agendaReady() || !ClubAgenda.member(role) ||
                parent && (!player.equals(familyChoice) || acknowledging!=null)) return;
        String path=ClubAwards.path(offset);
        Runnable header=()->{
            section("",route);
            returnTo(()->roleHub(route));
            ClubDirectory.heading(this,"Διακρίσεις");
            accent(profile.label()+" · "+ClubAgenda.label(player.organization()));
        };
        header.run();
        button("Ανανέωση",()->awards(profile,offset,null));
        if (offset>0) button("Πίσω στη συλλογή",()->awards(profile,0,null));
        YearMonth month=ClubAgenda.current(Clock.systemUTC());
        String selected=parent?player.id():null;
        clubRequest(calendarPath(month,selected,0),null,page->{
            calendarRows(page,month,selected);
            if (!profile.equals(roster(page,parent?player:null).selected()) || parent && !player.equals(familyChoice)) {
                hint("Η επιλογή παίκτη άλλαξε. Επίστρεψε στο προφίλ.");return;
            }
            clubRequest(path,null,raw->{
                if (parent && !player.equals(familyChoice)) return;
                ClubAwards fresh=new ClubAwards(identity,role,player.id(),player.organization(),offset,fields(raw));
                if (acknowledging==null) {
                    ClubAwardsUI.show(this,fresh,offset>0,header,next->awards(profile,next,null),()->awards(profile,0,fresh));
                    return;
                }
                List<String> keys;
                try { keys=acknowledging.acknowledge(fresh); }
                catch (SecurityException changed) { hint("Οι διακρίσεις άλλαξαν. Ανανέωσε τη συλλογή.");return; }
                clubRequest(ClubAwards.BASE+"/acknowledge",object("keys",new JSONArray(keys)),reply->{
                    if (fresh.accepts(fields(reply))) awards(profile,0,null);
                    else hint("Ανανέωσε τη συλλογή για έλεγχο.");
                });
            });
        });
    }

    private void coachingNotes(PlayerOption profile,int offset) {
        boolean parent="parent".equals(role);
        Route route=parent ? Route.CHILDREN : Route.TEAM;
        Child player=profile.child();
        if (section!=route || !canNavigate() || !agendaReady() || !ClubAgenda.member(role)
                || parent && !player.equals(familyChoice)) return;
        String path=ClubReports.notesPath(role,player.id(),player.organization(),offset);
        section("",route);
        returnTo(()->roleHub(route));
        ClubDirectory.heading(this,parent ? "Αναφορές προπονητή" : "Μηνύματα προπονητή");
        accent(profile.label()+" · "+ClubAgenda.label(player.organization()));
        Button retry=button("Ανανέωση",()->coachingNotes(profile,offset));
        YearMonth month=ClubAgenda.current(Clock.systemUTC());
        String selected=parent?player.id():null;
        // A sibling selection or changed link invalidates the note request, even on refresh.
        clubRequest(calendarPath(month,selected,0),null,page->{
            calendarRows(page,month,selected);
            var active=roster(page,parent?player:null).selected();
            if (!profile.equals(active) || parent && !player.equals(familyChoice)) {
                hint("Η επιλογή παίκτη άλλαξε. Επίστρεψε στο προφίλ.");
                return;
            }
            clubRequest(path,null,reply->{
                if (parent && !player.equals(familyChoice)) return;
                var notes=ClubReports.notes(role,player.id(),player.organization(),offset,fields(reply));
                retry.setVisibility(View.GONE);
                ClubReportUI.notes(this,notes,parent,offset,next->coachingNotes(profile,next));
            });
        });
    }


    private static String attendanceCount(Set<String> selected, int squadSize) {
        return String.format(Locale.ROOT,"Παρόντες · %d / %d",selected.size(),squadSize);
    }
    /** A detail page stays bound to its calendar row, signed-in actor and selected child. */
    private final class FieldSession {
        final JSONObject event;
        final YearMonth month;
        final int offset;
        final String actor=identity,viewer=role,child=calendarChild(),filter=organizationFilter;
        final Child choice=familyChoice;
        final String id,owner,kind,title,date,base,player;
        final Runnable back;
        final ClubMatch sheet;
        final boolean training;

        FieldSession(JSONObject item,YearMonth month,int offset,String player,ClubMatch sheet,Runnable back) {
            event=item;
            this.month=month;
            this.offset=offset;
            this.player=player;
            this.sheet=sheet;
            this.back=back;
            id=require(item,"id");
            owner=require(item,"organization_id");
            kind=require(item,"kind");
            title=require(item,"title");
            date=require(item,"date");
            training="training".equals(kind);
            if (!ClubAgenda.known(owner) || item.optBoolean("is_cancelled",true) ||
                    (!training && !"match".equals(kind)) || !YearMonth.from(LocalDate.parse(date)).equals(month) ||
                    id.length()>128 || !id.equals(id.trim()) || id.equals(".") || id.contains("..") ||
                    id.contains("/") || id.contains("\\") || id.chars().anyMatch(Character::isISOControl))
                throw new SecurityException();
            if (player!=null) {
                if (!ClubAgenda.member(viewer) || !ClubDay.finished(kind,value(item,"status")) || sheet!=null ||
                        "parent".equals(viewer) && (choice==null || !choice.matches(player,owner))) throw new SecurityException();
            } else if (!"coach".equals(viewer) || !ClubAgenda.ACADEMY.equals(owner) ||
                    (training ? sheet!=null : !ClubRotation.eligible(sheet) || !id.equals(sheet.id) ||
                            !owner.equals(sheet.owner) || !date.equals(sheet.date))) throw new SecurityException();
            base="/api/mobile/calendar/"+kind+"/"+Uri.encode(id)+"/";
        }
        boolean current() {
            return !SCHOOL && canNavigate() && agendaReady() && viewer.equals(role) && actor.equals(identity) &&
                    Objects.equals(filter,organizationFilter) && Objects.equals(choice,familyChoice);
        }
        boolean today() { return date.equals(ClubDay.today(Clock.systemUTC()).toString()); }
        void loading(Runnable refresh) {
            section("",Route.CALENDAR);
            returnTo(back);
            text(title);
            button("Ανανέωση",refresh);
        }
        void changed() { hint("Η δραστηριότητα άλλαξε. Έλεγξε ξανά το πρόγραμμα."); }
        void uncertain() { hint("Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τα στοιχεία."); }

        void verify(Runnable next) {
            if (!current()) return;
            clubRequest(calendarPath(month,child,offset),null,page->{
                if (!current()) return;
                List<JSONObject> items=calendarRows(page,month,child);
                if (player!=null && (!player.equals(nullableId(page,"selected_player_id")) ||
                        !owner.equals(nullableId(page,"organization_id")))) { changed(); return; }
                int matches=0;
                for (var row:items) {
                    if (!id.equals(value(row,"id")) || !kind.equals(value(row,"kind"))) continue;
                    if (!owner.equals(value(row,"organization_id")) || row.optBoolean("is_cancelled",true) ||
                            !date.equals(value(row,"date")) || !title.equals(value(row,"title")) ||
                            !value(event,"start_time").equals(value(row,"start_time")) ||
                            !value(event,"end_date").equals(value(row,"end_date")) ||
                            !value(event,"status").equals(value(row,"status")) ||
                            Arrays.asList("cancelled","canceled","postponed","abandoned").contains(
                                    value(row,"status").trim().toLowerCase(Locale.ROOT))) { changed(); return; }
                    matches++;
                }
                if (matches!=1 || training && !today()) { changed(); return; }
                if (sheet==null) { next.run(); return; }
                clubRequest(base+"workspace",null,data->{
                    if (current() && sheet.sameSheet(new ClubMatch(fields(data),id,owner,date,viewer))) next.run();
                    else changed();
                });
            });
        }

        ClubParticipation readMember(JSONObject page) {
            return new ClubParticipation(actor,viewer,id,owner,player,date,fields(page));
        }
        void member() {
            if (!current() || player==null) return;
            loading(this::member);
            verify(()->clubRequest(base+"matchday",null,page->{
                if (!current()) return;
                if (!page.has("open") && !page.has("closes_at")) {
                    for (String line:ClubDay.recap(viewer,id,owner,player,fields(page))) text(line);
                    return;
                }
                try { display(readMember(page)); }
                catch (RuntimeException unavailable) { hint("Δεν βρέθηκε διαθέσιμη αναφορά για τον επιλεγμένο παίκτη."); }
            }));
        }
        void display(ClubParticipation shown) {
            ClubParticipationUI.open(MemberActivity.this,shown,title,back,this::member,edit->{
                if (!current() || !edit.begin(actor,shown)) return;
                loading(this::member);
                verify(()->clubRequest(base+"matchday",null,raw->{
                    if (!current()) return;
                    JSONObject body;
                    try { body=new JSONObject(edit.claim(actor,readMember(raw))); }
                    catch (RuntimeException stale) { changed();return; }
                    clubRequest(base+"matchday",body,reply->{
                        if (!current()) return;
                        ClubParticipation saved;
                        try { saved=readMember(reply); } catch (RuntimeException invalid) { uncertain();return; }
                        if (!edit.accept(actor,saved)) { uncertain();return; }
                        display(saved);
                        hint("vote".equals(edit.action)?"Η ψήφος καταχωρίστηκε.":"Η αναφορά υποβλήθηκε για έλεγχο.");
                    });
                }));
            });
        }

        void plan() {
            if (!current() || !training) return;
            loading(this::plan);
            verify(()->readPlan(this::showPlan));
        }
        void readPlan(Consumer<ClubTraining> next) {
            clubRequest(base+"training-clock",object("action","read"),page->{
                if (!current() || !today()) return;
                ClubTraining clock;
                try { clock=new ClubTraining(fields(page),SystemClock.elapsedRealtime()); }
                catch (RuntimeException invalid) { hint("Δεν υπάρχει διαθέσιμο πλάνο για αυτή την προπόνηση.");return; }
                next.accept(clock);
            });
        }
        void showPlan(ClubTraining shown) {
            ClubTrainingUI.show(MemberActivity.this,title,shown,back,this::plan,this::watch,action->{
                if (!current() || !today()) return;
                loading(this::plan);
                verify(()->readPlan(fresh->{
                    JSONObject body;
                    try { body=new JSONObject(shown.command(fresh,action)); }
                    catch (SecurityException stale) {
                        showPlan(fresh);
                        hint("Το χρονόμετρο άλλαξε. Έλεγξε την τρέχουσα άσκηση.");
                        return;
                    }
                    clubRequest(base+"training-clock",body,reply->{
                        if (!current()) return;
                        ClubTraining result;
                        try { result=new ClubTraining(fields(reply),SystemClock.elapsedRealtime()); }
                        catch (RuntimeException invalid) { uncertain();return; }
                        if (!fresh.accepts(result,action)) { uncertain();return; }
                        showPlan(result);
                    });
                }));
            });
        }

        String watchPath() { return base+(training?"training-watch":"rotation-watch"); }
        void readWatch(java.util.function.BiConsumer<ClubTraining.Watch,Boolean> next) {
            Consumer<Boolean> status=available->clubRequest(watchPath(),object("action","status"),reply->{
                if (!current()) return;
                ClubTraining.Watch link;
                try { link=new ClubTraining.Watch(fields(reply)); }
                catch (RuntimeException invalid) { uncertain();return; }
                next.accept(link,available && today());
            });
            if (training) readPlan(clock->status.accept(!"finished".equals(clock.status)));
            else status.accept(!sheet.completed && "selected".equals(sheet.state));
        }
        void watch() {
            if (!current() || player!=null) return;
            loading(this::watch);
            if (training) returnTo(this::plan);
            verify(()->readWatch(this::showWatch));
        }
        void showWatch(ClubTraining.Watch shown,boolean canPair) {
            ClubTrainingUI.watch(MemberActivity.this,title,training,shown,canPair,training?this::plan:back,this::watch,
                    (action,code)->{
                if (!current() || "pair".equals(action) && !canPair) return;
                loading(this::watch);
                if (training) returnTo(this::plan);
                verify(()->readWatch((latest,available)->{
                    JSONObject body;
                    try { body=new JSONObject(shown.command(latest,action,code,available)); }
                    catch (SecurityException stale) { hint("Η σύνδεση άλλαξε. Ανανέωσε την κατάσταση.");return; }
                    clubRequest(watchPath(),body,reply->{
                        if (!current()) return;
                        ClubTraining.Watch saved;
                        try { saved=new ClubTraining.Watch(fields(reply)); }
                        catch (RuntimeException invalid) { uncertain();return; }
                        if (!latest.accepts(saved,action)) { uncertain();return; }
                        showWatch(saved,available);
                        hint(saved.paired?"Το ρολόι συνδέθηκε.":"Η σύνδεση ανακλήθηκε.");
                    });
                }));
            });
        }
    }

    private void matchSheet(JSONObject item,YearMonth month,int offset,Filter filter) {
        new MatchFlow(item,month,offset,()->calendar(month,null,offset,filter),false).load();
    }

    void teamStatistics(YearMonth month,int offset,ClubReports.Game game,Runnable back) {
        if (!canNavigate() || !(section==Route.REPORT && "coach".equals(role) ||
                section==Route.OVERSIGHT && "management".equals(role))) return;
        clubRequest(ClubAgenda.path(month,offset),null,page->{
            for (var item:calendarRows(page,month,null)) {
                if ("match".equals(value(item,"kind")) && game.id().equals(value(item,"id")) &&
                        game.owner().equals(value(item,"organization_id")) && game.title().equals(value(item,"title")) &&
                        game.day().toString().equals(value(item,"date")) && !item.optBoolean("is_cancelled",true) &&
                        ClubDay.finished("match",value(item,"status"))) {
                    new MatchFlow(item,month,offset,back,true).load();
                    return;
                }
            }
            hint("Ο αγώνας άλλαξε. Έλεγξε ξανά τη λίστα.");
        });
    }

    /** The path comes from one staff calendar row. The UI never supplies endpoint paths or role selectors. */
    private final class MatchFlow {
        final JSONObject item;
        final YearMonth month;
        final int offset;
        final String id,owner,date,name,path,clockPath,actor=identity,viewer=role,filter=organizationFilter;
        final ClubAgenda.Workspace scope=management;
        final Runnable back;
        final boolean statisticsOnly;

        MatchFlow(JSONObject item,YearMonth month,int offset,Runnable back,boolean statisticsOnly) {
            this.item=item;
            this.month=month;
            this.offset=offset;
            this.back=back;
            this.statisticsOnly=statisticsOnly;
            id=require(item,"id");
            owner=require(item,"organization_id");
            date=require(item,"date");
            name=require(item,"title");
            path=ClubMatch.path(ClubAgenda.responsePath(role,scope,filter,owner,value(item,"kind"),
                    id,item.opt("is_cancelled"),0));
            if (path==null || !YearMonth.from(LocalDate.parse(date)).equals(month)) throw new SecurityException();
            clockPath=path.substring(0,path.length()-"workspace".length())+"rotation-clock";
        }

        boolean current() {
            return !SCHOOL && canNavigate() && agendaReady() && actor.equals(identity) && viewer.equals(role) &&
                    scope==management && Objects.equals(filter,organizationFilter);
        }
        ClubMatch sheet(JSONObject raw) { return new ClubMatch(fields(raw),id,owner,date,viewer); }
        ClubLineup lineup(ClubMatch sheet,JSONObject raw) {
            try { return new ClubLineup(sheet,fields(raw)); }
            catch (RuntimeException unavailable) { return null; } // Legacy attendance remains usable.
        }
        void header(Runnable destination) {
            section("",Route.CALENDAR);
            returnTo(destination);
            text(ClubAgenda.dateLabel(date)+" · "+ClubAgenda.label(owner));
            ClubDirectory.heading(MemberActivity.this,name);
        }
        void loading() {
            header(back);
            button("Ανανέωση αγώνα",this::load);
        }
        void load() {
            if (!current()) return;
            loading();
            clubRequest(path,null,raw->{
                if (!current()) return;
                ClubMatch sheet=sheet(raw);
                show(sheet,lineup(sheet,raw));
            });
        }
        void show(ClubMatch sheet,ClubLineup data) {
            if (!current()) return;
            header(back);
            if (sheet.stale) {
                text("Η σύνθεση άλλαξε. Έλεγξε ξανά την αποστολή.");
            } else if (statisticsOnly) {
                if (sheet.completed && data!=null) edit(data,true);
                else text("Τα στατιστικά αποστολής δεν είναι διαθέσιμα.");
                if (sheet.completed && data!=null) return;
            } else {
                if (!sheet.completed && !value(item,"start_time").isEmpty())
                    chrome.times(stack,value(item,"arrival_time"),value(item,"start_time"));
                if (!sheet.completed && !value(item,"location").isEmpty()) text(value(item,"location"));
                if (sheet.completed) accent("Μετά τον αγώνα");
                LinearLayout rows=ClubDirectory.column(MemberActivity.this);
                illustration(rows);
                String format=sheet.format>0 ? sheet.format+" × "+sheet.format+" · "+sheet.duration+" λεπτά"
                        : ClubAgenda.label(owner);
                if (sheet.completed) {
                    if (data!=null && !sheet.squad.isEmpty()) {
                        String status=switch(sheet.state) {
                            case "submitted" -> "Προς έλεγχο";
                            case "approved" -> "Εγκρίθηκαν";
                            case "rejected" -> "Για διόρθωση";
                            case "draft" -> "Προσχέδιο";
                            default -> "coach".equals(viewer)?"Καταχώριση ανά παίκτη":"Αναμένεται υποβολή";
                        };
                        row(rows,"coach".equals(viewer)?"Στατιστικά αποστολής":"Έλεγχος στατιστικών",
                                status,R.drawable.member_report,()->edit(data,true));
                    }
                    var game=new ClubReports.Game(id,owner,name,LocalDate.parse(date));
                    row(rows,"Ατομικές αναφορές","Από παίκτες και γονείς",R.drawable.member_players,
                            ()->ClubReportUI.individual(MemberActivity.this,month,offset,game,this::load));
                }
                if (data!=null)
                    row(rows,"Αποστολή και αρχική ομάδα",format+("draft".equals(sheet.state)?" · Προσχέδιο":""),
                            R.drawable.member_shirt,()->edit(data,false));
                else label(rows,"Η πλήρης αποστολή δεν είναι διαθέσιμη.",15,MUTED,false);
                if (!sheet.squad.isEmpty()) {
                    boolean editable=sheet.canEdit(Clock.systemUTC());
                    String caption=sheet.confirmed ? sheet.present.size()+" από "+sheet.squad.size()+" στο γήπεδο" :
                            editable?"Έλεγχος πριν από την έναρξη":sheet.squad.size()+" παίκτες στην αποστολή";
                    row(rows,editable||sheet.confirmed?"Παρουσίες στο γήπεδο":"Κατάσταση παικτών",caption,
                            R.drawable.member_today,()->attendance(sheet));
                }
                if (sheet.ambiguousSquad) text("Υπάρχουν παίκτες με ίδιο όνομα χωρίς διακριτό αριθμό. Ζήτησε από τη Διοίκηση να ελέγξει τα στοιχεία τους.");
                else if (!sheet.completed && "coach".equals(viewer) && ClubAgenda.ACADEMY.equals(owner)) {
                    if (ClubRotation.eligible(sheet)) row(rows,"Χρονόμετρο αλλαγών",format,R.drawable.member_alerts,
                            ()->clock(sheet,data));
                    else text("Το χρονόμετρο ανοίγει μετά την επιβεβαίωση παρουσιών.");
                }
                LocalDate now=ClubDay.today(Clock.systemUTC());
                if (ClubRotation.eligible(sheet) && (date.equals(now.toString()) ||
                        sheet.completed && date.equals(now.minusDays(1).toString())))
                    row(rows,"Ρολόι προπονητή","Σύνδεση για τον αγώνα",R.drawable.member_alerts,
                            ()->new FieldSession(item,month,offset,null,sheet,this::load).watch());
            }
            button("Ανανέωση αγώνα",this::load);
        }
        void row(LinearLayout list,String title,String caption,int icon,Runnable action) {
            ClubDirectory.row(MemberActivity.this,list,title,caption,icon,action);
        }

        void fresh(ClubMatch before,Consumer<JSONObject> verified) {
            loading();
            clubRequest(ClubAgenda.path(month,offset),null,page->{
                if (!current()) return;
                for (var latest:calendarRows(page,month,null)) {
                    if (!"match".equals(value(latest,"kind")) || !owner.equals(value(latest,"organization_id")) ||
                            !id.equals(value(latest,"id")) || !date.equals(value(latest,"date")) ||
                            !name.equals(value(latest,"title")) || latest.optBoolean("is_cancelled",true) ||
                            !value(item,"start_time").equals(value(latest,"start_time")) ||
                            !value(item,"status").equals(value(latest,"status")) ||
                            Arrays.asList("postponed","abandoned","cancelled","canceled")
                                .contains(value(latest,"status").toLowerCase(Locale.ROOT))) continue;
                    clubRequest(path,null,raw->{
                        if (current() && before.sameSheet(sheet(raw))) verified.accept(raw);
                        else hint("Η αποστολή άλλαξε. Ανανέωσε τα στοιχεία του αγώνα.");
                    });
                    return;
                }
                hint("Ο αγώνας άλλαξε. Έλεγξε ξανά το πρόγραμμα.");
            });
        }

        void edit(ClubLineup data,boolean stats) {
            if (!current()) return;
            ClubLineupUI.open(MemberActivity.this,data,actor,name,stats,statisticsOnly?back:this::load,change->{
                if (!current() || !change.begin(actor,data)) return;
                fresh(data.sheet,raw->{
                    JSONObject body;
                    try {
                        var command=change.claim(actor,lineup(sheet(raw),raw));
                        // Android JSONObject.put drops Java null. The squad API requires an explicit null position.
                        body=new JSONObject(command);
                        if (command.containsKey("squad")) {
                            JSONArray picks=body.getJSONArray("squad");
                            for (int i=0;i<picks.length();i++) {
                                JSONObject row=picks.getJSONObject(i);
                                if (row.isNull("position")) row.put("position",JSONObject.NULL);
                            }
                        }
                    } catch (JSONException | RuntimeException changed) {
                        hint("Τα στοιχεία άλλαξαν. Έλεγξε ξανά την αποστολή.");
                        return;
                    }
                    clubRequest(path,body,response->{
                        if (!current()) return;
                        var saved=sheet(response);
                        var next=lineup(saved,response);
                        if (next==null || !change.accept(actor,next)) { uncertain(); return; }
                        show(saved,next);
                        hint(switch(change.action) {
                            case "save_squad" -> "Το προσχέδιο αποθηκεύτηκε.";
                            case "select_squad" -> "Η αποστολή επιβεβαιώθηκε.";
                            case "submit_statistics" -> "Τα στατιστικά στάλθηκαν για έλεγχο.";
                            case "approve" -> "Τα στατιστικά εγκρίθηκαν. Δεν έγινε δημόσια ανάρτηση.";
                            default -> "Τα στατιστικά επιστράφηκαν για διόρθωση.";
                        });
                    });
                });
            });
        }
        void uncertain() { hint("Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τον αγώνα."); }

        void clock(ClubMatch sheet,ClubLineup data) {
            if (!current() || !ClubRotation.eligible(sheet)) return;
            loading();
            readClock(sheet,value->showClock(value,data));
        }
        void readClock(ClubMatch sheet,Consumer<ClubRotation> then) {
            clubRequest(clockPath,object("action","read"),reply->{
                if (!current()) return;
                ClubRotation result;
                try { result=new ClubRotation(sheet,fields(reply),SystemClock.elapsedRealtime()); }
                catch (RuntimeException invalid) { uncertain(); return; }
                then.accept(result);
            });
        }
        void showClock(ClubRotation shown,ClubLineup data) {
            ClubRotationUI.show(MemberActivity.this,name,shown,data,this::load,()->clock(shown.sheet,data),action->{
                if (!current() || !shown.allows(action,shown.seconds(SystemClock.elapsedRealtime()),
                        LocalDate.now(ZoneId.of("Asia/Nicosia")))) return;
                fresh(shown.sheet,raw->readClock(sheet(raw),latest->{
                    JSONObject body;
                    try { body=new JSONObject(shown.command(latest,action,LocalDate.now(ZoneId.of("Asia/Nicosia")))); }
                    catch (SecurityException changed) {
                        hint("Το χρονόμετρο άλλαξε. Ανανέωσε για να δεις την τρέχουσα φάση.");
                        return;
                    }
                    clubRequest(clockPath,body,response->{
                        if (!current()) return;
                        ClubRotation saved;
                        try { saved=new ClubRotation(shown.sheet,fields(response),SystemClock.elapsedRealtime()); }
                        catch (RuntimeException invalid) { uncertain(); return; }
                        if (!latest.accepts(saved,action)) { uncertain(); return; }
                        if ("finish".equals(action)) {
                            clubRequest(ClubAgenda.path(month,offset),null,page->{
                                for (var updated:calendarRows(page,month,null)) {
                                    if (id.equals(value(updated,"id")) && owner.equals(value(updated,"organization_id")) &&
                                            date.equals(value(updated,"date")) && !updated.optBoolean("is_cancelled",true) &&
                                            ClubDay.finished(value(updated,"kind"),value(updated,"status"))) {
                                        new MatchFlow(updated,month,offset,back,false).load();
                                        return;
                                    }
                                }
                                hint("Ο αγώνας έληξε. Ανανέωσε το πρόγραμμα για τις αναφορές.");
                            });
                        } else showClock(saved,data);
                    });
                }));
            });
        }

        void attendance(ClubMatch sheet) {
            if (!current()) return;
            header(this::load);
            var ui=MemberActivity.this;
            if (!sheet.canEdit(Clock.systemUTC())) { confirmedSquad(sheet); return; }
            Set<String> selected=new LinkedHashSet<>();
            text("Επίλεξε μόνο όσους βρίσκονται στο γήπεδο. Έλεγξε την επιλογή πριν την οριστική καταχώριση.");
            TextView counter=label(attendanceCount(selected,sheet.squad.size()),18,ACCENT,true);
            counter.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
            InboxSearch search=new InboxSearch("","Αναζήτηση παίκτη ή αριθμού");
            List<CheckBox> boxes=new ArrayList<>();
            for (ClubMatch.Player player:sheet.squad) {
                CheckBox box=new CheckBox(ui);
                box.setText(player.label()); box.setTextSize(17); box.setTextColor(PAPER);
                box.setMinHeight(dp(52)); box.setSaveEnabled(false);
                box.setButtonTintList(android.content.res.ColorStateList.valueOf(ACCENT));
                boxes.add(box);
                search.add(player::matches,box);
                stack.addView(box,-1,-2);
            }
            search.start();
            Button save=action("Έλεγχος παρουσιών",() -> {
                TextView origin=message;
                ClubMatch.Review review=sheet.review(selected,identity,revision,Clock.systemUTC());
                if (review==null) { hint("Ανανέωσε την αποστολή πριν συνεχίσεις."); return; }
                Set<String> ids=review.ids;
                showClubDialog(new AlertDialog.Builder(ui).setTitle("Οριστική καταχώριση")
                    .setMessage(name+" · "+ClubAgenda.dateLabel(date)+"\n\n"+review.summary)
                    .setNegativeButton("Ακύρωση",null)
                    .setPositiveButton("Καταχώριση",(d,n)->safe(()->{
                        if (clubDialog!=d || origin!=message || busy || recheck || !foreground ||
                                !agendaReady() || bearer==null || !role.equals("coach")) return;
                        if (!review.current(sheet,selected,identity,revision,Clock.systemUTC())) {
                            hint("Ανανέωσε την αποστολή πριν συνεχίσεις."); return;
                        }
                        if (!current()) return;
                        fresh(sheet,raw->{
                            if (!sheet.canEdit(Clock.systemUTC())) { hint("Η καταχώριση παρουσιών έκλεισε.");return; }
                            JSONObject command=new JSONObject(sheet.command(ids,Clock.systemUTC()));
                            clubRequest(path,command,reply->{
                                var saved=sheet(reply);
                                if (!current() || !sheet.accepts(saved,ids)) { uncertain(); return; }
                                show(saved,lineup(saved,reply));
                                hint("Οι παρουσίες καταχωρίστηκαν.");
                            });
                        });
                    })));
            },true);
            save.setEnabled(false); save.setAlpha(.55f);
            for (int i=0;i<boxes.size();i++) {
                String player=sheet.squad.get(i).id;
                boxes.get(i).setOnCheckedChangeListener((box,on)->{
                    if (on) selected.add(player); else selected.remove(player);
                    counter.setText(attendanceCount(selected,sheet.squad.size()));
                    save.setEnabled(!selected.isEmpty()); save.setAlpha(selected.isEmpty() ? .55f : 1f);
                });
            }
        }
    }

    private void confirmedSquad(ClubMatch sheet) {
        if (sheet.ambiguousSquad) text("Μόνο προβολή. Χρειάζονται διαφορετικοί αριθμοί για τους παίκτες με το ίδιο όνομα.");
        title(sheet.confirmed ? "Παρόντες · "+sheet.present.size()+" / "+sheet.squad.size() :
                "Προβολή αποστολής · "+sheet.squad.size()+" παίκτες");
        for (ClubMatch.Player player:sheet.squad)
            text(player.label()+" · "+(sheet.confirmed ? (sheet.present.contains(player.id) ? "Παρών" : "Απών") :
                    (player.starter ? "Βασικός" : "Αναπληρωματικός")));
    }

    private void finance(String child) { finance(child,ClubFinance.Filter.ALL); }
    private void finance(String child,ClubFinance.Filter filter) { finance(child,filter,null,null); }

    private void finance(String child,ClubFinance.Filter filter,ReceiptChoice ticket,Uri destination) {
        if (!"parent".equals(role) || !agendaReady() || busy || recheck) return;
        section("Οικονομικά",Route.FINANCE);
        financeChild=child;
        if (child!=null && familyChoice!=null && child.equals(familyChoice.id()) && !familyChoice.academy()) {
            unavailableFees(filter);
            return;
        }
        button("Ανανέωση",() -> finance(child,filter));
        clubRequest(ClubFinance.FAMILY,null,family -> {
            Map<String,String> labels=ClubFinance.family(role,fields(family));
            if (child!=null && !labels.containsKey(child)) {
                if (ticket!=null) throw new SecurityException();
                unavailableFees(filter);
                return;
            }
            clubRequest(ClubFinance.FEES,null,response -> {
                ClubFinance wallet=new ClubFinance(role,labels,fields(response));
                if (ticket==null && child!=null) familyChoice=new Child(child,ClubAgenda.ACADEMY);
                walletView(wallet,child,filter);
                if (ticket!=null && destination!=null && ticket.actor.equals(identity))
                    download(wallet.verifiedReceipt(child,ticket.child,ticket.fee),destination);
            });
        });
    }

    private void unavailableFees(ClubFinance.Filter filter) {
        title("Χρεώσεις Ακαδημίας");
        text("Δεν επιβεβαιώθηκε το επιλεγμένο παιδί στην Ακαδημία. Μπορείς να επιλέξεις άλλο παιδί από την αρχική.");
        primary("Επιλογή παιδιού",this::home);
        button("Όλα τα παιδιά της Ακαδημίας",()->finance(null,filter));
    }

    private void walletView(ClubFinance wallet,String child,ClubFinance.Filter filter) {
        java.time.LocalDate day=ClubDay.today(Clock.systemUTC());
        long due=wallet.items(child,ClubFinance.Bucket.DUE,day).stream().mapToLong(f->f.cents).sum();
        String subject=child==null ? "Όλα τα παιδιά" : wallet.labels.get(child);
        LinearLayout totals=feature("Για πληρωμή έως "+day.format(java.time.format.DateTimeFormatter.ofPattern("dd/MM/yyyy",Locale.ROOT)),
                wallet.fees.size()==100 && due==0 ? "Μη επιβεβαιωμένο" : ClubFinance.money(due));
        if (wallet.fees.size()==100) text("Τα ποσά αφορούν μόνο τις 100 πιο πρόσφατες χρεώσεις της οικογένειας.");
        if (wallet.labels.size()>1 || child!=null) {
            action(totals,subject+" · Αλλαγή",() -> {
                List<String> ids=new ArrayList<>(wallet.labels.keySet());
                List<String> names=new ArrayList<>(wallet.labels.values());
                names.add(0,"Όλα τα παιδιά");
                TextView origin=message;
                showClubDialog(new AlertDialog.Builder(this).setTitle("Επιλογή παιδιού").setItems(names.toArray(new String[0]),
                    (d,i) -> { if (clubDialog==d && !recheck && message==origin) finance(i==0 ? null : ids.get(i-1),filter); }));
            },false);
        } else label(totals,wallet.labels.isEmpty() ? subject : wallet.labels.values().iterator().next(),16,PAPER,true);
        listFilter("Προβολή χρεώσεων",ClubFinance.Filter.values(),filter,
            option -> option.label+" ("+wallet.countFees(child,option,day)+")",option -> {
                if (!"parent".equals(role) || !agendaReady()) return;
                section("Οικονομικά",Route.FINANCE);
                financeChild=child;
                button("Ανανέωση",() -> finance(child,option));
                walletView(wallet,child,option);
            });
        boolean empty=true;
        for (ClubFinance.Bucket bucket:ClubFinance.Bucket.values()) {
            if (!filter.includes(bucket)) continue;
            List<ClubFinance.Fee> list=wallet.items(child,bucket,day);
            if (list.isEmpty()) continue;
            empty=false;
            accent(bucket.label+" · "+ClubFinance.money(list.stream().mapToLong(f->f.cents).sum()));
            for (ClubFinance.Fee fee:list) {
                String label=wallet.labels.get(fee.child)+" · "+ClubAgenda.monthLabel(fee.month);
                LinearLayout item=card();
                label(item,label,17,PAPER,true).setAccessibilityHeading(true);
                label(item,ClubFinance.money(fee.cents)+" · Προθεσμία "+fee.date(),15,MUTED,false);
                if (bucket==ClubFinance.Bucket.PAID)
                    action(item,"Αποθήκευση απόδειξης PDF",() -> chooseDocument(child,fee,filter),false)
                        .setContentDescription("Αποθήκευση απόδειξης PDF · "+label);
            }
        }
        if (empty) text(filter==ClubFinance.Filter.RECEIPTS ? "Δεν υπάρχουν αποδείξεις στην τρέχουσα προβολή." :
            "Δεν υπάρχουν χρεώσεις στην τρέχουσα προβολή.");
    }

    // Only the selection coordinates survive a document picker. There are no PDF
    // bytes to retain, and returning requires a new identity, family and payer read.
    private static final int SAVE_RECEIPT=2601;
    private static final class ReceiptChoice {
        final String actor,selected,child,fee;
        final int request;
        final ClubFinance.Filter filter;
        ReceiptChoice(String actor,String selected,ClubFinance.Fee fee,int request,ClubFinance.Filter filter) {
            this.filter=filter;
            this.actor=actor; this.selected=selected; this.child=fee.child; this.fee=fee.id; this.request=request;
        }
    }
    private ReceiptChoice choice;
    private Uri receiptDestination;
    private volatile int exportVersion;
    private void chooseDocument(String selected,ClubFinance.Fee fee,ClubFinance.Filter filter) {
        if (!agendaReady() || !"parent".equals(role) || choice!=null || busy || recheck) return;
        choice=new ReceiptChoice(identity,selected,fee,revision,filter);
        receiptDestination=null;
        try {
            startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                    .setType("application/pdf").putExtra(Intent.EXTRA_TITLE,"Receipt.pdf"),SAVE_RECEIPT);
        } catch (ActivityNotFoundException e) {
            choice=null;
            hint("Δεν βρέθηκε εφαρμογή για την αποθήκευση PDF.");
        }
    }
    @Override protected void onActivityResult(int requestCode,int status,Intent data) {
        super.onActivityResult(requestCode,status,data);
        if (requestCode==SAVE_RECEIPT && choice!=null && status==RESULT_OK && data!=null &&
                data.getData()!=null && "content".equals(data.getData().getScheme())) receiptDestination=data.getData();
    }
    private void returnedFromPicker() {
        ReceiptChoice ticket=choice; Uri destination=receiptDestination;
        choice=null; receiptDestination=null;
        if (ticket==null || ticket.request!=revision || busy || bearer==null || !"parent".equals(role) ||
                !ticket.actor.equals(identity) || deferredLink!=null) {
            if (recheck && !busy) { recheck=false; refresh(); }
            return;
        }
        recheck=false;
        if (destination==null) { finance(ticket.selected,ticket.filter); return; }
        page("Έλεγχος πρόσβασης");
        clubRequest(AUTH+"me",null,r -> {
            if (!ticket.actor.equals(r.opt("id")) || !"parent".equals(r.opt("role")) ||
                    !Boolean.TRUE.equals(r.opt("current_role_available"))) throw new SecurityException();
            finance(ticket.selected,ticket.filter,ticket,destination);
        });
    }
    private void download(ClubFinance.Fee fee,Uri destination) {
        final int at=++revision, version=exportVersion;
        String token=bearer;
        busy=true;
        hint("Προετοιμασία απόδειξης…");
        worker.execute(()->{
            byte[] data=null;
            int code=0;
            try {
                data=MemberApi.receipt(fee,token);
                if (version==exportVersion) {
                    try (java.io.OutputStream stream=getContentResolver().openOutputStream(destination,"w")) {
                        if (stream!=null && version==exportVersion) { stream.write(data); code=200; }
                    }
                }
            } catch (MemberApi.Failure error) { code=error.status; }
              catch (Exception failed) { code=0; }
            finally { if (data!=null) Arrays.fill(data,(byte)0); }
            int result=code;
            runOnUiThread(()->{
                if (revision!=at) return;
                busy=false;
                if (result==401) { clear(); return; }
                if (result==403) { page("Έλεγχος πρόσβασης"); button("Ανανέωση",this::refresh); return; }
                if (recheck || version!=exportVersion) {
                    if (chrome.root.getVisibility()==View.VISIBLE) { recheck=false; refresh(); }
                    return;
                }
                hint(result==200 ? "Η απόδειξη αποθηκεύτηκε." : "Η αποθήκευση δεν ολοκληρώθηκε.");
                if (deferredLink!=null) { String link=deferredLink; deferredLink=null; handleLink(link); }
            });
        });
    }

    private void noticeRead(String path,Consumer<JSONObject> consume) {
        if (!agendaReady() || bearer==null || identity.isEmpty() || recheck || busy ||
                (!onHome && noticeList==null)) return;
        String actor=identity, viewer=role, filter=organizationFilter;
        ClubAgenda.Workspace scope=management;
        TextView origin=message; // page() replaces this even when returning to the same route.
        get(path,r -> {
            if (origin!=message || recheck || bearer==null || !agendaReady() || !actor.equals(identity) ||
                    !viewer.equals(role) || scope!=management || !Objects.equals(filter,organizationFilter)) return;
            consume.accept(r);
        });
    }
    private void notices(int offset) {
        if (!ClubAnnouncements.validOffset(offset)) return;
        if (noticeList!=null) noticeList.collapse();
        clubRequest("/api/mobile/app/announcements?offset="+offset,null,r -> {
            JSONArray notes=array(r,"announcements");
            if (notes.length()>ClubAnnouncements.SIZE || !r.has("next_offset")) throw new SecurityException();
            List<ClubAnnouncements.Notice> rows=new ArrayList<>();
            for (int i=0;i<notes.length();i++) {
                JSONObject item=notes.optJSONObject(i);
                if (item==null) throw new SecurityException();
                rows.add(new ClubAnnouncements.Notice(item::opt));
            }
            ClubAnnouncements archive=new ClubAnnouncements(rows,offset,
                    r.isNull("next_offset") ? null : r.opt("next_offset"),role,management,organizationFilter);
            String query=noticeList==null ? "" : noticeList.query();
            section("Ανακοινώσεις",Route.NEWS);
            noticeList=new NoticeList(archive,query);
        });
    }

    private final class NoticeList {
        final EditText search;
        final TextView count;
        final Button clear;
        final List<NoticeRow> rows=new ArrayList<>();
        NoticeRow expanded;
        int change;
        NoticeList(ClubAnnouncements archive,String query) {
            if (organizationFilter!=null) accent(ClubAgenda.label(organizationFilter));
            text("Σελίδα "+(archive.offset/ClubAnnouncements.SIZE+1)+" · Ώρα Κύπρου");
            button("Ανανέωση",() -> notices(archive.offset));
            search=input("Αναζήτηση σε αυτή τη σελίδα",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            search.setHint("Τίτλος, τμήμα ή προεπισκόπηση");
            search.setHintTextColor(MUTED);
            search.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING |
                    android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH);
            search.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(120)});
            search.setText(query);
            clear=button("Καθαρισμός αναζήτησης",() -> search.setText(""));
            count=label("",15,MUTED,false);
            count.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
            for (ClubAnnouncements.Notice note:archive.visible) rows.add(new NoticeRow(note));
            if (archive.offset>0)
                button("Νεότερες ανακοινώσεις",() -> notices(archive.offset-ClubAnnouncements.SIZE));
            if (archive.next>=0) button("Παλαιότερες ανακοινώσεις",() -> notices(archive.next));
            if (archive.offset>ClubAnnouncements.SIZE) button("Πρώτη σελίδα",() -> notices(0));
            filter();
            search.addTextChangedListener(new android.text.TextWatcher() {
                public void beforeTextChanged(CharSequence s,int start,int length,int after) {}
                public void onTextChanged(CharSequence s,int start,int before,int length) {}
                public void afterTextChanged(android.text.Editable s) { filter(); }
            });
        }
        String query() { return search.getText().toString(); }
        void collapse() {
            change++;
            if (expanded!=null) { expanded.render(null); expanded=null; }
        }
        void filter() {
            collapse();
            String query=query();
            clear.setVisibility(query.isEmpty() ? View.GONE : View.VISIBLE);
            int matches=0;
            for (NoticeRow row:rows) {
                boolean show=row.note.matches(query);
                for (View view:row.views) view.setVisibility(show ? View.VISIBLE : View.GONE);
                if (show) matches++;
            }
            count.setText(rows.isEmpty() ? "Δεν υπάρχουν ανακοινώσεις για την επιλογή σου σε αυτή τη σελίδα." :
                    matches==0 ? "Δεν βρέθηκε ανακοίνωση σε αυτή τη σελίδα." : "Ανακοινώσεις · "+matches);
        }
        private final class NoticeRow {
            final ClubAnnouncements.Notice note;
            final List<View> views=new ArrayList<>();
            final TextView body;
            final Button toggle;
            NoticeRow(ClubAnnouncements.Notice item) {
                note=item;
                views.add(label(ClubAgenda.label(note.owner)+" · "+note.name,16,ACCENT,true));
                views.add(label(note.dateLabel,15,MUTED,false));
                TextView heading=label(note.title,19,PAPER,true);
                heading.setAccessibilityHeading(true);
                views.add(heading);
                body=label(note.preview,16,MUTED,false);
                views.add(body);
                toggle=note.expandable ? button("",this::open) : null;
                if (toggle!=null) { views.add(toggle); render(null); }
            }
            void render(String text) {
                String title=text==null ? "Ολόκληρη η ανακοίνωση" : "Σύμπτυξη";
                toggle.setText(title);
                toggle.setContentDescription(title+" · "+note.title);
                body.setText(text==null ? note.preview : text);
            }
            void open() {
                if (noticeList!=NoticeList.this || !note.matches(query())) return;
                boolean closing=expanded==this;
                collapse();
                if (closing) return;
                int at=change;
                noticeRead(note.path(),r -> {
                    if (noticeList!=NoticeList.this || at!=change || !note.matches(query())) return;
                    JSONArray items=array(r,"announcements");
                    JSONObject detail=items.optJSONObject(0);
                    if (detail==null) throw new SecurityException();
                    String full=note.fullText(items.length(),r.opt("next_offset")==JSONObject.NULL,detail::opt);
                    expanded=this;
                    render(full);
                });
            }
        }
    }

    private String calendarPath(YearMonth month,String child,int offset) {
        return ClubAgenda.path(month,offset)+(child==null ? "" : "&player_id="+Uri.encode(child));
    }
    private void calendar(YearMonth month, String child, int offset) {
        calendar(month,child,offset,Filter.ALL);
    }
    private void calendar(YearMonth month,String child,int offset,Filter filter) {
        calendar(month,child,offset,filter,null);
    }
    private void calendar(YearMonth month,String child,int offset,Filter filter,Child pick) {
        if (!agendaReady() || child!=null && !role.equals("parent")) return;
        Child expected=pick!=null ? pick : familyChoice;
        clubRequest(calendarPath(month,child,offset),null,r -> {
            List<JSONObject> rows=calendarRows(r,month,child);
            if (role.equals("parent")) {
                // Home may have confirmed the first child while an unfiltered request was in flight.
                if (expected==null && child==null && familyChoice!=null &&
                        !familyChoice.matches(nullableId(r,"selected_player_id"),nullableId(r,"organization_id"))) {
                    // Retry once scoped to the confirmed child, without carrying a sibling's offset.
                    calendar(month,familyChoice.id(),0,filter,familyChoice);
                    return;
                }
                PlayerOption selected=roster(r,expected!=null ? expected : familyChoice).selected();
                familyChoice=selected==null ? null : selected.child();
            }
            showCalendar(r,month,offset,rows,filter,null);
        });
    }
    private List<JSONObject> calendarRows(JSONObject r,YearMonth month,String child) {
        if (!role.equals(value(r,"role")) || !identity.equals(require(r,"identity_id")) ||
                !month.toString().equals(require(r,"month"))) throw new SecurityException();
        String owner = nullableId(r,"organization_id"), selected = nullableId(r,"selected_player_id");
        JSONArray players = array(r,"players"), events = array(r,"items");
        boolean member = ClubAgenda.member(role);
        Set<String> children=new HashSet<>();
        boolean found = false;
        for (int i=0;i<players.length();i++) {
            JSONObject profile = players.optJSONObject(i);
            if (!children.add(require(profile,"id")) || !ClubAgenda.known(require(profile,"organization_id")))
                throw new SecurityException();
            if (require(profile,"id").equals(selected)) {
                if (found || !require(profile,"organization_id").equals(owner)) throw new SecurityException();
                found = true;
            }
        }
        if (child!=null && !child.equals(selected) || role.equals("player") && players.length()>1 ||
                member && !found && (players.length()>0 || selected!=null || events.length()>0) ||
                !member && (selected!=null || players.length()>0) ||
                role.equals("coach") && owner!=null ||
                role.equals("management") && !Objects.equals(management.owner,owner))
            throw new SecurityException();
        List<JSONObject> visible = new ArrayList<>();
        Set<String> eventKeys=new HashSet<>();
        for (int i=0;i<events.length();i++) {
            JSONObject item = events.optJSONObject(i);
            String rowOwner = require(item,"organization_id");
            if (!ClubAgenda.accepts(role,management,owner,rowOwner) ||
                    !(item.opt("is_cancelled") instanceof Boolean) ||
                    !eventKeys.add(require(item,"kind")+":"+require(item,"id"))) throw new SecurityException();
            if (organizationFilter==null || organizationFilter.equals(rowOwner)) visible.add(item);
        }
        return visible;
    }
    private String ownReply(JSONObject item,String selected) {
        JSONArray replies=array(item,"responses");
        if (replies.length()==0) return null;
        JSONObject reply=replies.optJSONObject(0);
        if (replies.length()!=1 || !selected.equals(reply.opt("player_id"))) throw new SecurityException();
        String status=nullableId(reply,"status");
        ClubAgenda.Answer.read(status);
        return status;
    }
    private void dayPicker(YearMonth month,List<JSONObject> visible,LocalDate chosen,Consumer<LocalDate> pick) {
        List<ClubDay.Span> spans=new ArrayList<>();
        for (JSONObject row:visible) {
            try {
                spans.add(new ClubDay.Span(LocalDate.parse(value(row,"date")),LocalDate.parse(value(row,"end_date")),
                        row.optBoolean("is_cancelled",true)));
            } catch (java.time.DateTimeException invalid) { /* No day badge for an invalid range. */ }
        }
        String[] weekdays={"Δευ","Τρί","Τετ","Πέμ","Παρ","Σάβ","Κυρ"};
        LocalDate today=ClubDay.today(Clock.systemUTC());
        HorizontalScrollView strip=new HorizontalScrollView(this);
        LinearLayout row=new LinearLayout(this);
        strip.addView(row,-2,-2);
        stack.addView(strip,-1,-2);
        for (ClubDay.DayCount slot:ClubDay.days(month,spans)) {
            LocalDate date=slot.date();
            boolean active=date.equals(chosen);
            Button b=new Button(this);
            chrome.dayStyle(b,active,date.equals(today));
            b.setSelected(active);
            b.setSingleLine(false);
            b.setMinWidth(dp(48)); b.setMinimumWidth(dp(48));
            b.setPadding(dp(6),dp(8),dp(6),dp(8));
            b.setAllCaps(false); b.setTextSize(14);
            b.setTextColor(active ? INK : date.equals(today) || slot.total()>0 ? ACCENT : MUTED);
            String count=slot.total()==0 ? "–" : slot.total()+(slot.cancelled()>0 ? "*" : "");
            b.setText(weekdays[date.getDayOfWeek().getValue()-1]+"\n"+date.toString().substring(8)+"\n"+count);
            b.setContentDescription((date.equals(today) ? "Σήμερα · " : "")+ClubAgenda.dateLabel(date.toString())+
                    " · Δραστηριότητες "+slot.total()+" · Ακυρωμένες "+slot.cancelled());
            b.setOnClickListener(v -> {
                if (v.isAttachedToWindow() && canNavigate()) safe(()->pick.accept(date));
            });
            LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-2,-2);
            params.setMarginEnd(dp(6));
            row.addView(b,params);
            if (active || chosen==null && date.equals(today))
                strip.post(()->strip.scrollTo(b.getLeft()+(b.getWidth()-strip.getWidth())/2,0));
        }
    }

    private void showCalendar(JSONObject r,YearMonth month,int offset,List<JSONObject> visible,
                              Filter requested,JSONObject focus) {
        if (!agendaReady() || !role.equals(r.opt("role")) || !identity.equals(r.opt("identity_id"))) return;
        boolean member=ClubAgenda.member(role);
        String selected=nullableId(r,"selected_player_id");
        Filter filter=requested.inScope(month,selected,nullableId(r,"organization_id"));
        boolean daily=filter.daily(), pendingOnly=filter.pendingOnly();
        LocalDate selectedDay=filter.date(Clock.systemUTC());
        JSONArray players=array(r,"players");
        String target=role.equals("parent") ? selected : null;
        if (focus!=null) {
            // A focused activity and the full month are exclusive views of this verified page.
            PlayerOption active=member ? roster(r,familyChoice).selected() : null;
            if (!visible.contains(focus) || member && active==null) throw new SecurityException();
            section("",Route.CALENDAR);
            String owner=ClubAgenda.label(require(focus,"organization_id"));
            String who=active==null ? owner : active.label()+" · "+owner;
            LinearLayout panel=feature(who,require(focus,"title"));
            eventCard(panel,focus,month,offset,selected,()->filter,true);
            openMonth=()->showCalendar(r,month,offset,visible,filter,null);
            button("Όλο το πρόγραμμα",openMonth);
            preparation(focus);
            if ("coach".equals(role)) {
                calendarAttendance=()->report(month,()->calendar(month,null,offset,filter));
                button("Παρουσίες προπόνησης",calendarAttendance);
            }
            return;
        }
        section(daily ? "Σήμερα" : ClubAgenda.schedule(role),daily ? Route.TODAY : Route.CALENDAR);
        chrome.month(stack,ClubAgenda.monthLabel(month),
                ()->safe(()->calendar(month.minusMonths(1),target,0)),
                ()->safe(()->calendar(month.plusMonths(1),target,0)));
        if (organizationFilter!=null) text(ClubAgenda.label(organizationFilter));
        if (role.equals("parent")) {
            children(stack,roster(r,familyChoice),pick->calendar(month,pick.id(),0,filter.forChild(),pick));
        } else if (players.length()==1) {
            title(require(players.optJSONObject(0),"name"));
        }
        boolean currentMonth=month.equals(ClubAgenda.current(Clock.systemUTC()));
        boolean paged=offset>0 || !r.has("next_offset") || !r.isNull("next_offset");
        boolean cancelled=visible.stream().anyMatch(item->item.optBoolean("is_cancelled"));
        text("Δραστηριότητες ανά ημέρα"+(paged ? " · Σελίδα "+(offset/200+1) : "")+
                (cancelled ? "  * Περιλαμβάνονται ακυρώσεις" : ""));
        String ownerId=nullableId(r,"organization_id");
        // Day and reply filters share the text field without storing the query outside this page.
        class Search {
            InboxSearch form;
            Filter apply(Filter range,ClubDay.Kind kind) {
                return range.withSearch(month,selected,ownerId,kind,form.query());
            }
            Filter current() { return apply(filter,filter.kind()); }
            void range(Filter range) { showCalendar(r,month,offset,visible,apply(range,filter.kind()),null); }
        }
        Search search=new Search();
        dayPicker(month,visible,selectedDay,date->search.range(Filter.day(date,selected,ownerId)));
        if (filter.pinned()!=null) title(ClubAgenda.dateLabel(selectedDay.toString()));
        Button refresh=button("Ανανέωση",() -> calendar(daily ? ClubAgenda.current(Clock.systemUTC()) : month,
                target,offset,search.current()));
        Button range=selectedDay!=null ? button("Όλος ο μήνας",()->search.range(Filter.ALL))
                : currentMonth ? button("Σήμερα",()->search.range(Filter.TODAY))
                : button("Τρέχων μήνας",()->calendar(ClubAgenda.current(Clock.systemUTC()),target,0));
        group(stack,range,refresh);
        if (role.equals("coach")) {
            // Inline, tab and menu share one entry. Back captures coordinates, never the page.
            calendarAttendance=() -> {
                Filter original=search.current();
                YearMonth now=ClubAgenda.current(Clock.systemUTC());
                report(month.isAfter(now) ? now : month,()->calendar(month,null,offset,original));
            };
            if (!month.isAfter(ClubAgenda.current(Clock.systemUTC())))
                button("Παρουσίες προπόνησης",calendarAttendance);
        }
        if (offset>0) button("Αρχή του μήνα",() -> calendar(month,target,0,search.current()));
        List<JSONObject> shown=visible;
        if (selectedDay!=null) {
            shown=new ArrayList<>();
            for (JSONObject item:visible)
                if (ClubDay.onDay(require(item,"date"),require(item,"end_date"),selectedDay)) shown.add(item);
        }
        if (member && selected!=null) {
            List<JSONObject> unanswered=new ArrayList<>();
            Clock clock=Clock.fixed(java.time.Instant.now(),java.time.ZoneOffset.UTC);
            for (JSONObject item:visible) if (unanswered(item,selected,clock)) unanswered.add(item);
            if (pendingOnly) shown=unanswered;
            if (pendingOnly || !unanswered.isEmpty() || paged)
                action(pendingOnly ? "Χωρίς απάντηση · "+unanswered.size()+"   ×" : "Χωρίς απάντηση · "+unanswered.size(),
                    () -> search.range(pendingOnly ? Filter.ALL : Filter.PENDING),pendingOnly)
                    .setContentDescription(pendingOnly ? "Χωρίς απάντηση · "+unanswered.size()+" · Προβολή όλου του προγράμματος" :
                            "Μόνο δραστηριότητες χωρίς απάντηση · "+unanswered.size());
        }
        search.form=new InboxSearch(filter.query(),"Τίτλος, τοποθεσία ή ώρα",true);
        search.form.field.setContentDescription("Αναζήτηση σε αυτή τη σελίδα");
        search.form.kinds(filter.kind(),kind->showCalendar(r,month,offset,visible,search.apply(filter,kind),null));
        if (filter.kind()!=ClubDay.Kind.ALL) {
            shown=new ArrayList<>(shown);
            shown.removeIf(row->!filter.kind().key.equals(value(row,"kind")));
        }
        if (shown.isEmpty()) search.form.bulk.add(label(filter.kind()!=ClubDay.Kind.ALL ?
                "Δεν βρέθηκε δραστηριότητα αυτού του είδους σε αυτή τη σελίδα." : filter.pinned()!=null ?
                (paged ? "Δεν υπάρχουν δραστηριότητες για αυτή την ημέρα σε αυτή τη σελίδα." : "Δεν υπάρχουν δραστηριότητες για αυτή την ημέρα.") :
                daily ? "Δεν υπάρχουν σημερινές δραστηριότητες σε αυτή τη σελίδα." : pendingOnly ? "Δεν εκκρεμεί απάντηση σε αυτή τη σελίδα." :
                !paged && array(r,"items").length()==0 ? "Δεν υπάρχουν δραστηριότητες για αυτόν τον μήνα." :
                "Δεν υπάρχουν δραστηριότητες για την επιλογή σου σε αυτή τη σελίδα.",16,MUTED,false));
        for (JSONObject item : shown) {
            LinearLayout card=card();
            ClubDay.ActivityText index=new ClubDay.ActivityText(require(item,"kind"),require(item,"title"),
                    value(item,"location"),value(item,"start_time"),item.optBoolean("is_cancelled",true));
            search.form.add(term->index.matches(filter.kind(),term),card);
            eventCard(card,item,month,offset,selected,search::current,false);
        }
        search.form.start();
        int next = r.optInt("next_offset",-1);
        if (next>offset && next<=100000) button("Συνέχεια",() -> calendar(month,target,next,search.current()));
        if (offset>=200) button("Προηγούμενη σελίδα",() -> calendar(month,target,offset-200,search.current()));
    }
    /** One renderer and one set of permission checks for Home, calendar and filtered results. */
    private void eventCard(LinearLayout card,JSONObject item,YearMonth month,int offset,String selected,
                           Supplier<Filter> currentFilter,boolean focused) {
        boolean member=ClubAgenda.member(role);
        String target="parent".equals(role) ? selected : null;
        String date=ClubAgenda.dateLabel(require(item,"date"));
        if (!value(item,"date").equals(value(item,"end_date")) && !value(item,"end_date").isEmpty())
            date+=" – "+ClubAgenda.dateLabel(require(item,"end_date"));
        String time=value(item,"start_time");
        String category=require(item,"kind");
        label(card,focused ? date : ClubDay.Kind.title(category)+" · "+date+(time.isEmpty() ? "" : " · "+time),15,ACCENT,true);
        if (!focused) label(card,require(item,"title"),19,PAPER,true).setAccessibilityHeading(true);
        if (!focused && !member) label(card,ClubAgenda.label(require(item,"organization_id")),16,MUTED,false);
        if (!value(item,"location").isEmpty()) label(card,require(item,"location"),16,MUTED,false);
        if (!focused && !value(item,"member_summary").isEmpty()) label(card,require(item,"member_summary"),16,MUTED,false);
        if (item.optBoolean("is_cancelled",true)) {
            label(card,"Ακυρώθηκε",16,ACCENT,true);
            if (!value(item,"cancel_reason").isEmpty()) label(card,require(item,"cancel_reason"),16,MUTED,false);
            return;
        }
        if (focused) chrome.times(card,value(item,"arrival_time"),time);
        else if (!value(item,"arrival_time").isEmpty()) label(card,"Άφιξη · "+require(item,"arrival_time"),16,MUTED,false);
        if (!focused && !value(item,"preparation").isEmpty()) label(card,require(item,"preparation"),16,MUTED,false);
        String id=require(item,"id"), kind=category;
        if (!member && ClubAgenda.responsePath(role,management,organizationFilter,
                value(item,"organization_id"),kind,id,item.opt("is_cancelled"),0)!=null) {
            action(card,"Δηλώσεις συμμετοχής",() -> {
                if (eventReady(item,focused,month,target,offset,currentFilter))
                    responses(item,month,offset,0,currentFilter.get());
            },focused);
            if ("match".equals(kind)) action(card,ClubDay.finished(kind,value(item,"status"))?"Μετά τον αγώνα":"Διαχείριση αγώνα",() -> {
                if (eventReady(item,focused,month,target,offset,currentFilter))
                    matchSheet(item,month,offset,currentFilter.get());
            },false);
            if ("training".equals(kind) && "coach".equals(role) && ClubAgenda.ACADEMY.equals(value(item,"organization_id")) &&
                    ClubDay.today(Clock.systemUTC()).toString().equals(value(item,"date")) &&
                    !Arrays.asList("cancelled","canceled","postponed","abandoned").contains(
                            value(item,"status").trim().toLowerCase(Locale.ROOT))) action(card,"Πλάνο προπόνησης",()->{
                if (!eventReady(item,focused,month,target,offset,currentFilter)) return;
                Filter original=currentFilter.get();
                new FieldSession(item,month,offset,null,null,()->calendar(month,null,offset,original)).plan();
            },false);
        }
        if (ClubDay.finished(kind,value(item,"status"))) {
            if (member && selected!=null && id.length()<=128 && !id.equals(".") && !id.contains("..") &&
                    !id.contains("/") && !id.contains("\\") && id.equals(id.trim()) &&
                    id.chars().noneMatch(Character::isISOControl)) {
                action(card,"Στοιχεία αγώνα",()->{
                    if (!eventReady(item,focused,month,target,offset,currentFilter)) return;
                    Filter original=currentFilter.get();
                    new FieldSession(item,month,offset,selected,null,()->calendar(month,target,offset,original)).member();
                },false);
            }
            return;
        }
        if (!ClubAgenda.canReply(role,selected,item.opt("is_cancelled"),kind)) return;
        replyControls(card,item,month,offset,selected,currentFilter,focused,false);
    }

    private void replyControls(LinearLayout card,JSONObject item,YearMonth month,int offset,String selected,
                               Supplier<Filter> currentFilter,boolean focused,boolean fromHome) {
        String current=ownReply(item,selected);
        if (!fromHome && focused) label(card,ClubAgenda.Answer.read(current)==ClubAgenda.Answer.PENDING ?
                "Δήλωση συμμετοχής" : "Η δήλωσή σου",17,PAPER,true).setAccessibilityHeading(true);
        List<Button> choices=new ArrayList<>();
        for (String status:ClubAgenda.CHOICES) {
            boolean yes="going".equals(status);
            String label="parent".equals(role) ? (yes ? "Θα έρθει" : "Δεν θα έρθει") : (yes ? "Πάω" : "Δεν πάω");
            boolean chosen=status.equals(current);
            Button option=action(card,chosen ? "✓ "+label : label,()->{
                String child="parent".equals(role) ? selected : null;
                if (fromHome!=onHome || !eventReady(item,focused,month,child,offset,currentFilter) ||
                        !ClubAgenda.maySubmit(role,selected,item.opt("is_cancelled"),require(item,"kind"),current,status)) return;
                verifyReply(item,month,offset,selected,current,status,currentFilter.get(),focused,fromHome);
            },chosen);
            option.setContentDescription((chosen ? "Η απάντησή μου · " : "")+label+" · "+require(item,"title"));
            option.setSelected(chosen);
            option.setEnabled(!chosen);
            choices.add(option);
        }
        group(card,choices.toArray(new Button[0]));
    }

    // Retire both choices before the preflight. A timeout only offers a scoped read, never a blind POST.
    private void verifyReply(JSONObject item,YearMonth month,int offset,String selected,String previous,String status,
                             Filter range,boolean focused,boolean fromHome) {
        LocalDate day=ClubDay.today(Clock.systemUTC());
        String child="parent".equals(role) ? selected : null;
        Child expected=familyChoice;
        String id=require(item,"id"), kind=require(item,"kind");
        Runnable reload=fromHome ? this::home : focused
                ? ()->readPreview(day,selected,Route.CALENDAR,item,status)
                : ()->calendar(month,child,offset,range);
        section("Συμμετοχή",Route.CALENDAR);
        button("Έλεγχος απάντησης",reload);
        clubRequest(calendarPath(month,child,offset),null,page -> {
            List<JSONObject> rows=calendarRows(page,month,child);
            PlayerOption verified=roster(page,expected).selected();
            JSONObject fresh=focused ? upcoming(rows,Clock.systemUTC()) : null;
            if (!focused) for (JSONObject candidate:rows) {
                if (id.equals(value(candidate,"id")) && kind.equals(value(candidate,"kind"))) fresh=candidate;
            }
            if (verified==null || fresh==null || !day.equals(ClubDay.today(Clock.systemUTC())) ||
                    !Objects.equals(child,calendarChild()) ||
                    !ClubDay.sameReplyTarget(fields(item),fields(fresh),selected,verified.child().id(),
                            previous,ownReply(fresh,selected)) ||
                    !ClubAgenda.maySubmit(role,selected,fresh.opt("is_cancelled"),kind,previous,status)) {
                hint("Το πρόγραμμα ή η απάντηση άλλαξε. Έλεγξε ξανά τη συμμετοχή σου.");
                return;
            }
            clubRequest("/api/mobile/availability",object("player_id",selected,
                    "event_id",id,"event_type",kind,"status",status),reply -> {
                if (!selected.equals(value(reply,"player_id")) || !id.equals(value(reply,"event_id")) ||
                        !kind.equals(value(reply,"event_type")) || !status.equals(value(reply,"status"))) {
                    hint("Δεν επιβεβαιώθηκε η απάντηση. Έλεγξε τη συμμετοχή σου.");
                    return;
                }
                reload.run();
            });
        });
    }

    /** A focused session can start while the screen is open. Recheck before any role acts. */
    private boolean eventReady(JSONObject item,boolean focused,YearMonth month,String child,int offset,
                               Supplier<Filter> currentFilter) {
        if (!canNavigate() || !Objects.equals(child,calendarChild())) return false;
        if (!focused || ClubDay.upcoming(value(item,"date"),value(item,"end_date"),value(item,"start_time"),
                value(item,"kind"),value(item,"status"),item.opt("is_cancelled"),Clock.systemUTC())!=null) return true;
        calendar(month,child,offset,currentFilter.get());
        return false;
    }

    private void preparation(JSONObject item) {
        String summary=value(item,"member_summary"), preparation=value(item,"preparation");
        if (summary.isEmpty() && preparation.isEmpty()) return;
        LinearLayout body=disclosure("Οδηγίες και προετοιμασία");
        if (!summary.isEmpty()) label(body,summary,16,PAPER,false);
        if (!preparation.isEmpty()) label(body,preparation,16,PAPER,false);
    }

    LinearLayout disclosure(String title) {
        LinearLayout body=new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setVisibility(View.GONE);
        String collapsed=title+"  +";
        class Disclosure implements Runnable {
            Button control;
            @Override public void run() {
                boolean expand=body.getVisibility()!=View.VISIBLE;
                body.setVisibility(expand ? View.VISIBLE : View.GONE);
                control.setText(expand ? title+"  −" : collapsed);
                control.setContentDescription(title+(expand ? " · Σύμπτυξη" : " · Ανάπτυξη"));
            }
        }
        Disclosure toggle=new Disclosure();
        toggle.control=button(collapsed,toggle);
        toggle.control.setContentDescription(title+" · Ανάπτυξη");
        stack.addView(body,-1,-2);
        return body;
    }

    void practicePhase(int phase,int count,String name) { chrome.phase(stack,phase,count,name); }

    private static ClubAgenda.Replies replyPage(JSONObject r,String id,String kind,String owner,int offset) {
        JSONArray rows=array(r,"players");
        if (!r.has("next_offset")) throw new SecurityException();
        ClubAgenda.Replies page=new ClubAgenda.Replies(id,kind,owner,r.opt("event_id"),r.opt("event_type"),
                r.opt("organization_id"),rows.length(),offset,r.isNull("next_offset")?null:r.opt("next_offset"));
        for (int i=0;i<rows.length();i++) {
            JSONObject player=rows.optJSONObject(i);
            page.add(player.opt("id"),player.opt("name"),player.opt("number"),player.opt("position"),
                    nullableId(player,"status"));
        }
        return page;
    }

    private void coachReplies(LinearLayout slot,JSONObject event,YearMonth month) {
        String owner=require(event,"organization_id"), id=require(event,"id"), kind=require(event,"kind");
        String path=ClubAgenda.responsePath(role,management,organizationFilter,owner,kind,id,event.opt("is_cancelled"),0);
        if (!"coach".equals(role) || path==null) return;
        action(slot,"Δηλώσεις συμμετοχής · Ανά παίκτη",()->responses(event,month,0,0,Filter.ALL),false);
        LinearLayout counts=new LinearLayout(this);
        counts.setOrientation(LinearLayout.VERTICAL);
        slot.addView(counts,-1,-2);
        String token=bearer, actor=identity;
        TextView origin=message;
        summaryWork=summaryWorker.submit(()->{
            try {
                ClubAgenda.Replies data=replyPage(MemberApi.send("GET",path,null,token),id,kind,owner,0);
                if (data.next>=0) return; // A page is not a squad total.
                int yes=data.names.get(ClubAgenda.Answer.GOING).size();
                int no=data.names.get(ClubAgenda.Answer.AWAY).size();
                int pending=data.names.get(ClubAgenda.Answer.PENDING).size();
                runOnUiThread(()->{
                    if (onHome && message==origin && !recheck && "coach".equals(role) && actor.equals(identity) &&
                            Objects.equals(bearer,token) && counts.getParent()==slot && slot.getParent()==stack)
                        chrome.replyCounts(counts,yes,no,pending);
                });
            } catch (Exception unavailable) { /* The full per-player read remains available. */ }
        });
    }

    private void responses(JSONObject item, YearMonth month, int monthOffset, int offset, Filter range) {
        String actor=identity, staff=role, filter=organizationFilter;
        ClubAgenda.Workspace scope=management;
        String owner=require(item,"organization_id"), id=require(item,"id"), kind=require(item,"kind");
        String path=ClubAgenda.responsePath(staff,scope,filter,owner,kind,id,item.opt("is_cancelled"),offset);
        if (!agendaReady() || actor.isEmpty() || path==null) return;
        // Remove the previous player list immediately, including while a retry is in flight.
        page("Δηλώσεις συμμετοχής");
        Runnable back=() -> { page(ClubAgenda.schedule(role)); calendar(month,null,monthOffset,range); };
        returnToParent=back;
        button("Πίσω στο πρόγραμμα",back);
        title(require(item,"title"));
        text(ClubAgenda.dateLabel(require(item,"date"))+" · "+ClubAgenda.label(owner));
        button("Ανανέωση",() -> responses(item,month,monthOffset,offset,range));
        get(path,r -> {
            if (recheck || returnToParent!=back || !agendaReady() || !actor.equals(identity) ||
                    !staff.equals(role) || scope!=management || !Objects.equals(filter,organizationFilter)) return;
            ClubAgenda.Replies page=replyPage(r,id,kind,owner,offset);
            text("Διαθεσιμότητα παικτών · Σελίδα "+(offset/200+1));
            if (page.names.values().stream().allMatch(List::isEmpty)) text("Δεν υπάρχουν παίκτες σε αυτή τη σελίδα.");
            for (ClubAgenda.Answer answer:ClubAgenda.Answer.values()) {
                List<String> names=page.names.get(answer);
                accent(answer.label+" · "+names.size());
                for (String player:names) text(player);
            }
            if (offset>0) button("Προηγούμενη σελίδα",() -> responses(item,month,monthOffset,offset-200,range));
            int next=page.next;
            if (next>0) button("Επόμενη σελίδα",() -> responses(item,month,monthOffset,next,range));
        });
    }

    String accountInitials() {
        String[] parts=(name.trim().isEmpty() ? roleLabel(role) : name.trim()).split("\\s+");
        String initials=parts[0].substring(0,parts[0].offsetByCodePoints(0,1));
        String last=parts[parts.length-1];
        if (parts.length>1) initials+=last.substring(0,last.offsetByCodePoints(0,1));
        return initials.toUpperCase(Locale.ROOT);
    }

    private final Map<String,Typeface> clubFonts=new HashMap<>();
    Typeface clubFont(String name) {
        Typeface fallback="club_body".equals(name) ? Typeface.DEFAULT : Typeface.DEFAULT_BOLD;
        if (SCHOOL) return fallback;
        return clubFonts.computeIfAbsent(name,key->{
            int id=getResources().getIdentifier(key,"font",getPackageName());
            return id==0 ? fallback : getResources().getFont(id);
        });
    }

    int clubImage(String key) {
        return SCHOOL ? 0 : getResources().getIdentifier(key,"drawable",getPackageName());
    }

    private void kit() {
        section(Route.KIT.title,Route.KIT);
        ImageView photo=new ImageView(this);
        photo.setScaleType(ImageView.ScaleType.FIT_CENTER);
        photo.setAdjustViewBounds(true);
        photo.setImageResource(clubImage("club_kit"));
        photo.setContentDescription("Κίτρινη φανέλα με το σήμα αριστερά, μαύρο παντελονάκι και κίτρινες κάλτσες");
        illustration(photo);
        text("Κίτρινη φανέλα · Μαύρο παντελονάκι · Κίτρινες κάλτσες");
    }

    String directoryActor() {
        return section==Route.MESSAGES && bearer!=null && !recheck && agendaReady() && !identity.isEmpty()
                ? identity : null;
    }
    boolean directoryOwner(String organization) {
        return section==Route.MESSAGES && agendaReady() && ClubAgenda.known(organization)
                && (!"management".equals(role) || management.allows(organization))
                && (organizationFilter==null || organizationFilter.equals(organization));
    }
    void directoryGet(String path,Consumer<JSONObject> consume) {
        directoryRequest(path,null,consume);
    }
    void directoryPost(String path,JSONObject command,Consumer<JSONObject> consume) {
        directoryRequest(path,Objects.requireNonNull(command),consume);
    }
    private void directoryRequest(String path,JSONObject command,Consumer<JSONObject> consume) {
        String base="/api/mobile/chat/groups";
        if (section!=Route.MESSAGES || !navigation().allowed.contains(Route.MESSAGES)
                || directoryActor()==null || path.contains("..") || path.contains("#")
                || !(base.equals(path) || path.startsWith(base+"/") || path.startsWith("/api/mobile/private/"))) return;
        clubRequest(path,command,consume);
    }

    private boolean manages(String owner) {
        return "management".equals(role) && agendaReady() && management.allows(owner)
                && (organizationFilter==null || owner.equals(organizationFilter));
    }

    private void teamDirectory() {
        if (!canNavigate() || !"management".equals(role) || !agendaReady()) return;
        section("Ομάδες και τμήματα",Route.OVERSIGHT);
        EditText search=input("Αναζήτηση ομάδας",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        search.setSingleLine(true);
        var filters=new LinearLayout(this);
        filters.setOrientation(LinearLayout.VERTICAL);
        stack.addView(filters,-1,-2);
        var list=new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        stack.addView(list,-1,-2);
        button("Διαχείριση τμημάτων  ↗",()->admin(Office.GROUPS));
        button("Ανανέωση λίστας",this::teamDirectory);
        clubRequest(ClubChat.GROUPS,null,raw->{
            var rooms=ClubChat.rooms(fields(raw),this::manages);
            class Teams {
                String selected;
                void choose(String owner) {
                    selected=owner;
                    filters.removeAllViews();
                    if (manages(ClubAgenda.ACADEMY) && manages(ClubAgenda.TEAM)) {
                        List<Button> pills=new ArrayList<>();
                        for (String id:new String[]{null,ClubAgenda.ACADEMY,ClubAgenda.TEAM}) {
                            boolean picked=Objects.equals(id,selected);
                            Button pill=action(filters,id==null?"Όλα":ClubAgenda.label(id),()->choose(id),picked);
                            pill.setTextSize(13);
                            pill.setSelected(picked);
                            pill.setPadding(dp(4),dp(8),dp(4),dp(8));
                            pills.add(pill);
                        }
                        group(filters,pills.toArray(new Button[0]));
                    }
                    render();
                }
                void render() {
                    list.removeAllViews();
                    String query=ClubAnnouncements.folded(search.getText().toString());
                    for (var room:rooms) {
                        if (selected!=null && !room.owner().equals(selected)) continue;
                        String detail=ClubAgenda.label(room.owner());
                        if (!ClubAnnouncements.folded(room.name()+" "+detail).contains(query)) continue;
                        Button row=action(list,room.name()+"  ·  "+detail,()->{
                            if (section!=Route.OVERSIGHT || !canNavigate() || !manages(room.owner())) return;
                            clubRequest(ClubChat.GROUPS,null,page->{
                                var live=ClubChat.rooms(fields(page),MemberActivity.this::manages);
                                if (!live.contains(room)) { teamDirectory(); return; }
                                ClubDirectory.fromTeams(MemberActivity.this,room,MemberActivity.this::teamDirectory);
                            });
                        },false);
                        row.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
                        row.setCompoundDrawablePadding(dp(12));
                        row.setCompoundDrawablesRelativeWithIntrinsicBounds(R.drawable.member_shirt,0,R.drawable.member_arrow,0);
                        row.setCompoundDrawableTintList(android.content.res.ColorStateList.valueOf(ACCENT));
                        row.setContentDescription(room.name()+" · "+detail+" · Κοινή συζήτηση");
                    }
                    if (list.getChildCount()==0) label(list,"Δεν βρέθηκαν ομάδες.",16,MUTED,false);
                }
            }
            Teams directory=new Teams();
            directory.choose(null);
            watch(search,directory::render);
        });
    }

    /** Resolve the child's club or the staff member's assigned workspaces before loading polls. */
    void pollOwners(Consumer<List<String>> ready) {
        if (section!=Route.POLLS || !canNavigate() || !agendaReady()) return;
        if ("management".equals(role)) {
            var owners=new ArrayList<String>();
            for (String owner:organizationOptions) if (manages(owner)) owners.add(owner);
            ready.accept(owners);
        } else if ("coach".equals(role)) {
            clubRequest(ClubChat.GROUPS,null,page->{
                var owners=new LinkedHashSet<String>();
                for (var room:ClubChat.rooms(fields(page),ClubAgenda::known)) owners.add(room.owner());
                ready.accept(new ArrayList<>(owners));
            });
        } else if (ClubAgenda.member(role)) {
            String id=calendarChild();
            Child child=familyChoice;
            YearMonth month=ClubAgenda.current(Clock.systemUTC());
            clubRequest(calendarPath(month,id,0),null,page->{
                calendarRows(page,month,id);
                var player=roster(page,child).selected();
                ready.accept(player==null?Collections.emptyList():Collections.singletonList(player.child().organization()));
            });
        }
    }

    void pollRequest(String owner,UUID id,List<String> picks,Consumer<JSONObject> consume) {
        if (section!=Route.POLLS || !canNavigate() || !agendaReady() || !ClubAgenda.known(owner) ||
                ("management".equals(role) && !manages(owner))) return;
        if (id==null) clubRequest(ClubPolls.listPath(owner),null,consume);
        else if (picks!=null && !picks.isEmpty()) {
            clubRequest(ClubPolls.votePath(owner,id),object("option_ids",new JSONArray(picks)),consume);
        }
    }

    void pollHeader(String owner) {
        chrome.clubHero(stack,"parent","",null,ClubAgenda.label(owner),"Η γνώμη σου μετράει",null);
    }


    private enum Office {
        DASHBOARD("Πλήρης διαχείριση",""), PEOPLE("Παίκτες και χρήστες","users"),
        FINANCE("Χρεώσεις","finance"), GROUPS("Τμήματα","groups"), ATTENDANCE("Παρουσίες","attendance"),
        MATCHES("Διαχείριση αγώνων","matches"), STAFF("Προσωπικό","staff"), DOCUMENTS("Έγγραφα","documents"),
        EVALUATIONS("Αξιολογήσεις","evaluations"), ACADEMY("Γραφείο Ακαδημίας","academy-office"),
        REPORTS("Αναφορές οικογενειών","family-reports");
        final String label,path;
        Office(String label,String path) { this.label=label; this.path=path.isEmpty()?"/admin":"/admin/"+path; }
    }

    private void admin(Office service) {
        if (!canNavigate() || !agendaReady() || !"management".equals(role)) return;
        Uri configured=Uri.parse(BuildConfig.CLUB);
        if (!"https".equals(configured.getScheme()) || configured.getHost()==null ||
                configured.getHost().endsWith(".invalid")) {
            hint("Δεν έχει ρυθμιστεί η διεύθυνση του συλλόγου.");
            return;
        }
        TextView origin=message;
        showClubDialog(new AlertDialog.Builder(this).setTitle(service.label)
            .setMessage("Άνοιγμα στο "+configured.getHost()+" με ξεχωριστή σύνδεση διαχειριστή. Ισχύουν τα δικαιώματα του λογαριασμού ιστού.")
            .setNegativeButton("Άκυρο",null).setPositiveButton("Συνέχεια",(dialog,which)->{
                if (clubDialog!=dialog || message!=origin || !canNavigate() || !agendaReady() || !"management".equals(role)) return;
                try { startActivity(new Intent(Intent.ACTION_VIEW,configured.buildUpon().path(service.path).build())); }
                catch (ActivityNotFoundException unavailable) { hint("Δεν βρέθηκε πρόγραμμα περιήγησης."); }
            }));
    }

    private void roleHub(Route route) {
        if (!agendaReady() || !navigation().tabs.contains(route)) return;
        section(route.title,route);
        Child expected=familyChoice;
        String child=calendarChild();
        YearMonth month=ClubAgenda.current(Clock.systemUTC());
        if (route==Route.OVERSIGHT) {
            String scope=organizationFilter==null ? management.owner : organizationFilter;
            accent(scope==null ? "Όλος ο σύλλογος" : ClubAgenda.label(scope));
            button("Αναφορές και εγκρίσεις",()->ClubReportUI.open(this,month,true,0,()->roleHub(Route.OVERSIGHT)));
            LinearLayout links=disclosure("Γραφείο συλλόγου");
            label(links,"Ξεχωριστή σύνδεση διαχειριστή στον ιστό",15,MUTED,false);
            for (Office item:Office.values()) {
                if (item==Office.FINANCE || item==Office.GROUPS) continue;
                if (ClubAgenda.TEAM.equals(scope) && (item==Office.ACADEMY || item==Office.REPORTS)) continue;
                action(links,item.label+"  ↗",()->admin(item),false);
            }
        }
        clubRequest(calendarPath(month,child,0),null,page -> {
            List<JSONObject> visible=calendarRows(page,month,child);
            boolean partial=!page.has("next_offset") || !page.isNull("next_offset");
            if (ClubAgenda.member(role)) {
                Roster roster=roster(page,expected);
                PlayerOption player=roster.selected();
                if (route==Route.CHILDREN) {
                    familyChoice=player==null ? null : player.child();
                    children(stack,roster,pick->selectChild(pick,()->roleHub(route)));
                    button("Χρεώσεις για όλα τα παιδιά",()->finance(null));
                }
                if (player==null) {
                    if (route==Route.TEAM) text("Δεν βρέθηκε ενεργό προφίλ παίκτη.");
                    return;
                }
                if (route==Route.TEAM) {
                    title(player.label());
                    accent(ClubAgenda.label(player.child().organization()));
                    button("Οι ομάδες μου",()->teams(player.child()));
                }
                button(route==Route.TEAM?"Διακρίσεις":"Διακρίσεις · "+player.label(),()->awards(player,0,null));
                if (player.child().academy()) button("Αθλητικοί στόχοι · "+player.label(),()->goals(player));
                button(route==Route.TEAM ? "Καθοδήγηση προπονητή" : "Αναφορές προπονητή · "+player.label(),
                        ()->coachingNotes(player,0));
            }
            if (route==Route.PLAYERS) button("Οι παίκτες μου",this::assignedPlayers);
            showMonthSummary(visible,month,partial);
            if (route==Route.PLAYERS || route==Route.OVERSIGHT) {
                title("Δηλώσεις ανά δραστηριότητα");
                int shown=0;
                for (JSONObject event:visible) {
                    String kind=require(event,"kind");
                    if (ClubAgenda.responsePath(role,management,organizationFilter,value(event,"organization_id"),
                            kind,require(event,"id"),event.opt("is_cancelled"),0)==null) continue;
                    LinearLayout row=card();
                    label(row,ClubAgenda.dateLabel(require(event,"date"))+" · "+ClubAgenda.label(require(event,"organization_id")),14,ACCENT,true);
                    label(row,require(event,"title"),18,PAPER,true);
                    Button replies=action(row,"Ανά παίκτη",()->responses(event,month,0,0,Filter.ALL),false);
                    if ("match".equals(kind)) group(row,replies,action(row,"Αποστολή",()->matchSheet(event,month,0,Filter.ALL),false));
                    shown++;
                }
                if (shown==0) text("Δεν υπάρχουν διαθέσιμες δηλώσεις σε αυτή τη σελίδα.");
            }
            if (partial) button("Συνέχεια στο πρόγραμμα",()->go(Route.CALENDAR));
        });
    }

    private void teams(Child self) {
        if (section!=Route.TEAM || !"player".equals(role) || !canNavigate()) return;
        section("Οι ομάδες μου",Route.TEAM);
        returnTo(()->roleHub(Route.TEAM));
        clubRequest(ClubRoster.TEAMS,null,page->{
            var teams=ClubRoster.teams(fields(page),identity,self);
            if (teams.isEmpty()) text("Δεν έχει συνδεθεί ομάδα.");
            for (var team:teams) button(team.name(),()->{
                if (section!=Route.TEAM || !"player".equals(role) || !canNavigate()) return;
                section(team.name(),Route.TEAM);
                returnTo(()->teams(self));
                String path=ClubRoster.TEAMS+"/"+team.kind()+"/"+Uri.encode(team.id());
                clubRequest(path,null,detail->playerList(ClubRoster.roster(fields(detail),identity,self,team)));
            });
        });
    }

    private void assignedPlayers() {
        if (section!=Route.PLAYERS || !"coach".equals(role) || !canNavigate()) return;
        ClubCoachFeedbackUI.open(this,()->roleHub(Route.PLAYERS));
    }

    /** Keep large directories searchable without inflating thousands of views. */
    private void playerList(List<String> labels) {
        if (labels.isEmpty()) { text("Δεν βρέθηκαν παίκτες."); return; }
        EditText search=input("Αναζήτηση παίκτη",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        search.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(120)});
        LinearLayout list=card();
        List<String> index=new ArrayList<>();
        for (String item:labels) index.add(ClubAnnouncements.folded(item));
        class Directory {
            void render(int start) {
                String query=ClubAnnouncements.folded(search.getText().toString());
                list.removeAllViews();
                int matched=0;
                for (int i=0;i<index.size();i++) if (index.get(i).contains(query)) {
                    if (matched>=start && matched<start+25) {
                        label(list,labels.get(i),16,PAPER,true).setMinHeight(dp(44));
                    }
                    matched++;
                }
                if (matched==0) label(list,"Δεν βρέθηκαν παίκτες.",15,MUTED,false);
                else label(list,(start+1)+"–"+Math.min(matched,start+25)+" από "+matched,14,ACCENT,true);
                if (start>0) action(list,"Προηγούμενοι",()->render(start-25),false);
                if (matched>start+25) action(list,"Επόμενοι",()->render(start+25),false);
            }
        }
        Directory directory=new Directory();
        watch(search,()->directory.render(0));
        directory.render(0);
    }

    private void showMonthSummary(List<JSONObject> rows,YearMonth month,boolean partial) {
        LinearLayout summary=card();
        monthCounts(summary,rows,month);
        if (partial) label(summary,"Στοιχεία πρώτης σελίδας",14,MUTED,false);
    }

    private void monthCounts(LinearLayout summary,List<JSONObject> rows,YearMonth month) {
        label(summary,ClubAgenda.monthLabel(month),16,MUTED,true);
        int training=0,matches=0,events=0;
        for (JSONObject event:rows) {
            if (event.optBoolean("is_cancelled",true)) continue;
            switch (require(event,"kind")) {
                case "training" -> training++;
                case "match" -> matches++;
                case "event" -> events++;
            }
        }
        chrome.metrics(summary,new String[]{"Προπονήσεις","Αγώνες","Εκδηλώσεις"},new int[]{training,matches,events});
    }

    private void selectChild(Child pick,Runnable ready) {
        if (!canNavigate() || !"parent".equals(role) || !agendaReady()) return;
        YearMonth current=ClubAgenda.current(Clock.systemUTC());
        clubRequest(calendarPath(current,pick.id(),0),null,page->{
            calendarRows(page,current,pick.id());
            roster(page,pick);
            familyChoice=pick;
            ready.run();
        });
    }

    private void chooseChild(Roster roster) {
        if (!canNavigate() || !onHome || !"parent".equals(role) || clubDialog!=null) return;
        if (roster.choices().size()==1) { go(Route.CHILDREN); return; }
        TextView origin=message;
        String[] names=new String[roster.choices().size()];
        for (int i=0;i<names.length;i++) {
            PlayerOption item=roster.choices().get(i);
            names[i]=item.label()+" · "+ClubAgenda.label(item.child().organization());
        }
        showClubDialog(new AlertDialog.Builder(this).setTitle("Επιλογή παιδιού").setItems(names,(dialog,i)->{
            if (clubDialog!=dialog || message!=origin || !canNavigate() ||
                    !roster.selected().child().equals(familyChoice)) return;
            Child pick=roster.choices().get(i).child();
            dismissClubDialog();
            if (!pick.equals(familyChoice)) selectChild(pick,this::home);
        }));
    }

    private void homeActions(LinearLayout slot,PlayerOption selected) { homeActions(slot,selected,null); }
    private void homeActions(LinearLayout slot,PlayerOption selected,JSONObject match) {
        Button first,last;
        switch (role) {
            case "parent" -> {
                first=chrome.quick(Route.FINANCE,"Χρεώσεις",true,()->go(Route.FINANCE));
                if (selected!=null) first.setContentDescription("Χρεώσεις · "+selected.label());
                last=chrome.quick(Route.PARENTS,"Μαθήματα",false,()->go(Route.PARENTS));
            }
            case "player" -> {
                first=chrome.quick(Route.PLAYER_X,"PlayerX",true,()->go(Route.PLAYER_X));
                last=selected!=null && selected.child().academy()
                        ? chrome.quick(Route.AWARDS,"Στόχοι",false,()->{ if (onHome && canNavigate()) safe(()->goals(selected)); })
                        : chrome.quick(Route.KIT,"Στολή",false,()->go(Route.KIT));
            }
            case "coach" -> {
                first=match==null ? chrome.quick(Route.TODAY,"Σήμερα",true,()->go(Route.TODAY))
                        : chrome.quick(Route.PLAYERS,"Αποστολή",true,()->{
                            if (onHome && canNavigate()) safe(()->matchSheet(match,YearMonth.from(LocalDate.parse(require(match,"date"))),0,Filter.ALL));
                        });
                last=chrome.quick(Route.REPORT,"Παρουσίες",false,()->go(Route.REPORT));
            }
            case "management" -> {
                first=chrome.quick(Route.FINANCE,"Χρεώσεις",true,()->admin(Office.FINANCE));
                last=chrome.quick(Route.PLAYERS,"Τμήματα",false,this::teamDirectory);
            }
            default -> { return; }
        }
        Button news=chrome.quick(Route.NEWS,"Ανακοινώσεις",false,()->go(Route.NEWS));
        group(slot,first,news,last);
    }
}
