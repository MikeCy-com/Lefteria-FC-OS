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

    // A feed read and an unrelated post action can finish with different outcomes.
    // Only the read result and its validated cursor can suggest a retry.
    enum Read { IDLE, READY, PARTIAL, FAILED, LIMITED, CHANGED }
    enum Step {
        REFRESH("Ανανέωση"), RETRY("Δοκίμασε ξανά"), MORE("Περισσότερα"), RETRY_PAGE("Συνέχεια φόρτωσης"),
        STADIUM("Γήπεδο 3D"), EXPLORE("Εξερεύνηση"), FOR_YOU("Για εσένα"),
        SAVED("Αποθηκευμένα"), REPOSTS("Αναδημοσιεύσεις");
        final String label;
        Step(String label) { this.label = label; }
    }

    record Guide(int offset, String title, String detail, List<Step> actions) {
        Guide(String title, String detail, Step... actions) { this(-1, title, detail, Arrays.asList(actions)); }
    }

    static Guide guide(boolean signedIn, int channel, Read state, boolean empty, int next) {
        if (state == Read.IDLE || (!signedIn && channel != 0) || channel < 0 || channel > FeedPolicy.TAG) return null;
        if (next != -1 && (channel == 0 || next <= 0)) return null;
        if (state == Read.FAILED || state == Read.LIMITED) {
            String title = next > 0 ? "Δεν φορτώθηκε η επόμενη σελίδα"
                    : channel == 0 ? "Δεν φορτώθηκαν τα νέα" : "Δεν φορτώθηκαν οι αναρτήσεις";
            String detail = state == Read.LIMITED ? "Περίμενε λίγο πριν δοκιμάσεις ξανά."
                    : "Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.";
            return new Guide(next, title, detail, Arrays.asList(next > 0 ? Step.RETRY_PAGE : Step.RETRY));
        }
        if (state == Read.CHANGED)
            return new Guide("Η ροή άλλαξε", "Ανανέωσε για να δεις τις διαθέσιμες αναρτήσεις.", Step.REFRESH);
        if (state == Read.PARTIAL)
            return new Guide("Λείπουν κάποια νέα", "Δοκίμασε να τα φορτώσεις ξανά σε λίγο.", Step.REFRESH);
        if (next > 0) return new Guide(next, empty ? "Υπάρχουν κι άλλες σελίδες" : "",
                empty ? "Συνέχισε για να δεις αν υπάρχουν διαθέσιμες αναρτήσεις." : "", Arrays.asList(Step.MORE));
        if (!empty) return null;
        return switch (channel) {
            case 0 -> new Guide("Δεν υπάρχουν νέα αυτή τη στιγμή", "Εδώ θα βρεις τις ανακοινώσεις του συλλόγου.",
                    signedIn ? Step.FOR_YOU : Step.STADIUM, Step.REFRESH);
            case FeedPolicy.FOR_YOU -> new Guide("Δεν υπάρχουν προτάσεις ακόμη",
                    "Ανακάλυψε θέματα ή άνοιξε τις συλλογές σου.", Step.EXPLORE, Step.SAVED, Step.REPOSTS);
            case FeedPolicy.SAVED -> new Guide("Δεν υπάρχουν αποθηκευμένες αναρτήσεις",
                    "Πάτησε τον σελιδοδείκτη σε μια ανάρτηση για να τη βρεις εδώ.", Step.FOR_YOU, Step.REPOSTS);
            case FeedPolicy.REPOSTS -> new Guide("Καμία διαθέσιμη αναδημοσίευση",
                    "Εδώ θα βρεις τις αναρτήσεις που αναδημοσιεύεις.", Step.FOR_YOU, Step.SAVED);
            case FeedPolicy.FOLLOWING -> new Guide("Δεν υπάρχει κάτι νέο",
                    "Δες άλλα θέματα ή αναρτήσεις που προτείνουμε για εσένα.", Step.EXPLORE, Step.FOR_YOU);
            default -> new Guide("Δεν βρέθηκαν αναρτήσεις",
                    "Δοκίμασε άλλο θέμα στην Εξερεύνηση.", Step.EXPLORE, Step.FOR_YOU);
        };
    }
}
