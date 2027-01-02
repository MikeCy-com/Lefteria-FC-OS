package cy.lefteria.zev.preview;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.webkit.PermissionRequest;
import android.webkit.WebChromeClient;
import android.webkit.WebView;
import androidx.webkit.JavaScriptReplyProxy;

/** Separate from on-device speech. Never infer consent from Android's mic grant. */
final class PrivateVoice extends WebChromeClient {
    private final Activity host;
    private final WebView page;
    private final SharedPreferences preferences;
    private AlertDialog prompt;
    private JavaScriptReplyProxy channel;
    private String session;
    private String autoUser;
    private boolean foreground, awaiting, approved, authorized;
    private int code;

    PrivateVoice(Activity host, WebView page) {
        this.host = host;
        this.page = page;
        preferences = host.getSharedPreferences("zev_voice", Activity.MODE_PRIVATE);
    }

    private boolean permitted() {
        return host.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
    }

    void receive(String id, JavaScriptReplyProxy reply) {
        if ("stop".equals(id)) { leave(); return; }
        begin(id, reply, null, false);
    }

    void receiveAutomatic(String message, JavaScriptReplyProxy reply) {
        if (message == null || message.length() > 84) return;
        if ("stop".equals(message)) { leave(); return; }
        String[] parts = message.split(":", -1);
        if (parts.length < 2 || !VoicePolicy.validId(parts[1])) return;
        if (parts.length == 2 && "forget".equals(parts[0])) {
            if (parts[1].equals(preferences.getString("owner", null)))
                preferences.edit().remove("owner").apply();
            if (parts[1].equals(autoUser)) leave();
            return;
        }
        if (parts.length == 3 && ("resume".equals(parts[0]) || "remember".equals(parts[0])))
            begin(parts[2], reply, parts[1], "resume".equals(parts[0]));
    }

    private void begin(String id, JavaScriptReplyProxy reply, String user, boolean resume) {
        if (!foreground || !VoicePolicy.validId(id) || !VoicePolicy.dashboard(page.getUrl())) return;
        leave();
        session = id;
        channel = reply;
        autoUser = user;
        if (resume) {
            if (!VoicePolicy.canResume(user, preferences.getString("owner", null), foreground, permitted(), page.getUrl())) {
                leave();
                return;
            }
            approved = true;
            activate();
            return;
        }
        prompt = new AlertDialog.Builder(host)
            .setTitle("Φωνή μέσω ιδιωτικού διακομιστή ZEV")
            .setMessage("Ο ήχος της φωνής σου και το κείμενο των απαντήσεων θα σταλούν στον ιδιωτικό "
                + "διακομιστή του συλλόγου. Οι απαντήσεις θα ακούγονται δυνατά. Το μικρόφωνο θα ανοίγει "
                + "ξανά μετά από κάθε απάντηση ή σιωπή μέχρι να σταματήσεις ή να φύγεις από την Επισκόπηση και τη σελίδα Catreen."
                + (user == null ? "" : " Η επιλογή σου αποθηκεύεται για αυτόν τον λογαριασμό στη συσκευή. "
                    + "Πες «Zev» μία φορά σε ήσυχο χώρο. Το μοτίβο μένει στη συσκευή. Η ακρόαση μπορεί να συνεχίζεται στην Επισκόπηση και στη σελίδα Catreen. "
                    + "Για διαγραφή πάτησε «Διακοπή φωνής» ή πες «Zev» και μετά τον χαιρετισμό «σταμάτα»."))
            .setNegativeButton("Άκυρο", (dialog, button) -> leave())
            .setOnCancelListener(dialog -> leave())
            .setPositiveButton("Συμφωνώ", (dialog, button) -> {
                if (!id.equals(session) || !foreground || !VoicePolicy.dashboard(page.getUrl())) {
                    leave();
                    return;
                }
                approved = true;
                if (permitted()) activate();
                else {
                    awaiting = true;
                    // LocalSpeech uses codes 71 and above.
                    code = code % 69 + 1;
                    try {
                        host.requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, code);
                    } catch (RuntimeException error) { leave(); }
                }
            }).show();
    }

    private void activate() {
        if (!foreground || !approved || authorized || awaiting) return;
        if (!permitted() || !VoicePolicy.dashboard(page.getUrl())) { leave(); return; }
        if (autoUser != null) preferences.edit().putString("owner", autoUser).apply();
        authorized = true;
        try { channel.postMessage(session); }
        catch (RuntimeException error) { leave(); }
    }

    @Override public void onPermissionRequest(PermissionRequest request) {
        if (VoicePolicy.privateMic(foreground, authorized, permitted(), request.getOrigin().toString(),
                                   page.getUrl(), request.getResources())) {
            request.grant(new String[]{PermissionRequest.RESOURCE_AUDIO_CAPTURE});
        } else request.deny();
    }

    void permissionResult(int requestCode) {
        if (!awaiting || requestCode != code) return;
        awaiting = false;
        if (!permitted()) leave();
        else activate();
    }

    boolean awaitingPermission() { return awaiting; }
    void resume() { foreground = true; activate(); }
    void pause() { foreground = false; if (!awaiting) leave(); }
    void leave() {
        authorized = approved = awaiting = false;
        if (prompt != null) { prompt.dismiss(); prompt = null; }
        if (channel != null) {
            try { channel.postMessage("stop:" + session); }
            catch (RuntimeException ignored) { /* Page already detached. */ }
        }
        session = null;
        autoUser = null;
        channel = null;
    }
}
