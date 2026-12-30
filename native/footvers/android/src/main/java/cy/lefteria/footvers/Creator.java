package cy.lefteria.footvers;

import android.content.Intent;
import android.net.Uri;
import android.view.View;
import android.content.res.ColorStateList;
import android.text.Editable;
import android.text.TextWatcher;
import android.view.Gravity;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.TextView;
import android.widget.EditText;
import android.widget.Spinner;
import org.json.JSONArray;
import org.json.JSONObject;

import java.util.UUID;

/** Save a private original first. Only the separately confirmed action can request publication. */
final class Creator {
    static final int PICK = 425;
    private static final String[] AUDIENCES = {"private", "followers", "friends", "public"};
    private static final String[] AUDIENCE_LABELS = {"Μόνο εγώ", "Ακόλουθοι", "Φίλοι", "Κοινότητα"};
    private final CommunityActivity page;
    private UUID id = UUID.randomUUID();
    private NativeMedia.Upload media;
    private JSONObject draft;
    private boolean allowImage, allowVideo, story;
    private EditText caption;
    private RadioButton storyPicker;
    private String text = "";
    boolean picking;
    Runnable backToPage;

    Creator(CommunityActivity page) { this.page = page; }

    void open() {
        page.page("Δημιουργία", backToPage);
        page.button("Ανανέωση", this::open);
        page.run(() -> {
            boolean image = ClubApi.json(ClubApi.PROFILE, "GET", null, page.token).getBoolean("can_use_cover");
            boolean video;
            try { video = image && NativeMedia.videosAllowed(page.token); }
            catch (Exception disabled) { video = false; }
            return new boolean[]{image, video};
        }, flags -> { allowImage = flags[0]; allowVideo = flags[1]; form(); });
    }

    private RadioButton formatButton(String text) {
        RadioButton option = new RadioButton(page);
        option.setId(View.generateViewId());
        option.setMinHeight(page.dp(48));
        option.setText(text);
        option.setTextSize(16);
        option.setTextColor(CommunityActivity.WHITE);
        option.setButtonTintList(ColorStateList.valueOf(CommunityActivity.LIME));
        return option;
    }

    private void chooseFormat() {
        RadioButton post = formatButton("Ανάρτηση");
        post.setPaddingRelative(0, 0, page.dp(20), 0);
        RadioButton asStory = formatButton("Ιστορία");
        storyPicker = asStory;
        RadioGroup formats = new RadioGroup(page) {
            @Override protected void onMeasure(int widthSpec, int heightSpec) {
                int natural = Math.round(post.getPaint().measureText(post.getText().toString()))
                        + Math.round(asStory.getPaint().measureText(asStory.getText().toString())) + page.dp(116);
                setOrientation(MeasureSpec.getSize(widthSpec) >= natural ? HORIZONTAL : VERTICAL);
                super.onMeasure(widthSpec, heightSpec);
            }
        };
        formats.setSaveFromParentEnabled(false);
        formats.addView(post, -2, -2);
        formats.addView(storyPicker, -2, -2);
        formats.check(story ? storyPicker.getId() : post.getId());
        page.fields.addView(formats, -1, -2);
        TextView duration = page.label("24 ώρες από την έγκριση", 14, CommunityActivity.LIME);
        duration.setVisibility(story ? View.VISIBLE : View.GONE);
        page.fields.addView(duration);
        storyPicker.setOnCheckedChangeListener((button, on) -> duration.setVisibility(on ? View.VISIBLE : View.GONE));
    }

