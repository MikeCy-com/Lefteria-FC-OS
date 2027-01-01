package cy.lefteria.zev.preview;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.pm.PackageManager;
import android.webkit.PermissionRequest;
import android.webkit.WebChromeClient;
import android.webkit.WebView;
import androidx.webkit.JavaScriptReplyProxy;

/** Separate from on-device speech. Never infer consent from Android's mic grant. */
final class PrivateVoice extends WebChromeClient {
    private final Activity host;
    private final WebView page;
    private AlertDialog prompt;
    private JavaScriptReplyProxy channel;
    private String session;
    private boolean foreground, awaiting, approved, authorized;
    private int code;

    PrivateVoice(Activity host, WebView page) {
        this.host = host;
        this.page = page;
    }

    private boolean permitted() {
        return host.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
    }

    void receive(String id, JavaScriptReplyProxy reply) {
        if ("stop".equals(id)) { leave(); return; }
        if (!foreground || !VoicePolicy.validId(id) || !VoicePolicy.dashboard(page.getUrl())) return;
        leave();
        session = id;
        channel = reply;
        prompt = new AlertDialog.Builder(host)
            .setTitle("Φωνή μέσω ιδιωτικού διακομιστή ZEV")
            .setMessage("Ο ήχος της φωνής σου και το κείμενο των απαντήσεων θα σταλούν στον ιδιωτικό "
                + "διακομιστή του συλλόγου. Οι απαντήσεις θα ακούγονται δυνατά. Το μικρόφωνο θα ανοίγει "
                + "ξανά μετά από κάθε απάντηση ή σιωπή μέχρι να σταματήσεις ή να φύγεις από την Επισκόπηση.")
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
        channel = null;
    }
}
