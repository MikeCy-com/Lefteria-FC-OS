package cy.lefteria.footvers;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

/** Only the feed is a root. The other destinations open over it and retain its channel. */
enum FeedDestination {
    FEED("Feed"), WORLD("Χάρτης"), CREATE("Ανάρτηση"), INBOX("Μηνύματα"),
    PROFILE("Προφίλ"), STADIUM("Γήπεδο"), SIGN_IN("Σύνδεση");

    final String label;
    FeedDestination(String label) { this.label = label; }

    static List<FeedDestination> dock(boolean signedIn, boolean posts, boolean messages) {
        if (!signedIn) return Arrays.asList(FEED, STADIUM, SIGN_IN);
        List<FeedDestination> result = new ArrayList<>();
        result.add(FEED);
        result.add(WORLD);
        if (posts) result.add(CREATE);
        if (messages) result.add(INBOX);
        result.add(PROFILE);
        return result;
    }

    /** Never restore a collection, tag or previous account as the root. */
    static int root(boolean signedIn, int selected, int previous) {
        if (!signedIn) return 0;
        if (selected >= 0 && selected <= FeedPolicy.FOLLOWING) return selected;
        return previous >= 0 && previous <= FeedPolicy.FOLLOWING ? previous : FeedPolicy.FOR_YOU;
    }
}
