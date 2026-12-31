package cy.lefteria.member;

import android.app.Activity;
import android.app.Dialog;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioManager;
import android.media.MediaPlayer;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.*;

/** A local, modal player. The member activity can validate its session underneath. */
final class IntroDialog extends Dialog {
    private static final long LIMIT_MS = 6_000;
    private final Handler timer = new Handler(Looper.getMainLooper());
    private final Runnable finish;
    private final AudioManager audio;
    private final AudioFocusRequest focus;
    private VideoView video;
    private MediaPlayer player;
    private boolean ownsFocus, watchingRoute, stopped, hadWindowFocus;
    private final BroadcastReceiver unplugged = new BroadcastReceiver() {
        @Override public void onReceive(Context context, Intent intent) {
            if (AudioManager.ACTION_AUDIO_BECOMING_NOISY.equals(intent.getAction())) finish.run();
        }
    };

    IntroDialog(Activity activity, Runnable finish) {
        super(activity, android.R.style.Theme_Material_NoActionBar_Fullscreen);
        this.finish = finish;
        audio = activity.getSystemService(AudioManager.class);
        focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
                .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
                        .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build())
                .setWillPauseWhenDucked(true)
                .setOnAudioFocusChangeListener(change -> {
                    if (ownsFocus && change < 0) finish.run();
                }).build();
    }

    private int dp(int value) {
        return Math.round(value * getContext().getResources().getDisplayMetrics().density);
    }

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        Runnable startup = finish::run;
        timer.postDelayed(startup, 1_800);
        timer.postDelayed(finish, LIMIT_MS);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        getWindow().setWindowAnimations(0);
        getWindow().setVolumeControlStream(AudioManager.STREAM_MUSIC);
        setOnCancelListener(ignored -> finish.run());

        FrameLayout screen = new FrameLayout(getContext());
        screen.setBackgroundColor(Color.BLACK);
        video = new VideoView(getContext());
        video.setFocusable(false);
        video.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        screen.addView(video, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        ImageView fallback = new ImageView(getContext());
        fallback.setImageResource(R.drawable.member_header);
        screen.addView(fallback, new FrameLayout.LayoutParams(-1, dp(144), Gravity.CENTER));

        FrameLayout actions = new FrameLayout(getContext());
        actions.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(dp(20) + insets.getSystemWindowInsetLeft(), dp(20),
                    dp(20) + insets.getSystemWindowInsetRight(), dp(20) + insets.getSystemWindowInsetBottom());
            return insets;
        });
        actions.setPadding(dp(20), dp(20), dp(20), dp(20));
        Button skip = new Button(getContext());
        skip.setAllCaps(false);
        skip.setText("Παράλειψη");
        skip.setTextColor(Color.WHITE);
        skip.setTextSize(16);
        skip.setMinHeight(dp(48));
        skip.setPadding(dp(14), dp(8), dp(14), dp(8));
        var arrow = getContext().getDrawable(android.R.drawable.ic_media_next).mutate();
        arrow.setTint(MemberActivity.ACCENT);
        arrow.setBounds(0, 0, dp(18), dp(18));
        skip.setCompoundDrawablePadding(dp(6));
        skip.setCompoundDrawablesRelative(null, null, arrow, null);
        skip.setBackground(pill());
        skip.setOnClickListener(v -> finish.run());
        actions.addView(skip, new FrameLayout.LayoutParams(-2, -2, Gravity.END | Gravity.BOTTOM));
        screen.addView(actions, new FrameLayout.LayoutParams(-1, -1));
        setContentView(screen);

        // Manage focus once, when playback is ready, so a denied request can close the intro.
        video.setAudioAttributes(focus.getAudioAttributes());
        video.setAudioFocusRequest(AudioManager.AUDIOFOCUS_NONE);
        video.setOnErrorListener((mp, code, extra) -> { finish.run(); return true; });
        video.setOnCompletionListener(mp -> finish.run());
        video.setOnInfoListener((mp, info, extra) -> {
            if (info == MediaPlayer.MEDIA_INFO_VIDEO_RENDERING_START) {
                timer.removeCallbacks(startup);
                fallback.setVisibility(View.GONE);
            }
            return false;
        });
        video.setOnPreparedListener(mp -> {
            if (stopped) return;
            player = mp;
            try {
                if (!watchingRoute) {
                    IntentFilter changes = new IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY);
                    if (Build.VERSION.SDK_INT >= 33) {
                        getContext().registerReceiver(unplugged, changes, Context.RECEIVER_NOT_EXPORTED);
                    } else getContext().registerReceiver(unplugged, changes);
                    watchingRoute = true;
                }
                if (!ownsFocus) {
                    ownsFocus = audio != null &&
                            audio.requestAudioFocus(focus) == AudioManager.AUDIOFOCUS_REQUEST_GRANTED;
                }
                if (ownsFocus) {
                    video.start();
                    return;
                }
            } catch (RuntimeException unavailable) {
                // Use the same fallback as a denied focus request.
            }
            // VideoView still reads the player's dimensions after this listener returns.
            timer.post(finish);
        });
        video.setVideoURI(Uri.parse("android.resource://" + getContext().getPackageName() + "/" + R.raw.playerx_intro));
    }

    private GradientDrawable pill() {
        GradientDrawable background = new GradientDrawable();
        background.setColor(0xe5101010);
        background.setCornerRadius(dp(30));
        background.setStroke(dp(1), 0x803ffc10);
        return background;
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if (!focused && hadWindowFocus) finish.run();
        hadWindowFocus = focused;
    }

    @Override protected void onStop() {
        stopped = true;
        timer.removeCallbacksAndMessages(null);
        try {
            if (video != null) video.stopPlayback();
        } catch (IllegalStateException unavailable) {
            if (player != null) player.release();
        }
        player = null;
        if (watchingRoute) {
            watchingRoute = false;
            getContext().unregisterReceiver(unplugged);
        }
        if (ownsFocus) {
            ownsFocus = false;
            audio.abandonAudioFocusRequest(focus);
        }
        super.onStop();
    }
}
