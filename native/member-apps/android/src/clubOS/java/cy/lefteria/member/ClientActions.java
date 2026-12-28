package cy.lefteria.member;

import android.content.ComponentName;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.text.SpannableStringBuilder;
import android.text.Spanned;
import android.text.style.ForegroundColorSpan;
import android.text.style.RelativeSizeSpan;
import android.text.style.StyleSpan;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;

import cy.lefteria.play.PlayUpdates;

/** Club app entry points. Opening FootVers is independent of member and school authorization. */
final class ClientActions {
    private static final String CLUB = "cy.lefteria.os";
    private static final String FOOTVERS = "cy.lefteria.footvers";
    private final MemberActivity host;
    private final PlayUpdates updates;
    private Button launcher;
    private boolean foreground, returningFromStore;

    ClientActions(MemberActivity host) {
        this.host = host;
        updates = new PlayUpdates(host, CLUB, BuildConfig.VERSION_CODE);
    }

    void attach(LinearLayout stack) {
        if (!CLUB.equals(host.getPackageName())) return;
        // Use the ordinary member action so busy and detached screens cannot launch an app.
        launcher = host.button("FootVers", this::openFootVers);
        launcher.setSingleLine(false);
        launcher.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        launcher.setLineSpacing(dp(2), 1f);
        launcher.setMinHeight(dp(80));
        launcher.setPadding(dp(12), dp(12), dp(12), dp(12));
        launcher.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        Drawable logo = host.getDrawable(R.drawable.footvers);
        logo.setBounds(0, 0, dp(52), dp(52));
        launcher.setCompoundDrawablesRelative(logo, null, null, null);
        launcher.setCompoundDrawablePadding(dp(12));
        GradientDrawable surface = new GradientDrawable();
        surface.setCornerRadius(dp(14));
        surface.setStroke(dp(1), 0xff544327);
        surface.setColor(0xff191712);
        launcher.setBackground(new RippleDrawable(ColorStateList.valueOf(0x33f6bb38), surface, null));
        refreshLauncher();
        updates.attach(stack);
        host.button("Έλεγχος ενημέρωσης OS", updates::checkNow);
    }

    void foreground(boolean active) {
        foreground = active;
        if (active) refreshLauncher();
        updates.foreground(active);
    }

    void detach() {
        launcher = null;
        updates.detach();
    }

    private int dp(int value) {
        return Math.round(value * host.getResources().getDisplayMetrics().density);
    }

    private void refreshLauncher() {
        if (!foreground || launcher == null) return;
        // A signed-in return can rebuild home after onResume. Wait for the new card.
        render(verifiedTarget() != null, returningFromStore);
        returningFromStore = false;
    }

    private void render(boolean verified, boolean checked) {
        FootVersEntry entry = FootVersEntry.resolve(verified, BuildConfig.FOOTVERS_PLAY_PUBLISHED, checked);
        SpannableStringBuilder label = new SpannableStringBuilder("FootVers");
        int span = Spanned.SPAN_EXCLUSIVE_EXCLUSIVE;
        label.setSpan(new StyleSpan(Typeface.BOLD), 0, label.length(), span);
        label.setSpan(new RelativeSizeSpan(1.2f), 0, label.length(), span);
        label.append("\n");
        int detail = label.length();
        label.append(entry.detail);
        label.setSpan(new RelativeSizeSpan(.93f), detail, label.length(), span);
        label.setSpan(new ForegroundColorSpan(MemberActivity.MUTED), detail, label.length(), span);
        label.append("\n");
        int action = label.length();
        label.append(entry.action);
        label.setSpan(new ForegroundColorSpan(MemberActivity.ACCENT), action, label.length(), span);
        label.setSpan(new StyleSpan(Typeface.BOLD), action, label.length(), span);
        launcher.setText(label);
    }

    private void openFootVers() {
        if (!foreground || launcher == null || !CLUB.equals(host.getPackageName())) return;
        // Always verify on tap as well. A previous onResume result is only a label.
        ComponentName target = verifiedTarget();
        if (target != null) {
            try {
                // Construct a clean MAIN intent. No URL, referrer, token, phone or existing extras.
                host.startActivity(Intent.makeMainActivity(target));
                return;
            } catch (RuntimeException unavailable) {
                // Installation or visibility can change between resolution and launch.
                if (!BuildConfig.FOOTVERS_PLAY_PUBLISHED) {
                    refreshLauncher();
                    host.hint("Δεν άνοιξε το FootVers. Έλεγξε την εγκατάσταση και δοκίμασε ξανά.");
                    return;
                }
            }
        }
        if (!BuildConfig.FOOTVERS_PLAY_PUBLISHED) {
            render(false, true);
            return;
        }
        returningFromStore = PlayUpdates.openStore(host, FOOTVERS);
        if (!returningFromStore) {
            refreshLauncher();
            host.hint("Δεν άνοιξε η σελίδα του FootVers. Άνοιξε το Google Play ή δοκίμασε αργότερα.");
        }
    }

    private ComponentName verifiedTarget() {
        String pin = BuildConfig.FOOTVERS_SIGNING_SHA256;
        if (pin.length() != 64) return null;
        byte[] digest = new byte[32];
        for (int i = 0; i < digest.length; i++)
            digest[i] = (byte) Integer.parseInt(pin.substring(i * 2, i * 2 + 2), 16);
        PackageManager packages = host.getPackageManager();
        try {
            Intent launcher = packages.getLaunchIntentForPackage(FOOTVERS);
            ComponentName target = launcher == null ? null : launcher.getComponent();
            if (target == null || !FOOTVERS.equals(target.getPackageName()) ||
                    !packages.hasSigningCertificate(FOOTVERS, digest, PackageManager.CERT_INPUT_SHA256))
                return null;
            return target;
        } catch (RuntimeException unavailable) {
            return null;
        }
    }
}
