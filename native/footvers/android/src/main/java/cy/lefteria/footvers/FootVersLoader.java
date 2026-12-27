package cy.lefteria.footvers;

import android.animation.ValueAnimator;
import android.content.Context;
import android.content.res.Resources;
import android.graphics.Color;
import android.graphics.ImageDecoder;
import android.graphics.drawable.AnimatedImageDrawable;
import android.graphics.drawable.Drawable;
import android.os.Handler;
import android.widget.ImageView;

import java.io.IOException;
import java.util.concurrent.Executor;

/** A cold-start view only. Network completion never waits for the artwork. */
final class FootVersLoader extends ImageView {
    private final Runnable finish;
    private final Executor decoder;

    FootVersLoader(Context context, Executor decoder, Runnable finish) {
        super(context);
        this.decoder = decoder;
        this.finish = finish;
        setBackgroundColor(Color.BLACK);
        setScaleType(ScaleType.FIT_CENTER);
        setContentDescription("Το FootVers ανοίγει…");
        setImageResource(R.drawable.loader_poster);
    }

    @Override protected void onAttachedToWindow() {
        super.onAttachedToWindow();
        // At most one loop. Slow connections then show the ordinary loading UI.
        postDelayed(finish, 4_800);
        if (!ValueAnimator.areAnimatorsEnabled()) return;

        Resources resources = getResources();
        Handler ui = getHandler();
        decoder.execute(() -> {
            try {
                Drawable image = ImageDecoder.decodeDrawable(
                        ImageDecoder.createSource(resources, R.drawable.loader_motion));
                ui.post(() -> {
                    if (isAttachedToWindow() && ValueAnimator.areAnimatorsEnabled()
                            && image instanceof AnimatedImageDrawable animation) {
                        setImageDrawable(animation);
                        animation.start();
                    }
                });
            } catch (IOException | RuntimeException unavailable) {
                // The bundled first frame is already in place.
            }
        });
    }

    @Override protected void onSizeChanged(int w, int h, int oldWidth, int oldHeight) {
        super.onSizeChanged(w, h, oldWidth, oldHeight);
        int side = Math.round(Math.min(330 * getResources().getDisplayMetrics().density, .84f * Math.min(w, h)));
        int x = (w - side) / 2, y = (h - side) / 2;
        setPadding(x, y, x, y);
    }

    @Override protected void onDetachedFromWindow() {
        removeCallbacks(finish);
        if (getDrawable() instanceof AnimatedImageDrawable animation) animation.stop();
        setImageDrawable(null);
        super.onDetachedFromWindow();
    }
}
