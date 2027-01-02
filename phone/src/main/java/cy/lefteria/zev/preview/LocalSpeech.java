package cy.lefteria.zev.preview;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.speech.RecognitionListener;
import android.speech.RecognizerIntent;
import android.speech.SpeechRecognizer;
import android.speech.tts.TextToSpeech;
import android.speech.tts.UtteranceProgressListener;
import android.speech.tts.Voice;
import androidx.webkit.JavaScriptReplyProxy;

import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.Locale;
import java.util.Set;
import java.util.function.BooleanSupplier;

final class LocalSpeech {
    private static final long SESSION_MS = 300_000;
    private static final long IDLE_MS = 60_000;
    private final Activity host;
    private final BooleanSupplier overview;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ArrayList<Runnable> probes = new ArrayList<>();
    private final Runnable expire = this::leave;
    private final Runnable idle = this::leave;
    private TextToSpeech tts;
    private SpeechRecognizer mic;
    private AlertDialog consent;
    private boolean ready, initialized, foreground, askingPermission, destroyed;
    private int permissionCode = 70;
    private long consentUntil;
    private Turn current;

    private static final class Turn {
        final String id, language;
        final JavaScriptReplyProxy reply;
        boolean speech, started;
        Turn(String id, String language, JavaScriptReplyProxy reply) {
            this.id = id;
            this.language = language;
            this.reply = reply;
        }
        void send(String type, String payload) {
            try {
                JSONObject json = new JSONObject().put("id", id).put("type", type);
                if (payload != null) json.put("error".equals(type) ? "error" : "text", payload);
                reply.postMessage(json.toString());
            } catch (JSONException | RuntimeException ignored) { /* Page detached. */ }
        }
    }

    LocalSpeech(Activity activity, BooleanSupplier overview) {
        this.host = activity;
        this.overview = overview;
        try {
            tts = new TextToSpeech(host, status -> ui.post(() -> {
                if (destroyed) return;
                initialized = true;
                ready = status == TextToSpeech.SUCCESS && tts != null;
                if (ready) {
                    tts.setOnUtteranceProgressListener(new UtteranceProgressListener() {
                        public void onStart(String id) { ui.post(() -> started(id)); }
                        public void onDone(String id) { ui.post(() -> spoken(id, true)); }
                        public void onError(String id) { ui.post(() -> spoken(id, false)); }
                    });
                }
                for (Runnable probe : probes) probe.run();
                probes.clear();
            }));
        } catch (RuntimeException unavailable) {
            initialized = true;
        }
    }

