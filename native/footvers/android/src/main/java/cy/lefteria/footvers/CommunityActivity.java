package cy.lefteria.footvers;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.InsetDrawable;
import android.graphics.drawable.RippleDrawable;
import android.graphics.drawable.StateListDrawable;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputFilter;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.MediaController;
import android.widget.ScrollView;
import android.widget.RadioGroup;
import android.widget.Spinner;
import android.widget.TextView;
import android.widget.VideoView;

import org.json.JSONObject;

import java.io.File;
import java.util.UUID;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Internal member screens. The launcher passes public selectors only. Restore the fan session locally. */
public final class CommunityActivity extends Activity {
    static final int INK = 0xff080808, SURFACE = 0xff121212, WHITE = 0xffffffff, GOLD = 0xfff6bb38;
    static final int LIME = 0xff70ff28;
    private static final int TILE = 0xff1a1b1b, OUTLINE = 0xff353737;
    final ExecutorService queue = Executors.newSingleThreadExecutor();
    final Handler timer = new Handler(Looper.getMainLooper());
    String token;
    JSONObject settings;
    LinearLayout fields;
    ScrollView scroll;
    TextView title, notice;
    private Button close;
    private volatile int generation;
    private volatile boolean foreground;
    private Runnable removeSystemBack;
    private AlertDialog prompt;
    private boolean busy;
    private Runnable back;
    private Creator editor;
    private static final int PICK_COVER = 426;
    private int pickingCover = -1;
    private Conversations inbox;
    ProfilePages profileView;
    boolean worldView;
    private boolean reopenProfiles, loadingProfileRoot;
    WorldPresence sharing;
    WorldScans scans;
    private File localVideo;
    private VideoView player;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        NativeMedia.prepare(this);
        layout();
        try { token = new SessionVault(this).restore(); }
        catch (Exception unavailable) { finish(); return; }
        if (token == null) { finish(); return; }
        inbox = new Conversations(this);
        open();
    }

    private void open() {
        loadingProfileRoot = "pages".equals(getIntent().getAction()) || "profile".equals(getIntent().getAction())
                || "discover".equals(getIntent().getAction()) || "author".equals(getIntent().getAction());
        run(ClubApi::settings, config -> {
            loadingProfileRoot = false;
            settings = config;
            switch (getIntent().getAction()) {
                case "profile", "pages", "discover", "author", "activity", "comments", "world", "scans", "predictions" -> {
                    if ("profile".equals(getIntent().getAction())) profile();
                    else if ("discover".equals(getIntent().getAction())) new Discovery(this).open();
                    else if ("author".equals(getIntent().getAction())) new ProfilePages(this).author(
                            PostComments.uuid(getIntent().getStringExtra("author")),
                            PostComments.uuid(getIntent().getStringExtra("post")), getIntent().getIntExtra("revision", -1));
                    else if ("pages".equals(getIntent().getAction())) {
                        String business = getIntent().getStringExtra("business");
                        getIntent().removeExtra("business");
                        if (business == null) new ProfilePages(this).directory(null);
                        else new BusinessPosts(this, PostComments.uuid(business), null).open(true);
                    }
                    else if ("activity".equals(getIntent().getAction())) new FanActivity(this).open();
                    else if ("predictions".equals(getIntent().getAction())) new ScorePredictions(this).open();
                    else if ("world".equals(getIntent().getAction())) new World(this).open();
                    else if ("scans".equals(getIntent().getAction())) new WorldScans(new World(this)).open();
                    else new PostComments(this, UUID.fromString(getIntent().getStringExtra("post"))).open();
                }
                case "compose" -> {
                    if (!config.getBoolean("posts")) throw new ClubApi.Denied();
                    editor = new Creator(this);
                    editor.open();
                }
                case "stories" -> {
                    if (!config.getBoolean("stories")) throw new ClubApi.Denied();
                    inbox.stories(0);
                }
                case "inbox", "share" -> {
                    if (!config.getBoolean("messages")) throw new ClubApi.Denied();
                    String id = getIntent().getStringExtra("post");
                    if (id != null) {
                        inbox.post = UUID.fromString(id);
                        inbox.revision = getIntent().getIntExtra("revision", -1);
                    }
                    inbox.friends(0);
                }
                case "video" -> {
                    ProfilePages screen = new ProfilePages(this);
                    screen.begin("Βίντεο", null, this::open);
                    String path = getIntent().getStringExtra("path");
                    String post = getIntent().getStringExtra("post");
                    int revision = getIntent().getIntExtra("revision", -1);
                    screen.request(() -> ClubApi.current(post, revision, token), row -> {
                        if (!row.clip() || !row.videoPath.equals(path)) throw new ClubApi.Changed();
                        movie(path, () -> ClubApi.currentClip(row, token));
                    });
                }
                default -> finish();
            }
        });
    }

    private void layout() {
        LinearLayout root = column();
        root.setBackgroundColor(INK);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((view, insets) -> {
                android.graphics.Insets edges = insets.getInsets(WindowInsets.Type.systemBars()
                        | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                view.setPadding(edges.left, edges.top, edges.right, edges.bottom);
                return insets;
            });
        }
        LinearLayout bar = new LinearLayout(this);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        bar.setPadding(dp(16), dp(6), dp(12), dp(4));
        title = label("FootVers", 22, WHITE);
        title.setAccessibilityHeading(true);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        bar.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        close = action("Κλείσιμο", () -> navigateBack(generation));
        close.setMaxWidth(getResources().getDisplayMetrics().widthPixels / 2);
        bar.addView(close);
        root.addView(bar);
        notice = label("", 15, GOLD);
        notice.setPadding(dp(16), dp(8), dp(16), dp(8));
        notice.setVisibility(View.GONE);
        notice.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        root.addView(notice);
        scroll = new ScrollView(this);
        fields = column();
        fields.setPadding(dp(16), dp(6), dp(16), dp(24));
        fields.setSaveFromParentEnabled(false);
        fields.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        if (Build.VERSION.SDK_INT >= 30)
            fields.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
        scroll.addView(fields);
        root.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(root);
    }

    LinearLayout column() {
        LinearLayout container = new LinearLayout(this);
        container.setOrientation(LinearLayout.VERTICAL);
        container.setPadding(dp(12), dp(6), dp(12), dp(4));
        return container;
    }
    int dp(int number) { return Math.round(number * getResources().getDisplayMetrics().density); }
    TextView label(String value, int size, int color) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextColor(color);
        text.setTextSize(size);
        text.setPadding(0, dp(8), 0, dp(8));
        return text;
    }
    GradientDrawable surface(int fill, int edge) {
        GradientDrawable shape = new GradientDrawable();
        shape.setCornerRadius(dp(14));
        shape.setColor(fill);
        shape.setStroke(dp(1), edge);
        return shape;
    }

    private void style(Button button, boolean primary) {
        Drawable fill = surface(primary ? LIME : TILE, primary ? LIME : OUTLINE);
        Drawable ripple = new RippleDrawable(ColorStateList.valueOf(primary ? 0x30000000 : 0x30ffffff), fill, null);
        button.setStateListAnimator(null);
        button.setBackgroundTintList(null);
        button.setBackground(new InsetDrawable(ripple, 0, dp(4), 0, dp(4)));
        button.setMinHeight(dp(56));
        button.setMinWidth(dp(48));
        button.setMinimumWidth(dp(48));
        button.setPadding(dp(12), dp(14), dp(12), dp(14));
        button.setTextColor(new ColorStateList(new int[][]{{-android.R.attr.state_enabled}, {}},
                new int[]{primary ? 0x90000000 : 0xffaaaaaa, primary ? INK : WHITE}));
        button.setTextSize(15);
        button.setTypeface(Typeface.DEFAULT_BOLD);
    }

    Button action(String title, Runnable pressed) {
        Button button = new Button(this);
        button.setText(title);
        button.setAllCaps(false);
        style(button, false);
        button.setOnClickListener(v -> { if (!busy) pressed.run(); });
        return button;
    }
    Button primary(LinearLayout parent, String label, int icon, Runnable pressed) {
        Button button = action(label, pressed);
        style(button, true);
        if (icon != 0) decorate(button, icon, INK);
        parent.addView(button, -1, -2);
        return button;
    }

    private void decorate(Button button, int id, int tint) {
        Drawable icon = getDrawable(id).mutate();
        icon.setTint(tint);
        icon.setBounds(0, 0, dp(22), dp(22));
        button.setCompoundDrawablePadding(dp(9));
        button.setCompoundDrawablesRelative(icon, null, null, null);
    }

    Button task(String title, int icon, Runnable action) {
        Button button = action(title, action);
        button.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        decorate(button, icon, LIME);
        return button;
    }

    // Size each pair from its actual labels, including OS text scaling and split screens.
    void pair(LinearLayout parent, Button left, Button right) {
        Button[] actions = {left, right};
        LinearLayout row = new LinearLayout(this) {
            private Boolean two;
            @Override protected void onMeasure(int widthSpec, int heightSpec) {
                int width = MeasureSpec.getSize(widthSpec), inset = dp(8);
                boolean wide = width >= dp(280);
                for (Button button : actions) {
                    for (String word : button.getText().toString().split(" "))
                        if (button.getPaint().measureText(word) + dp(28) > (width - inset) / 2) wide = false;
                }
                if (two == null || two != wide) {
                    two = wide;
                    setOrientation(wide ? HORIZONTAL : VERTICAL);
                    for (Button button : actions) {
                        LayoutParams params = (LayoutParams) button.getLayoutParams();
                        params.width = wide ? 0 : -1;
                        params.height = wide ? -1 : -2;
                        params.weight = wide ? 1 : 0;
                        params.setMarginStart(wide && button == right ? inset : 0);
                        params.resolveLayoutDirection(getLayoutDirection());
                        Drawable[] icons = button.getCompoundDrawablesRelative();
                        Drawable icon = icons[0] != null ? icons[0] : icons[1];
                        button.setCompoundDrawablesRelative(wide ? null : icon, wide ? icon : null, null, null);
                        button.setGravity(wide ? Gravity.CENTER : Gravity.START | Gravity.CENTER_VERTICAL);
                    }
                }
                super.onMeasure(widthSpec, heightSpec);
            }
        };
        row.addView(left, -1, -2);
        row.addView(right, -1, -2);
        parent.addView(row, -1, -2);
    }

    void section(String text) {
        TextView heading = label(text, 17, WHITE);
        heading.setPadding(0, dp(16), 0, dp(6));
        heading.setTypeface(Typeface.DEFAULT_BOLD);
        heading.setAccessibilityHeading(true);
        fields.addView(heading);
    }

    void button(String text, Runnable action) { fields.addView(action(text, action)); }
    void paragraph(String text) { fields.addView(label(text, 16, WHITE)); }
    EditText input(String description, String value, int max) {
        TextView caption = label(description, 15, WHITE);
        fields.addView(caption);
        EditText field = new EditText(this);
        field.setId(View.generateViewId());
        caption.setLabelFor(field.getId());
        StateListDrawable background = new StateListDrawable();
        background.addState(new int[]{android.R.attr.state_focused}, surface(TILE, LIME));
        background.addState(new int[]{}, surface(TILE, OUTLINE));
        field.setBackground(background);
        field.setMinimumHeight(dp(52));
        field.setPadding(dp(14), dp(12), dp(14), dp(12));
        field.setTextColor(WHITE);
        field.setHintTextColor(0xffbebebe);
        field.setTextSize(16);
        field.setHint(description);
        field.setSaveEnabled(false);
        field.setFilters(new InputFilter[] { new InputFilter.LengthFilter(max) });
        field.setSingleLine(max <= 100);
        if (max > 100) field.setGravity(Gravity.TOP | Gravity.START);
        field.setText(value);
        fields.addView(field);
        return field;
    }
    CheckBox option(String title, boolean checked) {
        CheckBox choice = new CheckBox(this);
        choice.setText(title);
        choice.setTextColor(WHITE);
        choice.setButtonTintList(ColorStateList.valueOf(LIME));
        choice.setSaveEnabled(false);
        choice.setChecked(checked);
        choice.setMinHeight(dp(48));
        fields.addView(choice);
        return choice;
    }
    Spinner choice(String title, String[] choices) {
        TextView caption = label(title, 15, WHITE);
        fields.addView(caption);
        return choice(caption, choices);
    }
    Spinner choice(TextView caption, String[] choices) {
        Spinner selector = new Spinner(this);
        selector.setId(View.generateViewId());
        caption.setLabelFor(selector.getId());
        selector.setSaveEnabled(false);
        selector.setMinimumHeight(dp(52));
        selector.setBackgroundTintList(ColorStateList.valueOf(LIME));
        ArrayAdapter<String> list = new ArrayAdapter<>(this, android.R.layout.simple_spinner_item, choices);
        list.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        selector.setAdapter(list);
        fields.addView(selector, -1, -2);
        return selector;
    }

    int screenId() { return generation; }

    boolean live(int origin) {
        return foreground && origin == generation && !isFinishing() && !isDestroyed() && sameAccount();
    }

    private boolean mayNavigate(int origin) {
        boolean external = pickingCover >= 0 || editor != null && editor.picking || scans != null && scans.externalUi();
        if (!DiscoveryPolicy.canNavigate(origin, generation, foreground, busy, external)
                || isFinishing() || isDestroyed()) return false;
        if (!sameAccount()) { finish(); return false; }
        return true;
    }

    private void navigateBack(int origin) {
        // Dialogs, pickers and the keyboard handle Back in their own windows first.
        if (prompt != null || !hasWindowFocus() || !mayNavigate(origin)) return;
        Runnable leave = back == null ? this::finish : back;
        if (editor != null && editor.hasOpenChanges()) {
            confirm("Απόρριψη αλλαγών;", "Οι αλλαγές που δεν αποθήκευσες θα χαθούν.",
                    "Απόρριψη", "Συνέχεια επεξεργασίας", leave);
        } else leave.run();
    }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() { navigateBack(generation); }

    private void bindBack() {
        if (removeSystemBack != null) { removeSystemBack.run(); removeSystemBack = null; }
        if (!foreground || isFinishing()) return;
        int origin = generation;
        close.setOnClickListener(v -> navigateBack(origin));
        if (android.os.Build.VERSION.SDK_INT >= 33)
            removeSystemBack = BackApi33.register(this, () -> navigateBack(origin));
    }

    @android.annotation.TargetApi(33)
    private static final class BackApi33 {
        static Runnable register(Activity host, Runnable action) {
            android.window.OnBackInvokedDispatcher dispatcher = host.getOnBackInvokedDispatcher();
            android.window.OnBackInvokedCallback callback = action::run;
            dispatcher.registerOnBackInvokedCallback(android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, callback);
            return () -> dispatcher.unregisterOnBackInvokedCallback(callback);
        }
    }

    void leaveMessage(DiscoveryPolicy.Exit decision, Runnable leave) {
        if (decision == DiscoveryPolicy.Exit.LEAVE) { leave.run(); return; }
        boolean uncertain = decision == DiscoveryPolicy.Exit.UNCERTAIN;
        confirm(uncertain ? "Η αποστολή δεν επιβεβαιώθηκε" : "Απόρριψη πρόχειρου;",
                uncertain ? "Το μήνυμα μπορεί να στάλθηκε. Δεν θα γίνει νέα αποστολή."
                        : "Το κείμενό σου θα χαθεί.",
                uncertain ? "Έξοδος" : "Απόρριψη", "Παραμονή", leave);
    }

    void confirm(String text, Runnable yes) {
        confirm(text, null, "Επιβεβαίωση", "Ακύρωση", yes);
    }

    private void confirm(String title, String detail, String accept, String cancel, Runnable yes) {
        if (prompt != null || isDestroyed() || isFinishing()) return;
        int origin = generation;
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle(title).setMessage(detail)
                .setPositiveButton(accept, (d, i) -> {
                    if (d != prompt || !mayNavigate(origin)) return;
                    prompt = null;
                    yes.run();
                }).setNegativeButton(cancel, null).create();
        prompt = dialog;
        dialog.setOnDismissListener(d -> { if (prompt == d) prompt = null; });
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }

    private void clearPrompt() {
        if (prompt != null) { prompt.dismiss(); prompt = null; }
    }

    void page(String heading, Runnable parent) {
        if (sharing != null) sharing.stop();
        if (scans != null) { scans.cancel(); scans = null; }
        profileView = null;
        worldView = false;
        generation++;
        clearPrompt();
        busy = false;
        timer.removeCallbacksAndMessages(null);
        stopPlayback();
        title.setText(heading);
        back = parent;
        bindBack();
        close.setText(back == null ? "Κλείσιμο" : "Πίσω");
        close.setEnabled(true);
        fields.removeAllViews();
        scroll.scrollTo(0, 0);
        message("");
    }
    void message(String text) {
        notice.setText(text);
        notice.setVisibility(text.isEmpty() ? View.GONE : View.VISIBLE);
    }
    private void lockFields(boolean lock) {
        for (int i = 0; i < fields.getChildCount(); i++) {
            View field = fields.getChildAt(i);
            if (field instanceof RadioGroup group) {
                for (int j = 0; j < group.getChildCount(); j++) group.getChildAt(j).setEnabled(!lock);
                continue;
            }
            if (!(field instanceof EditText || field instanceof CheckBox || field instanceof Spinner)) continue;
            if (lock && field.isEnabled()) { field.setEnabled(false); field.setTag(Boolean.TRUE); }
            else if (!lock && Boolean.TRUE.equals(field.getTag())) { field.setEnabled(true); field.setTag(null); }
        }
    }

    // A media download can overlap a scheduled eligibility refresh. Defer that refresh, never
    // drop it or interrupt the user's operation. Leaving the page clears its timer.
    void whenIdle(long delay, Runnable refresh) {
        timer.postDelayed(() -> {
            if (isFinishing() || isDestroyed()) return;
            if (busy) whenIdle(500L, refresh);
            else refresh.run();
        }, delay);
    }
    interface Accepted<T> { void apply(T value) throws Exception; }
    <T> void run(Callable<T> read, Accepted<T> success) {
        if (busy || isFinishing() || isDestroyed()) return;
        busy = true;
        lockFields(true);
        close.setEnabled(false);
        message("Παρακαλώ περίμενε…");
        int ticket = generation;
        queue.execute(() -> {
            try {
                T value = read.call();
                runOnUiThread(() -> {
                    if (ticket != generation || isDestroyed() || isFinishing()) {
                        if (value instanceof File file) file.delete();
                        if (value instanceof NativeMedia.Upload upload) upload.discard();
                        return;
                    }
                    busy = false; lockFields(false); close.setEnabled(true); message("");
                    try { success.apply(value); }
                    catch (Exception error) { failed(error); }
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (ticket == generation && !isDestroyed() && !isFinishing()) {
                        busy = false; lockFields(false); close.setEnabled(true); failed(error);
                    }
                });
            }
        });
    }
    void failed(Exception error) {
        if (scans != null && !(error instanceof ClubApi.SessionExpired)) {
            if (!sameAccount()) { finish(); return; }
            if (scans.cameraError(error)) return;
            if (error instanceof ClubApi.InputError) {
                message("Χρειάζονται τρεις διαφορετικές φωτογραφίες JPEG, PNG ή HEIC τουλάχιστον 3840 × 2160 ή 2160 × 3840. Το τελικό JPEG δεν μπορεί να ξεπερνά τα 3 MiB.");
            } else if (error instanceof ClubApi.Changed || error instanceof ClubApi.Limited) {
                message("Έλεγξε τις εκκρεμείς λήψεις και το όριο αποστολών. Χρησιμοποίησε διαφορετικές φωτογραφίες.");
            } else if (error instanceof ClubApi.Denied) {
                WorldScans current = scans;
                page("Σάρωση 4K", null);
                message("Η ενέργεια δεν επιτρέπεται. Μπορείς να ελέγξεις τις εκκρεμείς λήψεις σου.");
                button("Εκκρεμείς λήψεις", current::reload);
            } else message("Δεν λάβαμε επιβεβαίωση. Έλεγξε τις εκκρεμείς λήψεις πριν δοκιμάσεις ξανά.");
            return;
        }
        if (loadingProfileRoot && !(error instanceof ClubApi.SessionExpired)) {
            loadingProfileRoot = false;
            page("FootVers", null);
            message("Δεν ήταν δυνατή η φόρτωση. Έλεγξε τη σύνδεσή σου.");
            button("Ανανέωση", this::open);
            return;
        }
        if (profileView != null && !(error instanceof ClubApi.SessionExpired)) {
            profileView.unavailable(error);
            return;
        }
        boolean activity = "activity".equals(getIntent().getAction());
        boolean predictions = "predictions".equals(getIntent().getAction());
        if (predictions && !(error instanceof ClubApi.SessionExpired || error instanceof ClubApi.Denied)) {
            page("Προβλέψεις", null);
            message(error instanceof ClubApi.Limited ? "Δοκίμασε ξανά αργότερα." :
                    "Δεν ήταν δυνατή η φόρτωση των προβλέψεων.");
            button("Ανανέωση", this::open);
            return;
        }
        if (activity && (error instanceof ClubApi.Changed || error instanceof ClubApi.Denied)) {
            page("Δραστηριότητα", null);
            message("Το περιεχόμενο άλλαξε ή δεν είναι πλέον διαθέσιμο.");
            button("Ανανέωση δραστηριότητας", this::open);
            return;
        }
        if (activity || predictions || "comments".equals(getIntent().getAction())) {
            if (error instanceof ClubApi.Changed) {
                message("Το σχόλιο άλλαξε. Ανανέωσε τη συζήτηση πριν συνεχίσεις.");
                return;
            }
            if (error instanceof ClubApi.SessionExpired) {
                page(predictions ? "Προβλέψεις" : activity ? "Δραστηριότητα" : "Σχόλια", null);
            }
        }
        if (error instanceof ClubApi.SessionExpired) {
            // A stale request must never clear a replacement account's login.
            if (!sameAccount()) { finish(); return; }
            new SessionVault(this).clear();
            setResult(RESULT_FIRST_USER);
            finish();
        } else if (error instanceof ClubApi.Denied) {
            page("FootVers", null);
            if ("world".equals(getIntent().getAction())) {
                message("Δεν επιτρέπεται η ενέργεια. Για τον χάρτη χρειάζεται εγκεκριμένο προφίλ ενήλικου μέλους.");
                button("Έλεγχος προφίλ", this::profile);
            } else message("Δεν υπάρχει πρόσβαση αυτή τη στιγμή. Επέστρεψε στη ροή και δοκίμασε ξανά.");
        } else if (error instanceof ClubApi.Changed) {
            message("Τα στοιχεία άλλαξαν ή το όνομα χρήστη χρησιμοποιείται. Ανανέωσε πριν συνεχίσεις.");
        } else if (error instanceof ClubApi.InputError) {
            message("Έλεγξε τα στοιχεία ή το αρχείο σου και δοκίμασε ξανά.");
        } else if (error instanceof ClubApi.Limited) {
            message("Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.");
        } else {
            message("Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.");
        }
    }

    void media(JSONObject item) throws Exception {
        String base = ClubApi.SOCIAL + "/posts/" + UUID.fromString(item.getString("id"));
        int slot = item.getJSONArray("images").optInt(0, -1);
        JSONObject video = item.optJSONObject("video");
        if (slot >= 1 && slot <= 4) image(base + "/images/" + slot);
        else if (video != null && video.getString("state").equals("ready")) {
            String path = base + "/video/" + UUID.fromString(video.getString("id"));
            image(path + "/thumbnail");
            button("Αναπαραγωγή βίντεο", () -> movie(path + "/content"));
        }
    }
    private void image(String path) {
        int ticket = generation;
        ImageView picture = new ImageView(this);
        picture.setAdjustViewBounds(true);
        picture.setMaxHeight(dp(380));
        fields.addView(picture, -1, -2);
        queue.execute(() -> {
            try {
                Bitmap result = ClubApi.cover(path, token);
                runOnUiThread(() -> { if (ticket == generation) picture.setImageBitmap(result); });
            } catch (Exception ignored) {
                runOnUiThread(() -> { if (ticket == generation) picture.setVisibility(View.GONE); });
            }
        });
    }
    void movie(String path) {
        movie(path, () -> {});
    }

    void movie(String path, ReelDownload.Check recheck) {
        stopPlayback();
        run(() -> {
            if (!sameAccount()) throw new ClubApi.Denied();
            return ReelDownload.verified(() -> NativeMedia.playback(this, path, token), () -> {
                if (!sameAccount()) throw new ClubApi.Denied();
                recheck.validate();
            });
        }, file -> {
            if (!sameAccount()) { file.delete(); finish(); return; }
            localVideo = file;
            player = new VideoView(this);
            fields.addView(player, 0, new LinearLayout.LayoutParams(-1, dp(340)));
            player.setMediaController(new MediaController(this));
            player.setOnErrorListener((mp, code, extra) -> {
                stopPlayback(); message("Το βίντεο δεν είναι διαθέσιμο."); return true;
            });
            player.setVideoPath(file.getAbsolutePath());
            scroll.scrollTo(0, 0);
            player.start();
        });
    }
    private void stopPlayback() {
        if (player != null) { player.stopPlayback(); fields.removeView(player); player = null; }
        if (localVideo != null) { localVideo.delete(); localVideo = null; }
    }

    void compose(Runnable backToPage) {
        if (!Boolean.TRUE.equals(settings.opt("posts"))) return;
        editor = new Creator(this);
        editor.backToPage = () -> {
            editor.removeFile();
            editor = null;
            backToPage.run();
        };
        editor.open();
    }

    void profile() { new ProfilePages(this).owner(); }

    void profileLinks() {
        section("Ο λογαριασμός μου");
        pair(fields, task("Στοιχεία προφίλ", R.drawable.feed_compose, this::editProfile),
                task("Απόρρητο", android.R.drawable.ic_lock_lock, this::privacy));
        pair(fields, task("Συνδέσεις", R.drawable.feed_profile, () -> inbox.directory(this::profile)),
                task("Ομάδες και επιχειρήσεις", R.drawable.feed_world,
                        () -> new ProfilePages(this).directory(this::profile)));
        section("Ρυθμίσεις");
        SubscriptionOrders.ownerLink(this);
        button(AdPreferences.TITLE, () -> new AdPreferences(this).open());
    }

    private void editProfile() {
        page("Στοιχεία προφίλ", this::profile);
        button("Ανανέωση", this::editProfile);
        run(() -> ClubApi.json(ClubApi.PROFILE, "GET", null, token), data -> {
            int revision = data.getInt("revision");
            if (data.getBoolean("has_cover")) {
                image(ClubApi.PROFILE + "/cover");
                button("Αφαίρεση εξωφύλλου", () -> confirm("Να αφαιρεθεί το εξώφυλλο;", () ->
                    run(() -> ClubApi.json(ClubApi.PROFILE + "/cover?version=" + revision,
                            "DELETE", null, token), result -> editProfile())));
            }
            if (data.getBoolean("can_use_cover")) {
                button("Νέο εξώφυλλο έως 5 MiB", () -> {
                    Intent pick = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                            .setType("image/*").putExtra(Intent.EXTRA_MIME_TYPES,
                                    new String[]{"image/jpeg", "image/png", "image/webp"});
                    pickingCover = revision;
                    try { startActivityForResult(pick, PICK_COVER); }
                    catch (RuntimeException missing) { pickingCover = -1; message("Η επιλογή αρχείου απέτυχε."); }
                });
            }
            EditText display = input("Όνομα προβολής", data.getString("display_name"), 60);
            EditText handle = input("Όνομα χρήστη", data.isNull("handle") ? "" : data.getString("handle"), 30);
            paragraph("3–30 λατινικοί χαρακτήρες, αριθμοί, τελείες και κάτω παύλες.");
            EditText city = input("Πόλη", data.getString("city"), 80);
            EditText bio = input("Λίγα λόγια για εσένα", data.getString("bio"), 240);
            paragraph("Οι αλλαγές μπορεί να χρειαστούν νέο έλεγχο.");
            button("Αποθήκευση", () -> {
                String name = display.getText().toString().trim();
                String username = handle.getText().toString().trim().toLowerCase(java.util.Locale.ROOT);
                String location = city.getText().toString().trim(), about = bio.getText().toString().trim();
                if (name.isEmpty() || !username.matches("[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]")) {
                    message("Έλεγξε το όνομα προβολής και το όνομα χρήστη."); return;
                }
                run(() -> ClubApi.json(ClubApi.PROFILE, "PUT", new JSONObject()
                        .put("expected_version", data.getInt("revision")).put("display_name", name)
                        .put("handle", username).put("city", location).put("bio", about), token),
                        result -> editProfile());
            });
            button("Ορατότητα και επικοινωνία", this::privacy);
            button("Φίλαθλοι και συνδέσεις", () -> inbox.directory(this::profile));
        });
    }
    private void privacy() {
        page("Ορατότητα", this::profile);
        run(() -> ClubApi.json(ClubApi.NETWORK + "/preferences", "GET", null, token), this::visibility);
    }
    private void visibility(JSONObject info) throws Exception {
        page("Ορατότητα", this::profile);
        String status = switch (info.getString("state")) {
            case "listed" -> "Εγκεκριμένο";
            case "requested" -> "Σε έλεγχο από τον σύλλογο";
            case "suspended" -> "Σε αναστολή";
            case "declined" -> "Το αίτημα δεν εγκρίθηκε";
            case "changed" -> "Χρειάζεται νέα υποβολή";
            default -> "Ιδιωτικό";
        };
        paragraph(status);
        CheckBox search = option("Εμφάνιση στην αναζήτηση", info.getBoolean("discoverable"));
        CheckBox follows = option("Αιτήματα ακολούθησης", info.getBoolean("allow_follows"));
        CheckBox chat = option("Μηνύματα από φίλους", info.getBoolean("allow_messages"));
        java.util.function.Consumer<String> save = action -> {
            boolean discover = search.isChecked(), accept = follows.isChecked(), dm = chat.isChecked();
            run(() -> ClubApi.json(ClubApi.NETWORK + "/preferences", "PUT",
                    new JSONObject().put("action", action).put("expected_version", info.getInt("revision"))
                            .put("discoverable", discover).put("allow_follows", accept).put("allow_messages", dm), token),
                    this::visibility);
        };
        if (info.getBoolean("can_request") && !info.getBoolean("listed") && !"requested".equals(info.getString("state"))) button("Αίτημα έγκρισης προφίλ", () -> save.accept("submit"));
        if (info.getBoolean("listed")) button("Ενημέρωση ρυθμίσεων", () -> save.accept("preferences"));
        if (info.getBoolean("listed") || info.getString("state").equals("requested")) {
            button("Απόσυρση προφίλ", () -> confirm("Να αποσυρθεί το προφίλ σου; Θα χαθούν οι συνδέσεις ακολούθησης.", () -> save.accept("withdraw")));
        }
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == WorldScans.PICK) {
            if (scans != null && scans.picking) scans.result(resultCode, data);
            return;
        }
        if (requestCode == PICK_COVER && pickingCover >= 0) {
            int revision = pickingCover;
            pickingCover = -1;
            if (resultCode == RESULT_OK && data != null && data.getData() != null) {
                android.net.Uri uri = data.getData();
                confirm("Να αποθηκευτεί η εικόνα ως εξώφυλλο; Αποθήκευσε πρώτα τυχόν αλλαγές στο κείμενο.", () ->
                    run(() -> {
                        NativeMedia.Upload photo = NativeMedia.select(this, uri, false);
                        try {
                            return ClubApi.transfer(ClubApi.PROFILE + "/cover?version=" + revision,
                                    "POST", null, token, false, false, photo);
                        } finally { photo.discard(); }
                    }, result -> editProfile()));
            }
        }
        if (editor != null && requestCode == Creator.PICK) {
            editor.picking = false;
            if (resultCode == RESULT_OK && data != null) editor.selectFile(data.getData());
        }
    }
    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        if (code == ScanCamera.REQUEST && scans != null && !isFinishing() && !isDestroyed()) {
            scans.permissionResult();
            return;
        }
        if (code == WorldPresence.REQUEST && !isFinishing() && !isDestroyed()) {
            message(WorldPresence.permitted(this)
                    ? "Η άδεια δόθηκε. Έλεγξε τον φίλο και τη διάρκεια πριν πατήσεις έναρξη."
                    : "Η συσκευή δεν έδωσε άδεια. Η κοινοποίηση παραμένει ανενεργή.");
        }
    }

    boolean sameAccount() {
        try { return token != null && token.equals(new SessionVault(this).restore()); }
        catch (Exception unavailable) { return false; }
    }

    @Override protected void onResume() {
        super.onResume();
        foreground = true;
        bindBack();
        if (reopenProfiles && !isFinishing()) {
            reopenProfiles = false;
            if (sameAccount()) open();
            else finish();
        }
    }

    @Override protected void onPause() {
        foreground = false;
        bindBack();
        clearPrompt();
        if (sharing != null) sharing.leave();
        if ((worldView && (scans == null || !scans.externalUi())) || profileView != null || (loadingProfileRoot && pickingCover < 0)) {
            // Invalidate queued reads and drop peer aliases, card drafts and payment dates.
            // Reopen from the authenticated root. Never replay a write on return.
            page("FootVers", null);
            inbox = new Conversations(this);
            reopenProfiles = true;
        }
        boolean predictions = "predictions".equals(getIntent().getAction());
        if (predictions || "activity".equals(getIntent().getAction())) {
            // Drop aliases, drafts and pending UI callbacks before backgrounding.
            page(predictions ? "Προβλέψεις" : "Δραστηριότητα", null);
            finish();
        }
        super.onPause();
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (!focused && sharing != null) sharing.leave();
        if (!focused && scans != null) scans.lostFocus();
    }

    @android.annotation.TargetApi(29)
    @Override public void onTopResumedActivityChanged(boolean top) {
        super.onTopResumedActivityChanged(top);
        if (!top && sharing != null) sharing.leave();
        if (!top && scans != null) scans.lostFocus();
    }

    @Override protected void onStop() {
        super.onStop();
        stopPlayback();
        if ("comments".equals(getIntent().getAction())) fields.removeAllViews();
        if (!reopenProfiles && pickingCover < 0 && (editor == null || !editor.picking)
                && (scans == null || !scans.externalUi())) { generation++; finish(); }
    }
    @Override protected void onDestroy() {
        foreground = false;
        bindBack();
        clearPrompt();
        if (sharing != null) sharing.stop();
        if (scans != null) scans.cancel();
        generation++;
        stopPlayback();
        if (editor != null) editor.removeFile();
        timer.removeCallbacksAndMessages(null);
        queue.shutdownNow();
        super.onDestroy();
    }
}
