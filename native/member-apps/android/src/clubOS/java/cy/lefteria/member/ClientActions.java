package cy.lefteria.member;

import android.content.ComponentName;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.widget.LinearLayout;

import cy.lefteria.play.PlayUpdates;

/** Club app entry points. Opening FootVers is independent of member and school authorization. */
final class ClientActions {
    private static final String CLUB = "cy.lefteria.os";
    private static final String FOOTVERS = "cy.lefteria.footvers";
    private final MemberActivity host;
    private final PlayUpdates updates;

    ClientActions(MemberActivity host) {
        this.host = host;
        updates = new PlayUpdates(host, CLUB, BuildConfig.VERSION_CODE);
    }

    void attach(LinearLayout stack) {
        if (!CLUB.equals(host.getPackageName())) return;
        host.button("Άνοιγμα FootVers", this::openFootVers);
        updates.attach(stack);
        host.button("Έλεγχος ενημέρωσης OS", updates::checkNow);
    }

    void foreground(boolean active) { updates.foreground(active); }
    void detach() { updates.detach(); }

    private void openFootVers() {
        if (launchInstalled()) return;
        if (!BuildConfig.FOOTVERS_PLAY_PUBLISHED) {
            host.hint("Δεν βρέθηκε επαληθευμένη εγκατάσταση του FootVers. Η σελίδα του στο Google Play δεν είναι ακόμη διαθέσιμη.");
        } else if (!PlayUpdates.openStore(host, FOOTVERS)) {
            host.hint("Δεν άνοιξε η σελίδα του FootVers. Άνοιξε το Google Play ή δοκίμασε αργότερα.");
        }
    }

    private boolean launchInstalled() {
        String pin = BuildConfig.FOOTVERS_SIGNING_SHA256;
        if (pin.length() != 64) return false;
        byte[] digest = new byte[32];
        for (int i = 0; i < digest.length; i++)
            digest[i] = (byte) Integer.parseInt(pin.substring(i * 2, i * 2 + 2), 16);
        PackageManager packages = host.getPackageManager();
        try {
            Intent launcher = packages.getLaunchIntentForPackage(FOOTVERS);
            ComponentName target = launcher == null ? null : launcher.getComponent();
            if (target == null || !FOOTVERS.equals(target.getPackageName()) ||
                    !packages.hasSigningCertificate(FOOTVERS, digest, PackageManager.CERT_INPUT_SHA256))
                return false;
            // Construct a clean MAIN intent. No URL, referrer, token, phone or existing extras.
            host.startActivity(Intent.makeMainActivity(target));
            return true;
        } catch (RuntimeException unavailable) {
            // Installation or visibility can change between resolution and launch.
            return false;
        }
    }
}
