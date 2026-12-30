package cy.lefteria.footvers;

import java.util.Arrays;

import static cy.lefteria.footvers.FeedDestination.*;
import static cy.lefteria.footvers.FeedPolicy.*;

/** Compile with FeedDestination.java and FeedPolicy.java. No Android runtime or account. */
public final class FeedDestinationChecks {
    private static void expect(boolean result) {
        if (!result) throw new AssertionError("Unexpected FootVers destination");
    }

    public static void main(String[] args) {
        for (boolean posts : new boolean[]{true, false}) {
            for (boolean messages : new boolean[]{true, false}) {
                expect(dock(false, posts, messages).equals(Arrays.asList(FEED, STADIUM, SIGN_IN)));
                var member = dock(true, posts, messages);
                expect(member.contains(CREATE) == posts && member.contains(INBOX) == messages);
                expect(member.size() == 3 + (posts ? 1 : 0) + (messages ? 1 : 0));
                expect(member.get(0) == FEED && member.get(1) == WORLD && member.get(member.size()-1) == PROFILE);
            }
        }
        expect(dock(true, true, true).equals(Arrays.asList(FEED, WORLD, CREATE, INBOX, PROFILE)));
        for (int channel : new int[]{0, FOR_YOU, FOLLOWING}) {
            expect(root(true, channel, FOLLOWING) == channel);
            for (int detail : new int[]{SAVED, REPOSTS, TOPICS, TAG}) {
                expect(root(true, detail, channel) == channel);
                expect(root(false, detail, channel) == 0);
                expect(root(true, detail, TAG) == FOR_YOU);
            }
        }
        System.out.println("FootVers · guest, feature controls and channel return passed.");
    }
}
