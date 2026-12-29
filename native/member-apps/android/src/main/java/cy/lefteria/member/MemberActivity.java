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
import java.time.YearMonth;
import static cy.lefteria.member.MemberApi.*;

/** The two packages never import credentials from one another. */
public final class MemberActivity extends Activity {
    interface IntroHost { void dismissIntro(); }
    static final boolean SCHOOL = BuildConfig.PLAYER_X;
    static final int ACCENT = SCHOOL ? 0xff3ffc10 : 0xfff6bb38;
    static final int INK = SCHOOL ? 0xff000000 : 0xff080808, PAPER = 0xffffffff, MUTED = 0xffbdbdbd;
    private static final String[] CLUB_ROLES = {"player", "parent", "coach", "management"};
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private LinearLayout stack;
    private ScrollView scroll;
    private TextView message;
    private SessionVault vault;
    private String bearer, name = "";
    String role = "";
    private JSONArray available = new JSONArray();
    private JSONObject management;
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
    private int dp(int px) { return Math.round(px * getResources().getDisplayMetrics().density); }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        scroll = new ScrollView(this);
        scroll.setBackgroundColor(INK);
        scroll.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(),
                    insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            return insets;
        });
        stack = new LinearLayout(this);
        stack.setOrientation(LinearLayout.VERTICAL);
        stack.setGravity(Gravity.CENTER_HORIZONTAL);
        scroll.addOnLayoutChangeListener((v,l,t,r,b,oldL,oldT,oldR,oldB) -> {
            int gutter = Math.max(dp(20), (r - l - dp(620))/2);
            stack.setPadding(gutter, dp(18), gutter, dp(28));
        });
        scroll.addView(stack);
        setContentView(scroll);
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
    }
    @Override protected void onPause() {
        client.foreground(false);
        super.onPause();
    }
    @Override protected void onStop() {
        super.onStop();
        // Keep answers only in foreground. Recheck the actor after returning.
        if (bearer != null && !isChangingConfigurations()) {
            recheck = true;
            scroll.setVisibility(View.INVISIBLE);
        }
    }
    @Override protected void onStart() {
        super.onStart();
        if (recheck) {
            if (!busy) { recheck = false; refresh(); }
            else page("Έλεγχος σύνδεσης");
        }
        scroll.setVisibility(View.VISIBLE);
    }
    @Override protected void onDestroy() {
        client.detach();
        ++revision;
        worker.shutdownNow();
        super.onDestroy();
    }
    @Override public void onBackPressed() {
        if (busy) return;
        if (quiz) { confirmDiscard(); return; }
        if (bearer != null && !onHome) { consent = null; home(); }
        else super.onBackPressed();
    }
    private void confirmDiscard() {
        new AlertDialog.Builder(this).setTitle("Θέλεις να φύγεις από το κουίζ;")
            .setMessage("Οι απαντήσεις που δεν υπέβαλες θα χαθούν.")
            .setNegativeButton("Συνέχεια", null).setPositiveButton("Έξοδος", (d, n) -> home()).show();
    }
    private boolean onHome;
    private boolean homeButton;
    void page(String title) {
        client.detach();
        quiz = false;
        onHome = false;
        stack.removeAllViews();
        scroll.scrollTo(0,0);
        if (SCHOOL) {
            ImageView wordmark = new ImageView(this);
            wordmark.setImageResource(R.drawable.member_header);
            wordmark.setContentDescription("PlayerX");
            wordmark.setScaleType(ImageView.ScaleType.FIT_CENTER);
            stack.addView(wordmark, -1, dp(bearer == null ? 144 : 84));
        } else clubSignature();
        if (bearer != null && !role.isEmpty() && !homeButton) {
            button("Αρχική", () -> { if (quiz) confirmDiscard(); else { consent = null; home(); } });
        }
        label(title, 26, PAPER, true).setAccessibilityHeading(true);
        message = label("", 16, ACCENT, false);
        message.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        message.setVisibility(View.GONE);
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
    void hint(String value) {
        message.setText(value);
        message.setVisibility(value.isEmpty() ? View.GONE : View.VISIBLE);
        if (!value.isEmpty()) scroll.smoothScrollTo(0,0);
    }
    private TextView label(String value, int size, int color, boolean bold) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextSize(size);
        text.setTextColor(color);
        if (bold) text.setTypeface(Typeface.DEFAULT_BOLD);
        text.setPadding(0, dp(bold ? 18 : 8), 0, dp(8));
        text.setLineSpacing(dp(2),1);
        stack.addView(text,-1,-2);
        return text;
    }
    void title(String value) { label(value,19,PAPER,true); }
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
        field.setTextColor(PAPER);
        field.setMinHeight(dp(52));
        field.setSaveEnabled(false);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        label.setLabelFor(field.getId());
        stack.addView(field,-1,-2);
        return field;
    }
    Button button(String text, Runnable click) { return action(text,click,false); }
    void primary(String text, Runnable click) { action(text,click,true); }
    private Button action(String text, Runnable click, boolean primary) {
        Button b = new Button(this);
        b.setText(text); b.setTextSize(16); b.setAllCaps(false);
        b.setTextColor(primary ? INK : PAPER);
        b.setBackgroundColor(primary ? ACCENT : 0xff1c1c1c);
        b.setMinHeight(dp(52));
        b.setPadding(dp(14),dp(10),dp(14),dp(10));
        b.setOnClickListener(v -> { if (!busy && v.isAttachedToWindow()) safe(click); });
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1,-2);
        params.topMargin = dp(10);
        stack.addView(b,params);
        return b;
    }
    void choices(JSONArray options, Consumer<Integer> selected) {
        RadioGroup group = new RadioGroup(this);
        for (int i=0; i<options.length(); i++) {
            RadioButton radio = new RadioButton(this);
            radio.setId(View.generateViewId());
            radio.setText(options.optString(i)); radio.setTextColor(PAPER);
            radio.setTextSize(16); radio.setMinHeight(dp(48)); radio.setSaveEnabled(false);
            int index = i;
            radio.setOnClickListener(v -> selected.accept(index));
            group.addView(radio);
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
            try { response = MemberApi.send(method,path,data,token); }
            catch (Failure e) { status = e.status; }
            catch (Exception ignored) { /* Generic error, never log member data or codes. */ }
            JSONObject result = response;
            int error = status;
            runOnUiThread(() -> {
                if (revision != at) return;
                busy = false;
                hint("");
                if (error == 401 && token != null) { clear(); hint("Η σύνδεση έληξε."); return; }
                if (result != null) safe(() -> show.accept(result));
                else {
                    if (token != null && (error == 403 || error == 409)) page("Έλεγχος πρόσβασης");
                    hint(switch (error) {
                        case 400,401,422 -> "Έλεγξε τα στοιχεία σου ή ζήτησε νέο κωδικό.";
                        case 403 -> "Δεν έχεις πρόσβαση σε αυτή την επιλογή.";
                        case 409 -> "Τα δεδομένα άλλαξαν. Ανανέωσε τη σελίδα.";
                        case 429 -> "Περίμενε λίγο πριν δοκιμάσεις ξανά.";
                        default -> "Η υπηρεσία δεν απάντησε. Έλεγξε τη σύνδεσή σου.";
                    });
                    if (path.endsWith("/me") || path.endsWith("/logout")) {
                        button("Επανάληψη", path.endsWith("/logout") ? this::logout : this::refresh);
                        button("Διαγραφή σύνδεσης μόνο από αυτή τη συσκευή", this::clear);
                    }
                }
                if (!busy && recheck && scroll.getVisibility() == View.VISIBLE && bearer != null) {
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
        ++revision; vault.clear(); pending = null; consent = null; deferredLink = null;
        schoolCode = "";
        bearer = null; role = ""; name = ""; identity = ""; management = null;
        available = new JSONArray(); recheck = false; login(false);
    }
    void logout() {
        consent = null; pending = null;
        page("Αποσύνδεση");
        post(SCHOOL ? PX+"auth/logout" : AUTH+"training-session/logout",null,response -> clear());
    }
    private void login(boolean register) {
        page(register ? "Δημιουργία λογαριασμού" : "Σύνδεση");
        if (SCHOOL && !register) {
            text("Παίζεις στη ΛΕΥΤΕΡΙΑ; Η σχολή είναι δωρεάν για τους παίκτες μας.");
            primary("Συνέχεια με ΛΕΥΤΕΡΙΑ FC OS", this::begin);
            title("Σύνδεση με συνδρομή");
        }
        EditText phone = input("Κινητό με κωδικό χώρας", InputType.TYPE_CLASS_PHONE);
        EditText first = register ? input("Όνομα", InputType.TYPE_CLASS_TEXT) : null;
        EditText last = register ? input("Επώνυμο", InputType.TYPE_CLASS_TEXT) : null;
        EditText born = register ? input("Ημερομηνία γέννησης (ΕΕΕΕ-ΜΜ-ΗΗ)", InputType.TYPE_CLASS_DATETIME) : null;
        primary("Αποστολή κωδικού SMS", () -> {
            pending = null;
            JSONObject body = object("phone", phone.getText().toString().trim());
            if (register) body = object("phone", require(body,"phone"),"first_name",first.getText().toString().trim(),
                    "last_name",last.getText().toString().trim(),"birthday",born.getText().toString().trim());
            post(AUTH+(register ? "register-fan" : "request-otp"),body,r -> verifyScreen(require(r,"phone")));
        });
        if (SCHOOL) button(register ? "Πίσω στη σύνδεση" : "Δημιουργία λογαριασμού", () -> login(!register));
        if (SCHOOL) clubSignature();
        else if (consent == null && deferredLink == null) client.attach(stack);
    }
    private void verifyScreen(String phone) {
        page("Έλεγχος κινητού");
        EditText code = input("Εξαψήφιος κωδικός SMS", InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_VARIATION_PASSWORD);
        primary("Σύνδεση",() -> verify(phone,code.getText().toString(),null));
        button("Άλλος αριθμός ή νέος κωδικός",() -> login(false));
    }
    private void verify(String phone, String code, String choice) {
        if (!code.matches("[0-9]{6}")) { hint("Συμπλήρωσε τον εξαψήφιο κωδικό."); return; }
        JSONObject body = object("phone",phone,"code",code,"role",choice);
        post(SCHOOL ? PX+"auth/verify-otp" : AUTH+"verify-otp",body,r -> {
            if (!SCHOOL && r.optBoolean("multi_role")) {
                page("Επίλεξε ρόλο");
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
        page("Έλεγχος σύνδεσης");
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
            management = null;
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
    private void workspace(JSONObject result) {
        management = result;
        home();
    }
    private void selectRole(String selected) {
        consent = null;
        post(AUTH+"switch-role",object("role",selected),r -> {
            if (r.optBoolean("noop")) refresh(); else accept(r,selected);
        });
    }
    void home() {
        homeButton = true;
        page(SCHOOL ? "Η σχολή μου" : name);
        homeButton = false;
        onHome = true;
        if (SCHOOL) {
            if (role.equals("fan")) { learning.subscription(); return; }
            showSchoolCode();
            learning.menu(false);
        } else {
            accent(roleLabel(role));
            if (consent == null && deferredLink == null) client.attach(stack);
            if (role.equals("player")) primary("Άνοιγμα PlayerX", () -> open(Handoff.START,true));
            if (role.equals("parent")) primary("Μαθήματα για γονείς",() -> learning.article(ClassroomOwner.ACADEMY));
            if (role.equals("management")) {
                if (management == null) button("Έλεγχος οργανισμού",this::refresh);
                else {
                    title(value(management,"organization_name").isEmpty() ? "Επίλεξε οργανισμό" : require(management,"organization_name"));
                    JSONArray organizations = array(management,"available_organizations");
                    for (int i=0;i<organizations.length();i++) {
                        JSONObject org = organizations.optJSONObject(i);
                        String id = require(org,"id");
                        if (!id.equals(value(management,"organization_id")))
                            button(require(org,"name"),() -> post("/api/mobile/management/organization",
                                    object("organization_id",id),r -> {
                                if (!id.equals(value(r,"organization_id"))) throw new SecurityException();
                                workspace(r);
                            }));
                    }
                }
            }
            if (!role.equals("management") || management != null && !value(management,"organization_id").isEmpty()) {
                button("Πρόγραμμα",() -> calendar(null,null,0));
                button("Ανακοινώσεις",() -> notices(0));
            }
            if (available != null) for (int i=0;i<available.length();i++) {
                String choice = available.optString(i);
                if (clubRole(choice) && !role.equals(choice)) button("Αλλαγή ρόλου · "+roleLabel(choice),() -> selectRole(choice));
            }
        }
        button("Αποσύνδεση",this::logout);
    }
    private void notices(int offset) {
        get("/api/mobile/app/announcements?offset="+offset,r -> {
            page("Ανακοινώσεις");
            JSONArray notes = array(r,"announcements");
            if (notes.length()==0) text("Δεν υπάρχουν ανακοινώσεις.");
            for (int i=0;i<notes.length();i++) {
                JSONObject note = notes.optJSONObject(i);
                String audience = require(note,"audience");
                if (!Arrays.asList("players","parents","both").contains(audience) ||
                    role.equals("parent") && audience.equals("players") ||
                    role.equals("player") && audience.equals("parents") ||
                    role.equals("management") && !require(management,"organization_id").equals(require(note,"organization_id")))
                    throw new SecurityException();
                accent(require(note,"group_name")); title(require(note,"title")); text(require(note,"body"));
            }
            if (!r.isNull("next_offset")) button("Περισσότερες",() -> notices(r.optInt("next_offset")));
        });
    }
    private void calendar(String month, String child, int offset) {
        String path = "/api/mobile/calendar?offset="+offset+(month == null ? "" : "&month="+Uri.encode(month))
            +(child==null ? "" : "&player_id="+Uri.encode(child));
        get(path,r -> {
            if (!role.equals(value(r,"role")) || !identity.equals(require(r,"identity_id")) ||
                    role.equals("management") && !require(management,"organization_id").equals(require(r,"organization_id")))
                throw new SecurityException();
            YearMonth shown = YearMonth.parse(require(r,"month"));
            String selected = value(r,"selected_player_id");
            if (child != null && !selected.equals(child)) throw new SecurityException();
            page("Πρόγραμμα · "+shown);
            boolean member = role.equals("parent") || role.equals("player");
            JSONArray players = array(r,"players");
            boolean found = false;
            for (int i=0; i<players.length(); i++) {
                JSONObject profile = players.optJSONObject(i);
                String id = require(profile,"id");
                if (selected.equals(id)) { accent(require(profile,"name")); found = true; }
                else if (role.equals("parent")) button(require(profile,"name"),() -> calendar(shown.toString(),id,0));
            }
            String target = role.equals("parent") && found ? selected : null;
            if (member && !found && array(r,"items").length()>0) throw new SecurityException();
            button("Προηγούμενος μήνας", () -> calendar(shown.minusMonths(1).toString(),target,0));
            button("Επόμενος μήνας", () -> calendar(shown.plusMonths(1).toString(),target,0));
            JSONArray events = array(r,"items");
            if (events.length()==0) text("Δεν υπάρχουν δραστηριότητες για αυτόν τον μήνα.");
            for (int i=0;i<events.length();i++) {
                JSONObject item = events.optJSONObject(i);
                if (!r.isNull("organization_id") && !require(r,"organization_id").equals(require(item,"organization_id")))
                    throw new SecurityException();
                accent(require(item,"date")+"  "+value(item,"start_time")); title(require(item,"title"));
                text(value(item,"location"));
                if (item.optBoolean("is_cancelled",true)) { text("Ακυρώθηκε"); continue; }
                if (!member || !found) continue;
                String current = "";
                JSONArray replies = array(item,"responses");
                for (int j=0;j<replies.length();j++) {
                    JSONObject reply = replies.optJSONObject(j);
                    if (selected.equals(value(reply,"player_id"))) current = value(reply,"status");
                }
                String id = require(item,"id"), kind = require(item,"kind");
                for (String status : new String[]{"going","not_going","maybe"}) {
                    String label = status.equals("going") ? "Πάω" : status.equals("maybe") ? "Ίσως" : "Δεν πάω";
                    if (status.equals(current)) accent("Η απάντησή μου · "+label);
                    else button(label,() -> post("/api/mobile/availability",object("player_id",selected,
                            "event_id",id,"event_type",kind,"status",status),reply -> {
                        if (!selected.equals(value(reply,"player_id")) || !id.equals(value(reply,"event_id")) ||
                            !kind.equals(value(reply,"event_type")) || !status.equals(value(reply,"status")))
                            throw new SecurityException();
                        calendar(shown.toString(),target,offset);
                    }));
                }
            }
            if (!r.isNull("next_offset")) button("Συνέχεια",() -> calendar(shown.toString(),target,r.optInt("next_offset")));
        });
    }
}
