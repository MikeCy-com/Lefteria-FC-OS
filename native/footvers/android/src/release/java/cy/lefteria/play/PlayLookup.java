package cy.lefteria.play;

import android.app.Activity;

import com.google.android.play.core.appupdate.AppUpdateInfo;
import com.google.android.play.core.appupdate.AppUpdateManagerFactory;
import com.google.android.play.core.install.model.UpdateAvailability;

import java.util.function.IntConsumer;

/** Only Google Play decides whether this install is eligible for a published update. */
final class PlayLookup {
    private PlayLookup() {}

    static void query(Activity host, int installed, IntConsumer done) {
        String expected = host.getPackageName();
        AppUpdateManagerFactory.create(host.getApplicationContext()).getAppUpdateInfo()
                .addOnCompleteListener(host, task -> {
                    AppUpdateInfo info = task.isSuccessful() ? task.getResult() : null;
                    if (info == null) { done.accept(PlayDecision.UNKNOWN); return; }
                    int state = info.updateAvailability();
                    done.accept(PlayDecision.offered(expected, info.packageName(), installed,
                            info.availableVersionCode(), state == UpdateAvailability.UPDATE_AVAILABLE,
                            state == UpdateAvailability.UPDATE_NOT_AVAILABLE));
                });
    }
}
