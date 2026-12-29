package cy.lefteria.play;

import android.app.Activity;

import java.util.function.IntConsumer;

/** Unsigned development installations have no Play release channel. */
final class PlayLookup {
    private PlayLookup() {}

    static void query(Activity host, int installed, IntConsumer done) {
        done.accept(PlayDecision.UNKNOWN);
    }
}