    private Voice localVoice(String language) {
        if (!ready) return null;
        Set<Voice> voices = tts.getVoices();
        if (voices == null) return null;
        Locale target = Locale.forLanguageTag(language);
        Voice fallback = null;
        for (Voice voice : voices) {
            if (voice.isNetworkConnectionRequired() || !target.getLanguage().equals(voice.getLocale().getLanguage()))
                continue;
            if (voice.getFeatures() != null && voice.getFeatures().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED))
                continue;
            if (target.equals(voice.getLocale())) return voice;
            fallback = voice;
        }
        return fallback;
    }

    private void available(Turn turn) {
        if (!overview.getAsBoolean()) return;
        try {
            turn.reply.postMessage(new JSONObject().put("id", turn.id).put("type", "available")
                .put("listen", SpeechRecognizer.isOnDeviceRecognitionAvailable(host))
                .put("speak", localVoice(turn.language) != null).toString());
        } catch (JSONException | RuntimeException ex) { turn.send("error", "unavailable"); }
    }

    void receive(String data, JavaScriptReplyProxy reply) {
        if (destroyed || data == null || data.length() > 8192) return;
        JSONObject request;
        try { request = new JSONObject(data); } catch (JSONException invalid) { return; }
        String id = request.optString("id"), action = request.optString("action");
        if (!VoicePolicy.validId(id)) return;
        if ("stop".equals(action)) {
            leave();
            return;
        }
        if ("cancel".equals(action)) {
            if (current != null && id.equals(current.id)) finish(current, "done", null);
            return;
        }
        String language = request.optString("lang");
        if (!VoicePolicy.language(language)) return;
        Turn turn = new Turn(id, language, reply);
        if ("available".equals(action)) {
            if (initialized) available(turn);
            else if (probes.size() < 4) probes.add(() -> available(turn));
            else turn.send("error", "busy");
            return;
        }
        if (!foreground || !overview.getAsBoolean()) { turn.send("error", "interrupted"); return; }
        if (current != null || askingPermission) { turn.send("error", "busy"); return; }
        ui.removeCallbacks(idle);
        current = turn;
        ui.postDelayed(() -> finish(turn, "error", mic == null ? "interrupted" : "no-speech"), turn, 55_000);
        try {
            if ("listen".equals(action)) {
                boolean continuous = Boolean.TRUE.equals(request.opt("continuous"));
                if (SystemClock.elapsedRealtime() >= consentUntil || continuous != (consentUntil == Long.MAX_VALUE))
                    requestConsent(turn, continuous);
                else beginListening(turn);
            } else if ("speak".equals(action) && SystemClock.elapsedRealtime() < consentUntil
                    && request.opt("text") instanceof String text && VoicePolicy.text(text, 800)) {
                turn.speech = true;
                Voice voice = localVoice(language);
                if (voice == null || tts.setVoice(voice) != TextToSpeech.SUCCESS || !voice.equals(tts.getVoice())
                        || tts.speak(text, TextToSpeech.QUEUE_FLUSH, null, id) != TextToSpeech.SUCCESS)
                    finish(turn, "error", "unavailable");
            } else finish(turn, "error", "unavailable");
        } catch (RuntimeException problem) { finish(turn, "error", "unavailable"); }
    }

    private void requestConsent(Turn turn, boolean continuous) {
        clearConsent();
        String scope = continuous
            ? "Το μικρόφωνο θα ανοίγει ξανά μετά από κάθε απάντηση ή σιωπή μέχρι να πατήσεις Διακοπή ή να ανοίξεις σελίδα εκτός Επισκόπησης και Catreen. "
            : "Το μικρόφωνο θα ανοίγει ξανά μετά από κάθε απάντηση για έως 5 λεπτά στην Επισκόπηση ή στη σελίδα Catreen. ";
        consent = new AlertDialog.Builder(host)
            .setTitle(continuous ? "Συνεχής συνομιλία με ZEV" : "Συνομιλία με ZEV")
            .setMessage(scope
                + "Η αναγνώριση γίνεται στη συσκευή. Το κείμενο στέλνεται στη δοκιμαστική εφαρμογή του συλλόγου.")
            .setPositiveButton("Έναρξη", (dialog, button) -> {
                if (turn != current || !foreground || !overview.getAsBoolean()) return;
                consentUntil = continuous ? Long.MAX_VALUE : SystemClock.elapsedRealtime() + SESSION_MS;
                if (!continuous) ui.postDelayed(expire, SESSION_MS);
                if (permitted()) beginListening(turn);
                else {
                    askingPermission = true;
                    // A late permission result from a stopped session must never restart another one.
                    permissionCode = permissionCode == 65534 ? 71 : permissionCode + 1;
                    try {
                        host.requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, permissionCode);
                    } catch (RuntimeException failed) { finish(turn, "error", "denied"); }
                }
            })
            .setNegativeButton("Άκυρο", (dialog, button) -> finish(turn, "error", "denied"))
            .setOnCancelListener(dialog -> finish(turn, "error", "denied"))
            .show();
    }

    private boolean permitted() {
        return host.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
    }

    void permissionResult(int code) {
        if (code != permissionCode || !askingPermission) return;
        askingPermission = false;
        if (current == null) return;
        if (!permitted()) finish(current, "error", "denied");
        else if (foreground) beginListening(current);
    }

    private void beginListening(Turn turn) {
        if (turn != current || !foreground || !overview.getAsBoolean() || !permitted()
                || SystemClock.elapsedRealtime() >= consentUntil) {
            finish(turn, "error", "denied");
            return;
        }
        try {
            mic = SpeechRecognizer.createOnDeviceSpeechRecognizer(host);
            mic.setRecognitionListener(new RecognitionListener() {
                public void onReadyForSpeech(Bundle params) {
                    if (current == turn) turn.send("listening", null);
                }
                public void onBeginningOfSpeech() {}
                public void onRmsChanged(float rms) {}
                public void onBufferReceived(byte[] bytes) {}
                public void onEndOfSpeech() {}
                public void onPartialResults(Bundle partial) {}
                public void onEvent(int type, Bundle params) {}
                public void onError(int code) {
                    boolean silence = code == SpeechRecognizer.ERROR_NO_MATCH || code == SpeechRecognizer.ERROR_SPEECH_TIMEOUT;
                    finish(turn, "error", silence ? "no-speech" : "unavailable");
                }
                public void onResults(Bundle result) {
                    ArrayList<String> words = result.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
                    String text = words == null || words.isEmpty() ? null : words.get(0);
                    if (foreground && overview.getAsBoolean() && VoicePolicy.text(text, 500))
                        finish(turn, "result", text);
                    else finish(turn, "error", "unavailable");
                }
            });
            mic.startListening(new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH)
                .putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
                .putExtra(RecognizerIntent.EXTRA_LANGUAGE, turn.language)
                .putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true)
                .putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, false)
                .putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1));
        } catch (RuntimeException ex) { finish(turn, "error", "unavailable"); }
    }

    private void started(String id) {
        Turn turn = current;
        if (turn == null || !VoicePolicy.speechStart(id, turn.id, turn.speech, turn.started)) return;
        if (destroyed || !foreground || !overview.getAsBoolean() || SystemClock.elapsedRealtime() >= consentUntil) {
            finish(turn, "error", "interrupted");
            return;
        }
        turn.started = true;
        turn.send("speaking", null);
    }

    private void spoken(String id, boolean ok) {
        if (current != null && id.equals(current.id))
            finish(current, ok ? "done" : "error", ok ? null : "unavailable");
    }

    private void finish(Turn turn, String event, String value) {
        if (turn == null || turn != current) return;
        current = null;
        if (askingPermission || ("error".equals(event) && !"no-speech".equals(value))) clearConsent();
        if (consentUntil > 0) ui.postDelayed(idle, IDLE_MS);
        ui.removeCallbacksAndMessages(turn);
        if (consent != null) { consent.dismiss(); consent = null; }
        if (mic != null) {
            SpeechRecognizer recognizer = mic;
            mic = null;
            try { recognizer.cancel(); } catch (RuntimeException ignored) { /* Destroy below. */ }
            try { recognizer.destroy(); } catch (RuntimeException failed) {
                clearConsent();
                turn.send("error", "interrupted");
                return;
            }
        }
        if (ready) tts.stop();
        turn.send(event, value);
    }

    void resume() {
        foreground = true;
        if (current != null && !askingPermission && mic == null && permitted() && consentUntil > 0)
            beginListening(current);
    }
    boolean awaitingPermission() { return askingPermission; }
    void pause() {
        foreground = false;
        if (!askingPermission) leave();
    }
    private void clearConsent() {
        consentUntil = 0;
        askingPermission = false;
        ui.removeCallbacks(expire);
        ui.removeCallbacks(idle);
    }
    void leave() {
        clearConsent();
        probes.clear();
        finish(current, "error", "interrupted");
    }
    void destroy() {
        destroyed = true;
        leave();
        if (tts != null) tts.shutdown();
    }
}
