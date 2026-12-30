package cy.lefteria.footvers;

import java.util.Arrays;

import static cy.lefteria.footvers.FeedDestination.*;
import static cy.lefteria.footvers.FeedPolicy.*;

/** Compile with FeedDestination.java and FeedPolicy.java. No Android runtime or account. */
public final class FeedDestinationChecks {
    private static void expect(boolean result) {
        if (!result) throw new AssertionError("Unexpected FootVers destination");
    }

    private static void guides() {
        expect(guide(false, 0, Read.READY, true, -1).actions().equals(Arrays.asList(Step.STADIUM, Step.REFRESH)));
        expect(guide(true, 0, Read.READY, true, -1).actions().equals(Arrays.asList(Step.FOR_YOU, Step.REFRESH)));
        expect(guide(false, 0, Read.PARTIAL, false, -1).actions().equals(Arrays.asList(Step.REFRESH)));
        expect(guide(false, 0, Read.FAILED, true, -1).actions().equals(Arrays.asList(Step.RETRY)));
        expect(guide(false, 0, Read.READY, false, -1) == null);
        expect(guide(false, 0, Read.READY, true, 20) == null);
        for (int channel : new int[]{FOR_YOU, FOLLOWING, SAVED, REPOSTS, TOPICS, TAG}) {
            for (Read state : Read.values()) expect(guide(false, channel, state, true, -1) == null);
            expect(guide(true, channel, Read.IDLE, true, -1) == null);
            expect(guide(true, channel, Read.READY, false, -1) == null);
            expect(guide(true, channel, Read.READY, true, 20).actions().equals(Arrays.asList(Step.MORE)));
            expect(guide(true, channel, Read.READY, false, 40).actions().equals(Arrays.asList(Step.MORE)));
            for (Read issue : new Read[]{Read.FAILED, Read.LIMITED}) {
                Guide retry = guide(true, channel, issue, false, 20);
                expect(retry.actions().equals(Arrays.asList(Step.RETRY_PAGE)) && retry.offset() == 20);
                expect(!retry.equals(guide(true, channel, issue, false, 40)));
                expect(!retry.equals(guide(true, channel, Read.READY, false, 20)));
                expect(guide(true, channel, issue, true, -1).actions().equals(Arrays.asList(Step.RETRY)));
            }
        }
        expect(guide(true, FOR_YOU, Read.READY, true, -1).actions()
                .equals(Arrays.asList(Step.EXPLORE, Step.SAVED, Step.REPOSTS)));
        expect(guide(true, SAVED, Read.READY, true, -1).actions().equals(Arrays.asList(Step.FOR_YOU, Step.REPOSTS)));
        expect(guide(true, REPOSTS, Read.READY, true, -1).actions().equals(Arrays.asList(Step.FOR_YOU, Step.SAVED)));
        expect(guide(true, TAG, Read.READY, true, -1).actions().equals(Arrays.asList(Step.EXPLORE, Step.FOR_YOU)));
        expect(guide(true, TAG, Read.CHANGED, true, -1).actions().equals(Arrays.asList(Step.REFRESH)));
    }

    public static void main(String[] args) {
        guides();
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
