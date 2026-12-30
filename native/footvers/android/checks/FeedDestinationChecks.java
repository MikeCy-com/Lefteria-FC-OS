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

    private static void returns() {
        expect(collections(false).isEmpty());
        expect(collections(true).equals(Arrays.asList(SAVED, REPOSTS, TOPICS)));
        Route route = new Route();
        Place post = new Place(FOLLOWING, "item", 3);
        expect(route.move(true, FOLLOWING, SAVED, post) == null);
        expect(route.move(true, SAVED, REPOSTS, new Place(FOR_YOU, "other", 3)) == null);
        expect(route.move(true, REPOSTS, TOPICS, null) == null);
        expect(route.move(true, TOPICS, TAG, null) == null && route.root() == FOLLOWING);
        Place target = route.move(true, TAG, FOLLOWING, null);
        expect(post.equals(target));
        expect(target.matches(true, FOLLOWING, "item", 3));
        expect(!target.matches(false, FOLLOWING, "item", 3));
        expect(!target.matches(true, FOR_YOU, "item", 3));
        expect(!target.matches(true, FOLLOWING, "other", 3));
        expect(!target.matches(true, FOLLOWING, "item", 4));
        expect(route.move(true, TAG, FOLLOWING, null) == null); // consumed even if missing
        route.move(true, FOLLOWING, TOPICS, post);
        expect(route.move(true, TOPICS, FOR_YOU, null) == null);
        route.move(true, FOR_YOU, SAVED, post); // stale row from another root
        expect(route.move(true, SAVED, FOR_YOU, null) == null);
        route.move(true, FOLLOWING, REPOSTS, null);
        expect(route.root() == FOLLOWING && route.move(true, REPOSTS, FOLLOWING, null) == null);
        Place news = new Place(0, "club:photo:42", 0);
        route.move(true, 0, TAG, news);
        expect(news.equals(route.move(true, TAG, 0, null)));
        expect(news.matches(true, 0, "club:photo:42", 0));
        expect(!news.matches(true, 0, "club:event:42", 0));
        expect(!news.matches(true, 0, "other:photo:42", 0));
        route.move(true, FOLLOWING, SAVED, post);
        route.reset();
        expect(route.root() == 0 && route.move(true, SAVED, FOLLOWING, null) == null);
        route.move(true, FOLLOWING, SAVED, post);
        expect(route.move(false, SAVED, FOLLOWING, null) == null && route.root() == 0);
    }

    private static void finder() {
        expect(Tool.menu(false, false, true, true, "activity").equals(Arrays.asList(Tool.SIGN_IN, Tool.UPDATES)));
        expect(Tool.menu(false, true, true, true, "").isEmpty());
        expect(Tool.menu(true, true, true, true, "activity")
                .equals(Arrays.asList(Tool.SAVED, Tool.REPOSTS, Tool.TOPICS)));
        var all = Tool.menu(true, false, true, true, "");
        expect(all.equals(Tool.menu(true, false, true, true, "   \t")));
        expect(all.contains(Tool.SIGN_OUT) && !all.contains(Tool.SIGN_IN));
        for (Tool tool : all) {
            if (tool != Tool.SIGN_OUT) expect(Tool.menu(true, false, true, true, tool.title).contains(tool));
        }
        expect(Tool.menu(true, false, true, true, "  αΚοΛοΥΘΕΙΣ ").equals(Arrays.asList(Tool.TOPICS)));
        expect(Tool.menu(true, false, true, true, "ακολουθείσ").equals(Arrays.asList(Tool.TOPICS)));
        expect(Tool.menu(true, false, true, true, "μηνυ\u0301ματα").equals(Arrays.asList(Tool.INBOX)));
        expect(Tool.menu(true, false, true, true, "Activity").equals(Arrays.asList(Tool.ACTIVITY)));
        expect(Tool.menu(true, false, true, true, "DISCOVERY").equals(Arrays.asList(Tool.DISCOVER)));
        expect(Tool.menu(true, false, true, true, "  map  ΛΕΜΕΣΟΣ").equals(Arrays.asList(Tool.WORLD)));
        expect(Tool.menu(true, false, true, true, "bookmarks").equals(Arrays.asList(Tool.SAVED)));
        expect(Tool.menu(true, false, true, true, "update").equals(Arrays.asList(Tool.UPDATES)));
        expect(Tool.menu(true, false, true, false, "inbox").isEmpty());
        expect(Tool.menu(true, false, false, true, "ΙΣΤΟΡΙΕΣ").isEmpty());
        expect(Tool.menu(true, false, false, false, "Αποσύνδεση").isEmpty());
        expect(Tool.menu(true, false, true, true, "unknown choice").isEmpty());
    }

    private static void dockLayout() {
        for (FeedDestination item : values()) {
            expect(!item.caption(false).isEmpty() && !item.caption(true).isEmpty());
            expect(item.active(false) == (item == FEED) && !item.active(true));
        }
        expect(FEED.caption(false).equals("Feed") && FEED.caption(true).equals("Πίσω στη ροή"));
        expect(CREATE.caption(false).equals("Ανάρτηση") && CREATE.caption(true).equals("Ανάρτηση"));

        // Measurements include each control's own symbol, label, gap and padding.
        int[] natural = {36, 57, 78, 93, 52};
        DockFit exact = fitDock(natural, 328, 48);
        expect(!exact.overflow() && Arrays.equals(exact.widths(), new int[]{48, 57, 78, 93, 52}));
        DockFit narrow = fitDock(natural, 327, 48);
        expect(narrow.overflow() && Arrays.equals(narrow.widths(), exact.widths()));
        DockFit expanded = fitDock(natural, 383, 48);
        expect(!expanded.overflow() && Arrays.equals(expanded.widths(), new int[]{59, 68, 89, 104, 63}));
        expect(Arrays.stream(fitDock(natural, 384, 48).widths()).sum() == 384);
        expect(!fitDock(new int[]{25, 30, 30}, 144, 48).overflow());
        expect(fitDock(new int[]{25, 30, 30}, 143, 48).overflow());
        expect(fitDock(new int[]{30, 30, 30}, 240, 96).overflow());
        expect(fitDock(new int[]{76, 80, 110, 125, 94}, 383, 48).overflow());
        expect(fitDock(new int[]{146, 151, 220, 275, 177}, 320, 48).widths()[3] == 275);
        expect(fitDock(natural, 0, 48).widths().length == natural.length);
        expect(natural[0] == 36 && natural[4] == 52);

        var tabs = dock(true, true, true);
        DockWindow view = new DockWindow(240, 56, 410, 56, false, tabs);
        expect(view.equals(new DockWindow(240, 56, 410, 56, false, dock(true, true, true))));
        expect(!view.equals(new DockWindow(225, 56, 410, 56, false, tabs)));
        expect(!view.equals(new DockWindow(240, 56, 420, 56, false, tabs)));
        expect(!view.equals(new DockWindow(240, 56, 410, 56, true, tabs)));
        expect(!view.equals(new DockWindow(240, 56, 410, 56, false, dock(true, false, true))));
        expect(view.reveal(145, 0, 68) == 0 && view.reveal(0, 342, 410) == 170);
        expect(view.reveal(80, 120, 188) == 80 && view.reveal(170, 120, 188) == 120);
    }

    public static void main(String[] args) {
        dockLayout();
        finder();
        returns();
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
        System.out.println("FootVers · dock sizing and captions, guest, tool finder, feature controls, collection routing and fresh-page return passed.");
    }
}
