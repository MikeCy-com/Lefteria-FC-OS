package cy.lefteria.footvers;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;

import org.json.JSONObject;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/** Native, read-through FootVers client. The OS is the only content and account authority. */
public final class FootVersActivity extends Activity {
    private static final int INK = 0xff080808, SURFACE = 0xff121212, WHITE = 0xffffffff, GOLD = 0xfff6bb38;
    private static final String[] TABS = {"Νέα", "Για εσένα", "Ακολουθείς"};
    private final ExecutorService requests = Executors.newSingleThreadExecutor();
    private final ThreadPoolExecutor photos = new ThreadPoolExecutor(2, 2, 0, TimeUnit.MILLISECONDS,
            new ArrayBlockingQueue<>(20), new ThreadPoolExecutor.DiscardOldestPolicy());
    private final List<ClubApi.Card> items = new ArrayList<>();
    private final Button[] tabs = new Button[TABS.length];
    private final Cards adapter = new Cards();
    private TextView notice;
    private Button account, refresh, more;
    private ListView timeline;
    private SessionVault vault;
    private String token, challengedPhone;
    private int selected, revision;
    private int next = -1;
    private boolean busy, resumePrivate, signingOut;
    private AlertDialog dialog;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        vault = new SessionVault(this);
        layout();
        try { token = vault.restore(); }
        catch (Exception error) { vault.clear(); }
        if (!received(getIntent())) load(token == null ? 0 : 1, false);
    }

    @Override protected void onNewIntent(Intent incoming) {
        super.onNewIntent(incoming);
        received(incoming);
    }

    private boolean received(Intent incoming) {
        if (!Intent.ACTION_VIEW.equals(incoming.getAction()) || incoming.getData() == null) return false;
        String link = incoming.getDataString();
        setIntent(new Intent(this, FootVersActivity.class));
        if (token != null || !link.startsWith(SessionVault.CALLBACK + "#")) return false;
        // An app link may arrive during a guest feed read or on a cold launch.
        final JSONObject body;
        try { body = vault.consume(link); }
        catch (Exception error) {
            message("Η σύνδεση έληξε ή δεν είναι έγκυρη. Ξεκίνησε ξανά.");
            return true;
        }
        revision++;
        busy = false;
        finishLogin("exchange", body);
        return true;
    }

    @Override protected void onStop() {
        super.onStop();
        if (selected != 0 && token != null) {
            if (dialog != null) dialog.dismiss();
            revision++;
            busy = false;
            reset();
            resumePrivate = true;
        }
    }

    @Override protected void onStart() {
        super.onStart();
        if (resumePrivate) {
            resumePrivate = false;
            load(selected, false);
        }
    }

    @Override protected void onDestroy() {
        revision++;
        if (dialog != null) dialog.dismiss();
        requests.shutdownNow();
        photos.shutdownNow();
        super.onDestroy();
    }

    private void reset() {
        photos.getQueue().clear();
        items.clear();
        next = -1;
        adapter.notifyDataSetChanged();
        timeline.setSelection(0);
        updateControls();
    }

    private void updateControls() {
        account.setText(token == null ? "Σύνδεση" : "Έξοδος");
        account.setEnabled(!busy);
        refresh.setEnabled(!busy);
        more.setEnabled(!busy);
        more.setVisibility(next < 0 ? View.GONE : View.VISIBLE);
        for (int i = 0; i < tabs.length; i++) {
            tabs[i].setSelected(i == selected);
            tabs[i].setTextColor(i == selected ? GOLD : WHITE);
            tabs[i].setEnabled(!busy);
        }
    }

    private void message(String text) {
        notice.setText(text);
        notice.setVisibility(text.isEmpty() ? View.GONE : View.VISIBLE);
    }

    private interface Result<T> { void apply(T result) throws Exception; }
    private <T> void perform(Callable<T> action, Result<T> accepted) {
        if (busy) return;
        busy = true;
        updateControls();
        message("Παρακαλώ περίμενε…");
        int current = ++revision;
        requests.execute(() -> {
            try {
                T result = action.call();
                runOnUiThread(() -> {
                    if (revision != current || isDestroyed()) return;
                    busy = false;
                    message("");
                    try { accepted.apply(result); }
                    catch (Exception error) { failed(error); }
                    updateControls();
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (revision != current || isDestroyed()) return;
                    busy = false;
                    failed(error);
                    updateControls();
                });
            }
        });
    }

    private void failed(Exception error) {
        if (error instanceof ClubApi.SessionExpired) {
            vault.clear(); token = null; selected = 0; reset();
            message("Η σύνδεσή σου έληξε. Συνδέσου ξανά.");
        } else if (signingOut) {
            message("Η αποσύνδεση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.");
        } else if (error instanceof ClubApi.Denied) {
            reset();
            message("Δεν υπάρχει πρόσβαση σε αυτή την ενέργεια.");
        } else if (BuildConfig.ORIGIN.endsWith(".invalid") || BuildConfig.ISSUER.endsWith(".invalid")) {
            message("Το FootVers δεν έχει ρυθμιστεί για αυτόν τον σύλλογο.");
        } else {
            message("Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.");
        }
        signingOut = false;
    }

    private void load(int tab, boolean append) {
        if (busy) return;
        if (tab != 0 && token == null) { chooseLogin(); return; }
        selected = tab;
        int offset = append ? next : 0;
        if (offset < 0) return;
        if (!append) reset();
        final String session = token;
        perform(() -> tab == 0 ? ClubApi.news() : ClubApi.social(tab == 2, offset, session), page -> {
            Set<String> seen = new HashSet<>();
            for (ClubApi.Card row : items) seen.add(row.id);
            for (ClubApi.Card card : page.items) if (seen.add(card.id)) items.add(card);
            next = page.next;
            adapter.notifyDataSetChanged();
            if (page.partial) message("Μερικά νέα δεν είναι διαθέσιμα αυτή τη στιγμή.");
            else if (items.isEmpty()) message("Δεν υπάρχουν ακόμη αναρτήσεις εδώ.");
        });
    }

    private void chooseLogin() {
        if (busy) return;
        if (challengedPhone != null) { ask(challengedPhone); return; }
        dialog = new AlertDialog.Builder(this).setTitle("Σύνδεση στο FootVers")
                .setItems(new String[]{"Συνέχεια με ΛΕΥΤΕΡΙΑ FC", "Φίλαθλος με SMS"}, (d, index) -> {
                    if (index == 0) perform(ClubApi::registration, club -> {
                        String url = vault.begin(club);
                        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)).addCategory(Intent.CATEGORY_BROWSABLE)); }
                        catch (Exception error) { vault.cancel(); throw error; }
                    });
                    else ask(null);
                })
                .setNegativeButton("Κλείσιμο", null).show();
    }

    private void ask(String phone) {
        boolean initial = phone == null;
        EditText field = new EditText(this);
        field.setInputType(initial ? InputType.TYPE_CLASS_PHONE :
                InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_VARIATION_PASSWORD);
        field.setFilters(new InputFilter[]{new InputFilter.LengthFilter(initial ? 24 : 6)});
        field.setHint(initial ? "Κινητό τηλέφωνο" : "6 ψηφία");
        dialog = new AlertDialog.Builder(this).setTitle(initial ? "Σύνδεση φιλάθλου" : "Κωδικός SMS")
                .setView(field)
                .setPositiveButton(initial ? "Αποστολή SMS" : "Επιβεβαίωση", null)
                .setNegativeButton("Ακύρωση", (d, index) -> challengedPhone = null).show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
            String input = field.getText().toString().trim();
            if (input.isEmpty() || (!initial && !input.matches("[0-9]{6}"))) {
                field.setError(initial ? "Συμπλήρωσε τον αριθμό σου." : "Χρειάζονται 6 ψηφία.");
                return;
            }
            field.setText("");
            dialog.dismiss();
            try {
                if (initial) {
                    vault.cancel();
                    perform(() -> {
                        ClubApi.registration();
                        return ClubApi.login("request-otp", new JSONObject().put("phone", input)).getString("phone");
                    }, number -> { challengedPhone = number; ask(number); });
                } else {
                    finishLogin("verify-otp", new JSONObject().put("phone", phone).put("code", input).put("role", "fan"));
                }
            } catch (Exception error) { failed(error); }
        });
    }

    private void finishLogin(String operation, JSONObject body) {
        perform(() -> ClubApi.login(operation, body).getString("token"), credential -> {
            vault.store(credential);
            challengedPhone = null;
            token = credential;
            load(1, false);
        });
    }

    private void logout() {
        selected = 0;
        reset();
        signingOut = true;
        String session = token;
        perform(() -> { ClubApi.logout(session); return true; }, done -> {
            signingOut = false;
            vault.clear();
            token = null;
            load(0, false);
        });
    }

    private void block(ClubApi.Card card) {
        if (busy || token == null || card.authorId == null || !items.contains(card)) return;
        dialog = new AlertDialog.Builder(this).setTitle("Αποκλεισμός χρήστη").setMessage(card.headline)
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αποκλεισμός", (d, which) -> {
                    if (token == null || !items.contains(card)) return;
                    String session = token;
                    perform(() -> ClubApi.block(card, session), updated -> {
                        if (updated) load(selected, false);
                        else message("Ο αποκλεισμός δεν επιβεβαιώθηκε.");
                    });
                }).show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }

    private void like(ClubApi.Card card) {
        if (busy || token == null || !items.contains(card)) return;
        final String session = token;
        perform(() -> ClubApi.like(card, session), result -> {
            card.liked = result.getBoolean("liked");
            card.likes = result.getLong("likes_count");
            adapter.notifyDataSetChanged();
        });
    }

    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private LinearLayout group(int orientation) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(orientation);
        row.setGravity(Gravity.CENTER_VERTICAL);
        return row;
    }
    private TextView text(String value, int size, int colour, int weight) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(colour);
        view.setTypeface(Typeface.DEFAULT, weight);
        return view;
    }
    private Button button(String label, View.OnClickListener action) {
        Button view = new Button(this);
        view.setAllCaps(false);
        view.setText(label);
        view.setTextColor(GOLD);
        view.setOnClickListener(action);
        view.setBackgroundResource(android.R.drawable.list_selector_background);
        view.setPadding(dp(6), dp(4), dp(6), dp(4));
        view.setMinWidth(dp(48)); view.setMinimumWidth(dp(48));
        view.setMinHeight(dp(48)); view.setMinimumHeight(dp(48));
        return view;
    }

    private void layout() {
        LinearLayout root = group(LinearLayout.VERTICAL);
        root.setBackgroundColor(INK);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((v, insets) -> {
                android.graphics.Insets edges = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                v.setPadding(edges.left, edges.top, edges.right, edges.bottom);
                return insets;
            });
        }
        LinearLayout top = group(LinearLayout.HORIZONTAL);
        top.setPadding(dp(12), dp(8), dp(8), dp(8));
        ImageView crest = new ImageView(this);
        crest.setImageResource(R.drawable.crest);
        top.addView(crest, dp(40), dp(40));
        LinearLayout title = group(LinearLayout.VERTICAL);
        title.setPadding(dp(8), 0, 0, 0);
        title.addView(text("FootVers", 23, GOLD, Typeface.BOLD_ITALIC));
        title.addView(text("powered by ΛΕΥΤΕΡΙΑ FC", 12, WHITE, Typeface.NORMAL));
        top.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        refresh = button("↻", v -> load(selected, false));
        refresh.setTextSize(24);
        refresh.setContentDescription("Ανανέωση");
        top.addView(refresh);
        account = button("Σύνδεση", v -> { if (token == null) chooseLogin(); else logout(); });
        top.addView(account);
        root.addView(top);
        notice = text("", 15, GOLD, Typeface.NORMAL);
        notice.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        notice.setPadding(dp(16), dp(8), dp(16), dp(8));
        root.addView(notice);
        timeline = new ListView(this);
        timeline.setDividerHeight(dp(12));
        timeline.setPadding(dp(12), 0, dp(12), 0);
        timeline.setAdapter(adapter);
        root.addView(timeline, new LinearLayout.LayoutParams(-1, 0, 1));
        more = button("Περισσότερα", v -> load(selected, true));
        root.addView(more, -1, -2);
        LinearLayout bottom = group(LinearLayout.HORIZONTAL);
        for (int i = 0; i < tabs.length; i++) {
            int tab = i;
            tabs[i] = button(TABS[i], v -> load(tab, false));
            bottom.addView(tabs[i], new LinearLayout.LayoutParams(0, -2, 1));
        }
        root.addView(bottom);
        setContentView(root);
        updateControls();
    }

    private final class Cards extends BaseAdapter {
        @Override public int getCount() { return items.size(); }
        @Override public ClubApi.Card getItem(int position) { return items.get(position); }
        @Override public long getItemId(int position) { return position; }
        @Override public View getView(int position, View recycled, ViewGroup parent) {
            ClubApi.Card card = getItem(position);
            LinearLayout row = recycled instanceof LinearLayout ? (LinearLayout) recycled : group(LinearLayout.VERTICAL);
            if (row.getTag() == card) {
                if (card.member) label((Button) row.getChildAt(row.getChildCount() - 1), card);
                return row;
            }
            row.removeAllViews();
            row.setTag(card);
            row.setBackgroundColor(SURFACE);
            row.setPadding(dp(16), dp(16), dp(16), dp(12));
            LinearLayout heading = group(LinearLayout.HORIZONTAL);
            heading.addView(text(card.headline, 18, card.member ? GOLD : WHITE, Typeface.BOLD),
                    new LinearLayout.LayoutParams(0, -2, 1));
            if (card.authorId != null) {
                Button options = button("•••", v -> block(card));
                options.setContentDescription("Αποκλεισμός χρήστη");
                heading.addView(options);
            }
            row.addView(heading);
            if (card.cover != null) {
                ImageView image = new ImageView(FootVersActivity.this);
                image.setAdjustViewBounds(true);
                image.setMaxHeight(dp(420));
                image.setPadding(0, dp(12), 0, 0);
                row.addView(image, -1, -2);
                String credential = card.member ? token : null;
                photos.execute(() -> {
                    Bitmap photo = null;
                    try { photo = ClubApi.cover(card.cover, credential); }
                    catch (Exception ignored) { /* Presentation only. Never retry using another identity. */ }
                    final Bitmap value = photo;
                    runOnUiThread(() -> {
                        if (isDestroyed() || row.getTag() != card || !items.contains(card)) return;
                        if (value != null) image.setImageBitmap(value);
                        else row.addView(text("Η εικόνα δεν είναι διαθέσιμη.", 14, WHITE, Typeface.NORMAL), 1);
                    });
                });
            }
            if (!card.body.isEmpty()) {
                TextView body = text(card.body, 16, WHITE, Typeface.NORMAL);
                body.setPadding(0, dp(12), 0, dp(4));
                row.addView(body);
            }
            if (card.member) {
                Button reaction = button("", v -> like(card));
                label(reaction, card);
                row.addView(reaction);
            }
            return row;
        }
        private void label(Button reaction, ClubApi.Card card) {
            reaction.setText((card.liked ? "♥ " : "♡ ") + card.likes);
            reaction.setContentDescription((card.liked ? "Αφαίρεση Μου αρέσει, " : "Μου αρέσει, ") + card.likes);
        }
    }
}