    private void form() {
        page.page("Δημιουργία", backToPage);
        boolean editable = draft == null || "draft".equals(draft.optString("state"));
        if (draft == null && page.settings.optBoolean("stories")) {
            chooseFormat();
        } else {
            storyPicker = null;
            page.paragraph(story ? "Ιστορία" : "Ανάρτηση");
        }
        caption = page.input("Μοιράσου μια στιγμή", text, 2000);
        caption.setMinLines(5);
        caption.setHint("Γράψε κάτι για την ομάδα σου…");
        caption.setEnabled(editable);
        TextView count = page.label(caption.length() + " / 2000", 14, 0xffbebebe);
        count.setGravity(Gravity.END);
        page.fields.addView(count);
        caption.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int old, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int added) {}
            @Override public void afterTextChanged(Editable value) { count.setText(value.length() + " / 2000"); }
        });
        if (draft != null) {
            page.paragraph(status(draft));
            try { page.media(draft); }
            catch (Exception unavailable) { page.message("Η προεπισκόπηση δεν είναι διαθέσιμη."); }
            page.button("Ενημέρωση κατάστασης", () -> {
                if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
                page.run(() -> ClubApi.json(ClubApi.SOCIAL + "/posts/" + id, "GET", null, page.token), this::received);
            });
        }
        boolean emptyMedia = draft == null || (draft.isNull("video") && draft.optJSONArray("images") != null
                && draft.optJSONArray("images").length() == 0);
        if (editable && allowImage && emptyMedia) {
            if (media == null) {
                page.fields.addView(page.task(allowVideo ? "Φωτογραφία ή βίντεο" : "Επιλογή φωτογραφίας",
                        android.R.drawable.ic_menu_gallery, this::pick));
                page.fields.addView(page.label(allowVideo ? "Φωτογραφία έως 5 MiB · Βίντεο έως 50 MiB και 60 δευτ."
                        : "Φωτογραφία έως 5 MiB", 14, 0xffbebebe));
            } else {
                page.paragraph(media.movie ? "Επιλέχθηκε βίντεο" : "Επιλέχθηκε φωτογραφία");
                page.button("Αφαίρεση επιλογής", () -> { remember(); removeFile(); form(); });
            }
        }
        if (editable) page.primary(page.fields, "Ιδιωτική αποθήκευση", android.R.drawable.ic_lock_lock, this::save);
        if (draft != null && editable && media == null && (draft.isNull("video") ||
                "ready".equals(draft.optJSONObject("video").optString("state")))) {
            Spinner audience = page.choice("Ποιος μπορεί να το δει μετά τον έλεγχο", AUDIENCE_LABELS);
            page.button("Υποβολή για δημοσίευση", () -> {
                int choice = audience.getSelectedItemPosition();
                if (choice <= 0) { page.message("Το πρόχειρο είναι ήδη ιδιωτικό."); return; }
                if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
                page.confirm("Υποβολή για έλεγχο · " + AUDIENCE_LABELS[choice] + ";", () -> publish(AUDIENCES[choice]));
            });
        }
        page.fields.addView(page.task("Πρόσφατες δημιουργίες", R.drawable.feed_activity, () -> {
            if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
            history();
        }));
        if (draft != null) page.button("Διαγραφή", () -> {
            if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
            page.confirm("Να διαγραφεί οριστικά η δημιουργία σου;", () -> page.run(() -> {
                permission();
                if (!draft.getBoolean("own") || !id.toString().equals(draft.getString("id"))) throw new ClubApi.Denied();
                String path = ClubApi.SOCIAL + "/posts/" + id + "?version=" + draft.getInt("revision");
                return ClubApi.json(path, "DELETE", null, page.token).getBoolean("deleted");
            }, deleted -> {
                if (!deleted) throw new ClubApi.Changed();
                draft = null; story = false; id = UUID.randomUUID(); text = ""; form();
                page.message("Η διαγραφή ολοκληρώθηκε.");
            }));
        });
        if (draft != null) page.button("Νέα δημιουργία", () -> {
            if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
            draft = null; story = false; id = UUID.randomUUID(); text = ""; form();
        });
    }

    private void remember() {
        text = caption.getText().toString().trim();
        if (storyPicker != null) story = storyPicker.isChecked();
    }
    private boolean unsaved() {
        return media != null || !caption.getText().toString().trim().equals(draft == null ? "" : draft.optString("body"));
    }
    private void pick() {
        remember();
        String[] images = {"image/jpeg", "image/png", "image/webp"};
        String[] all = {"image/jpeg", "image/png", "image/webp", "video/mp4", "video/webm", "video/quicktime"};
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                .setType(allowVideo ? "*/*" : "image/*").putExtra(Intent.EXTRA_MIME_TYPES, allowVideo ? all : images);
        picking = true;
        try { page.startActivityForResult(intent, PICK); }
        catch (RuntimeException missing) { picking = false; page.message("Δεν βρέθηκε εφαρμογή επιλογής αρχείου."); }
    }

    void selectFile(Uri uri) {
        page.run(() -> NativeMedia.select(page, uri, allowVideo), value -> { removeFile(); media = value; form(); });
    }
    void removeFile() { if (media != null) media.discard(); media = null; }

    private void permission() throws Exception {
        JSONObject controls = ClubApi.settings();
        if (!controls.getBoolean("posts") || (story && !controls.getBoolean("stories"))) throw new ClubApi.Denied();
    }

    private void save() {
        remember();
        if (text.isEmpty() && media == null && (draft == null || (draft.isNull("video") &&
                draft.optJSONArray("images").length() == 0))) { page.message("Πρόσθεσε κείμενο ή αρχείο."); return; }
        if (draft != null && text.equals(draft.optString("body"))) {
            if (media != null) attach();
            else page.message("Το πρόχειρο είναι αποθηκευμένο.");
            return;
        }
        boolean initialStory = story && draft == null;
        page.run(() -> {
            permission();
            JSONObject data = new JSONObject().put("body", text);
            if (!initialStory) data.put("expected_version", draft == null ? 0 : draft.getInt("revision"));
            String route = initialStory ? "/stories/" + id + "/draft" : "/posts/" + id;
            return ClubApi.json(ClubApi.SOCIAL + route, "PUT", data, page.token);
        }, saved -> {
            if (!"private".equals(saved.getString("audience")) || !"draft".equals(saved.getString("state")))
                throw new ClubApi.Changed();
            received(saved);
            if (media != null) attach();
        });
    }
    private void attach() {
        NativeMedia.Upload chosen = media;
        page.run(() -> {
            permission();
            return chosen.attach(draft, page.token);
        }, saved -> { removeFile(); received(saved); });
    }
    private void publish(String audience) {
        if (unsaved()) { page.message("Αποθήκευσε πρώτα τις αλλαγές."); return; }
        page.run(() -> {
            permission();
            return ClubApi.json(ClubApi.SOCIAL + "/posts/" + id + "/publication", "POST",
                    new JSONObject().put("audience", audience).put("expected_version", draft.getInt("revision")), page.token);
        }, saved -> {
            if (!audience.equals(saved.getString("audience"))) throw new ClubApi.Changed();
            received(saved);
        });
    }
    private void received(JSONObject saved) throws Exception {
        if (!saved.getBoolean("own") || !id.toString().equals(saved.getString("id"))
                || story != saved.optBoolean("is_story", false)) throw new ClubApi.Changed();
        draft = saved;
        text = saved.getString("body");
        form();
    }

    private String status(JSONObject post) {
        JSONObject video = post.optJSONObject("video");
        if (video != null && !video.optString("state").equals("ready")) {
            return video.optString("state").equals("rejected") ? "Το βίντεο απορρίφθηκε" : "Το βίντεο ετοιμάζεται";
        }
        return switch (post.optString("state")) {
            case "published" -> post.optBoolean("is_story") && !post.optBoolean("story_active") ? "Αρχείο" : "Δημοσιευμένο";
            case "draft" -> "Ιδιωτικό πρόχειρο";
            case "checking", "pending" -> "Παραμένει ιδιωτικό μέχρι να ολοκληρωθεί ο έλεγχος.";
            case "rejected" -> "Χρειάζονται αλλαγές";
            default -> "Μη διαθέσιμο";
        };
    }

    private void history() {
        page.page("Πρόσφατες δημιουργίες", this::form);
        page.run(() -> ClubApi.json(ClubApi.SOCIAL + "/feed?view=mine&offset=0", "GET", null, page.token), feed -> {
            JSONArray items = feed.getJSONArray("items");
            if (items.length() == 0) page.paragraph("Δεν υπάρχουν αποθηκευμένες αναρτήσεις.");
            for (int i = 0; i < items.length(); i++) {
                JSONObject item = items.getJSONObject(i);
                if (!item.getBoolean("own")) throw new ClubApi.Denied();
                UUID post = UUID.fromString(item.getString("id"));
                String label = item.optBoolean("is_story") ? "Ιστορία" : "Ανάρτηση";
                page.paragraph(item.getString("body"));
                page.button(label + " · " + status(item), () -> {
                    draft = item; story = item.optBoolean("is_story"); id = post; text = item.optString("body"); form();
                });
            }
        });
    }
}
