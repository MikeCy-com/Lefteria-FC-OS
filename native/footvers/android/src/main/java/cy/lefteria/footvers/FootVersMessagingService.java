package cy.lefteria.footvers;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.os.Build;
import android.util.Base64;

import com.google.firebase.FirebaseOptions;
import com.google.firebase.messaging.FirebaseMessagingService;
import com.google.firebase.messaging.RemoteMessage;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;

/** A data-only wakeup cannot supply notification content, a destination or account information. */
public final class FootVersMessagingService extends FirebaseMessagingService {
    private static final String CHANNEL = "footvers_activity";
    private static final int NOTICE = 1;

    private static SharedPreferences consent(Context context) {
        return context.getSharedPreferences("footvers_alerts", Context.MODE_PRIVATE);
    }

    private static String fingerprint(String registration) throws Exception {
        byte[] digest = MessageDigest.getInstance("SHA-256").digest(registration.getBytes(StandardCharsets.UTF_8));
        return Base64.encodeToString(digest, Base64.NO_WRAP);
    }

    static synchronized void remember(Context context, String revision, String registration) throws Exception {
        consent(context).edit().putString("revision", revision).putString("device", fingerprint(registration))
                .putLong("since", System.currentTimeMillis()).apply();
    }

    // Read only the local consent marker. This does not fetch or rotate a token.
    static synchronized boolean matchesRegistration(Context context, String revision) {
        SharedPreferences local = consent(context);
        return revision.equals(local.getString("revision", null)) && local.contains("device");
    }

    static synchronized void silence(Context context) {
        consent(context).edit().clear().apply();
        context.getSystemService(NotificationManager.class).cancel(NOTICE);
    }

    static boolean permitted(Context context) {
        if (Build.VERSION.SDK_INT >= 33 && context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)
                != PackageManager.PERMISSION_GRANTED) return false;
        NotificationManager manager = context.getSystemService(NotificationManager.class);
        NotificationChannel channel = manager.getNotificationChannel(CHANNEL);
        return manager.areNotificationsEnabled() && (channel == null || channel.getImportance() != NotificationManager.IMPORTANCE_NONE);
    }

    @Override public void onNewToken(String registration) {
        // Token rotation requires a fresh explicit save. Never enroll a later user.
        synchronized (FootVersMessagingService.class) {
            try {
                if (fingerprint(registration).equals(consent(this).getString("device", null))) return;
            } catch (Exception ignored) { /* Fail closed. */ }
            silence(this);
        }
    }

    @Override public void onMessageReceived(RemoteMessage message) {
        try {
            String revision = consent(this).getString("revision", null);
            if (revision == null || !permitted(this) || message.getNotification() != null || message.getTtl() != 0
                    || message.getSentTime() < consent(this).getLong("since", Long.MAX_VALUE)
                    || message.getData().size() != 1 || !CHANNEL.equals(message.getData().get("kind"))) return;
            FirebaseOptions options = FirebaseOptions.fromResource(this);
            if (options == null || message.getFrom() == null || !message.getFrom().equals(options.getGcmSenderId())) return;
            SessionVault vault = new SessionVault(this);
            String session = vault.restore();
            if (session == null) return;
            ClubApi.AlertChoices current = ClubApi.alerts(session);
            if (!current.available || !(current.messages || current.meetups) || !revision.equals(current.revision)) return;
            synchronized (FootVersMessagingService.class) {
                if (!revision.equals(consent(this).getString("revision", null))
                        || !permitted(this) || !session.equals(vault.restore())) return;
                NotificationManager manager = getSystemService(NotificationManager.class);
                manager.createNotificationChannel(new NotificationChannel(CHANNEL, "Δραστηριότητα FootVers",
                        NotificationManager.IMPORTANCE_DEFAULT));
                PendingIntent open = PendingIntent.getActivity(this, 0,
                        new Intent(this, FootVersActivity.class).setAction(Intent.ACTION_MAIN), PendingIntent.FLAG_IMMUTABLE);
                manager.notify(NOTICE, new Notification.Builder(this, CHANNEL)
                        .setSmallIcon(android.R.drawable.stat_notify_chat).setContentTitle("FootVers")
                        .setContentText("Υπάρχει νέα δραστηριότητα.").setContentIntent(open)
                        .setAutoCancel(true).setLocalOnly(true).setVisibility(Notification.VISIBILITY_SECRET).build());
            }
        } catch (Exception unavailable) {
            // No fallback, queued retry or provider data in logs.
        }
    }
}
