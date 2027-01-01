package cy.lefteria.zev.preview;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.Insets;
import android.os.Bundle;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.webkit.CookieManager;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import androidx.webkit.WebMessageCompat;
import androidx.webkit.WebViewCompat;
import androidx.webkit.WebViewFeature;

import java.util.Collections;

public final class PreviewActivity extends Activity {
    private WebView page;
    private LocalSpeech speech;
    private PrivateVoice privateVoice;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        WebView.setWebContentsDebuggingEnabled(false);
        page = new WebView(this);
        page.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets padding = insets.getInsets(WindowInsets.Type.systemBars()
                | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
            view.setPadding(padding.left, padding.top, padding.right, padding.bottom);
            return insets;
        });
        setContentView(page);
        WebSettings settings = page.getSettings();
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setGeolocationEnabled(false);
        CookieManager.getInstance().setAcceptThirdPartyCookies(page, false);
        speech = new LocalSpeech(this, () -> VoicePolicy.dashboard(page.getUrl()));
        privateVoice = new PrivateVoice(this, page);
        page.setWebChromeClient(privateVoice);
        page.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                return !VoicePolicy.sameOrigin(request.getUrl().toString());
            }

            @Override public void onPageStarted(WebView view, String url, Bitmap icon) {
                speech.leave();
                privateVoice.leave();
                if (!VoicePolicy.sameOrigin(url)) view.stopLoading();
            }

            @Override public void doUpdateVisitedHistory(WebView view, String url, boolean reload) {
                if (!VoicePolicy.dashboard(url)) {
                    speech.leave();
                    privateVoice.leave();
                }
            }
        });
        if (WebViewFeature.isFeatureSupported(WebViewFeature.WEB_MESSAGE_LISTENER)) {
            WebViewCompat.addWebMessageListener(page, "LefteriaZevAuto", Collections.singleton(VoicePolicy.ORIGIN),
                (view, message, source, mainFrame, reply) -> {
                    if (VoicePolicy.allows(mainFrame, source.toString(), view.getUrl())
                            && message.getType() == WebMessageCompat.TYPE_STRING) {
                        privateVoice.receiveAutomatic(message.getData(), reply);
                    }
                });
            WebViewCompat.addWebMessageListener(page, "LefteriaZevPrivate", Collections.singleton(VoicePolicy.ORIGIN),
                (view, message, source, mainFrame, reply) -> {
                    if (VoicePolicy.allows(mainFrame, source.toString(), view.getUrl())
                            && message.getType() == WebMessageCompat.TYPE_STRING) {
                        privateVoice.receive(message.getData(), reply);
                    }
                });
            WebViewCompat.addWebMessageListener(page, "LefteriaZev", Collections.singleton(VoicePolicy.ORIGIN),
                (view, message, source, mainFrame, reply) -> {
                    if (VoicePolicy.allows(mainFrame, source.toString(), view.getUrl())
                            && message.getType() == WebMessageCompat.TYPE_STRING) {
                        speech.receive(message.getData(), reply);
                    }
                });
        }
        page.loadUrl(VoicePolicy.HOME);
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        speech.permissionResult(code);
        privateVoice.permissionResult(code);
    }

    @Override protected void onResume() {
        super.onResume();
        speech.resume();
        privateVoice.resume();
        page.onResume();
    }

    @Override protected void onPause() {
        speech.pause();
        privateVoice.pause();
        // The system microphone dialog pauses the Activity before it returns the grant.
        // Keep the initiating page alive for that one prompt. onStop always tears down.
        if (!speech.awaitingPermission() && !privateVoice.awaitingPermission()) page.onPause();
        super.onPause();
    }

    @Override protected void onStop() {
        speech.leave();
        privateVoice.leave();
        page.onPause();
        super.onStop();
    }

    @Override protected void onDestroy() {
        privateVoice.leave();
        speech.destroy();
        page.destroy();
        super.onDestroy();
    }
}
