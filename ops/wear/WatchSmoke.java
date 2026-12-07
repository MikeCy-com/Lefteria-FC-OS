package cy.lefteria.rotation;

import android.app.Activity;
import android.app.Instrumentation;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Rect;
import android.graphics.Canvas;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.View;
import android.view.ViewGroup;
import android.widget.TextView;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicReference;
import java.util.regex.Pattern;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;

/** Runs on the disposable watch. Interacts with the same activity controls as the coach. */
public final class WatchSmoke extends Instrumentation {
    private Activity activity;
    @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }

    @Override public void onStart() {
        Bundle report = new Bundle();
        try {
            Intent launch = new Intent().setClassName(getTargetContext(), "cy.lefteria.rotation.MatchActivity");
            launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
            activity = startActivitySync(launch);
            click("Σύνδεση αγώνα");
            TextView code = waitText(Pattern.compile("(?:[A-F0-9]{4} ){5}[A-F0-9]{4}"));
            AtomicReference<String> displayed = new AtomicReference<>();
            runOnMainSync(() -> displayed.set(code.getText().toString().replace(" ", "").toLowerCase(Locale.ROOT)));
            pair(displayed.get());
            waitText(Pattern.compile("[0-9]{2}:[0-9]{2}"));
            waitText(Pattern.compile("(?s).*Fixture In.*Fixture Out.*"));
            TextView confirm = waitText(Pattern.compile("Έγινε η αλλαγή"));
            runOnMainSync(() -> confirm.requestRectangleOnScreen(new Rect(0, 0, confirm.getWidth(), confirm.getHeight()), true));
            captureSyntheticClock();
            click("Έγινε η αλλαγή");
            waitText(Pattern.compile("Δεν απομένουν προγραμματισμένες αλλαγές\\."));
            report.putString("summary", "pairing and one substitution confirmed");
            finish(Activity.RESULT_OK, report);
        } catch (Throwable error) {
            report.putString("failure", error.getClass().getSimpleName() + ": " + error.getMessage());
            finish(Activity.RESULT_CANCELED, report);
        }
    }

    private void click(String label) throws Exception {
        TextView button = waitText(Pattern.compile(Pattern.quote(label)));
        AtomicReference<Boolean> clicked = new AtomicReference<>(false);
        runOnMainSync(() -> clicked.set(button.isEnabled() && button.performClick()));
        if (!clicked.get()) throw new IllegalStateException("Control did not accept click: " + label);
    }

    private TextView waitText(Pattern pattern) throws Exception {
        long deadline = SystemClock.elapsedRealtime() + 25_000;
        while (SystemClock.elapsedRealtime() < deadline) {
            AtomicReference<TextView> found = new AtomicReference<>();
            runOnMainSync(() -> found.set(find(activity.getWindow().getDecorView(), pattern)));
            if (found.get() != null) return found.get();
            Thread.sleep(200);
        }
        throw new IllegalStateException("Missing watch control matching " + pattern);
    }

    private static TextView find(View view, Pattern pattern) {
        if (!view.isShown()) return null;
        if (view instanceof TextView && pattern.matcher(((TextView) view).getText()).matches()) return (TextView) view;
        if (view instanceof ViewGroup) {
            ViewGroup parent = (ViewGroup) view;
            for (int i = 0; i < parent.getChildCount(); i++) {
                TextView match = find(parent.getChildAt(i), pattern);
                if (match != null) return match;
            }
        }
        return null;
    }

    private void captureSyntheticClock() throws Exception {
        // Capture only the synthetic activity content inside the test process.
        // Android's secure-window flag stays active throughout the exercise.
        AtomicReference<Bitmap> rendered = new AtomicReference<>();
        runOnMainSync(() -> {
            View content = activity.getWindow().getDecorView();
            Bitmap image = Bitmap.createBitmap(content.getWidth(), content.getHeight(), Bitmap.Config.ARGB_8888);
            content.draw(new Canvas(image));
            rendered.set(image);
        });
        Bitmap bitmap = rendered.get();
        try (FileOutputStream file = new FileOutputStream(new File(getTargetContext().getFilesDir(), "wear-next-change.png"))) {
            if (!bitmap.compress(Bitmap.CompressFormat.PNG, 100, file)) throw new IllegalStateException("PNG encoding failed");
        } finally { bitmap.recycle(); }
    }

    private static void pair(String code) throws Exception {
        HttpsURLConnection connection = (HttpsURLConnection) new URL("https://localhost:18443/fixture/pair").openConnection();
        try {
            connection.setRequestMethod("POST");
            connection.setInstanceFollowRedirects(false);
            connection.setConnectTimeout(5000);
            connection.setReadTimeout(5000);
            connection.setDoOutput(true);
            connection.setRequestProperty("Content-Type", "application/json");
            try (OutputStream body = connection.getOutputStream()) {
                body.write(new JSONObject().put("code", code).toString().getBytes(StandardCharsets.UTF_8));
            }
            if (connection.getResponseCode() != 200) throw new IllegalStateException("Fixture rejected displayed watch code");
        } finally { connection.disconnect(); }
    }
}
