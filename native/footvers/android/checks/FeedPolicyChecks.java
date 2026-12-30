package cy.lefteria.footvers;

import java.io.IOException;
import java.util.Arrays;

import static cy.lefteria.footvers.FeedPolicy.*;
import static cy.lefteria.footvers.FeedPolicy.Mark.REPOST;
import static cy.lefteria.footvers.FeedPolicy.Mark.SAVE;

/** No Android runtime, account, network access or production data. */
public final class FeedPolicyChecks {
    private static int checks;
    private static void expect(boolean condition) {
        if (!condition) throw new AssertionError("Feed check " + (checks + 1));
        checks++;
    }

    private interface Read { void run() throws IOException; }
    private static void rejects(Read read) {
        try { read.run(); throw new AssertionError("Malformed input was accepted"); }
        catch (IOException expected) { checks++; }
    }

    private static Post post(Object saved, Object reposted, Object canRepost) {
        return new Post("post", 7, true, false, "public", "author", saved, reposted, canRepost);
    }

    private static void collections() throws IOException {
        expect(view(FOR_YOU).equals("for-you"));
        expect(view(FOLLOWING).equals("following"));
        expect(view(SAVED).equals("saved"));
        expect(view(REPOSTS).equals("reposts"));
        rejects(() -> view(0));
        expect(view(TOPICS).equals("topics") && view(TAG).equals("tag"));
        rejects(() -> view(7));
        Post fresh = post(false, false, true), marked = post(true, true, true);
        expect(fresh.belongs(FOR_YOU) && fresh.belongs(FOLLOWING));
        expect(!fresh.belongs(SAVED) && !fresh.belongs(REPOSTS));
        expect(marked.belongs(SAVED) && marked.belongs(REPOSTS));
        expect(!marked.belongs(0));
        expect(!post("true", "true", 1).belongs(SAVED));
        expect(!post("true", "true", 1).belongs(REPOSTS));
        expect(!post(null, null, null).allows(SAVE, true, true));
        expect(!post(null, null, null).allows(REPOST, false, true));
        expect(fresh.allows(SAVE, true, false) && !fresh.allows(SAVE, false, true));
        expect(fresh.allows(REPOST, true, true) && !fresh.allows(REPOST, true, false));
        expect(!post(false, false, "true").allows(REPOST, true, true));
        expect(!marked.allows(REPOST, true, true) && marked.allows(SAVE, false, false));
        expect(post(false, true, false).allows(REPOST, false, false));
        for (String audience : new String[]{"friends", "followers", "public"}) {
            Post mine = new Post("mine", 1, true, true, audience, null, false, false, true);
            expect(mine.allows(SAVE, true, false) && !mine.allows(REPOST, true, true));
        }
        Post friends = new Post("p", 1, true, false, "friends", "a", true, false, true);
        expect(friends.belongs(SAVED) && !friends.allows(REPOST, true, true));
        for (Post invalid : new Post[]{
                new Post("p", 1, true, false, "private", "a", true, true, true),
                new Post("p", 0, true, false, "public", "a", true, true, true),
                new Post("p", 1, false, false, "public", "a", true, true, true)}) {
            expect(!invalid.belongs(SAVED) && !invalid.belongs(REPOSTS));
            expect(!invalid.allows(REPOST, false, true) && !invalid.allows(SAVE, false, true));
        }
    }

    private static void receipts() {
        Post fresh = post(false, false, true), saved = post(true, false, true), shared = post(false, true, false);
        expect(fresh.confirms(saved, SAVE, true) && !fresh.confirms(saved, REPOST, true));
        expect(fresh.confirms(shared, REPOST, true) && !fresh.confirms(shared, SAVE, true));
        expect(saved.confirms(fresh, SAVE, false) && shared.confirms(fresh, REPOST, false));
        expect(!shared.confirms(post(false, null, null), REPOST, false));
        expect(!fresh.confirms(null, SAVE, true));
        for (Post invalid : new Post[]{
                new Post("other", 7, true, false, "public", "author", true, true, true),
                new Post("post", 8, true, false, "public", "author", true, true, true),
                new Post("post", 7, false, false, "public", "author", true, true, true),
                new Post("post", 7, true, true, "public", "author", true, true, true),
                new Post("post", 7, true, false, "friends", "author", true, true, true),
                new Post("post", 7, true, false, "public", "other", true, true, true),
                new Post("post", 7, true, false, "public", null, true, true, true)}) {
            expect(!fresh.sameRevision(invalid));
            expect(!fresh.confirms(invalid, SAVE, true) && !fresh.confirms(invalid, REPOST, true));
        }
        Object scope = new Object();
        expect(sameView(scope, scope, SAVED, SAVED, "first", "first"));
        expect(!sameView(scope, new Object(), SAVED, SAVED, "first", "first"));
        expect(!sameView(scope, scope, SAVED, REPOSTS, "first", "first"));
        expect(!sameView(scope, scope, SAVED, SAVED, "first", "second"));
        expect(!sameView(scope, scope, SAVED, SAVED, "first", null));
    }

    private static void laterPageReceipts() throws IOException {
        // A clip has no photo slots. Saving or reposting it must keep the original page for playback.
        MediaPosition clip = new MediaPosition();
        clip.sourceOffset = next(0, 20, 20);
        for (Mark mark : new Mark[]{SAVE, REPOST}) {
            Post marked = post(mark == SAVE, mark == REPOST, true);
            expect(post(false, false, true).confirms(marked, mark, true) && marked.belongs(FOR_YOU));
            MediaPosition receipt = new MediaPosition();
            receipt.retainPosition(clip);
            expect(receipt.sourceOffset == 20 && receipt.photo == 0);
            MediaPosition refreshed = new MediaPosition();
            refreshed.retainPosition(receipt);
            expect(refreshed.sourceOffset == 20);
        }
        MediaPosition album = new MediaPosition();
        album.sourceOffset = 20;
        album.slots = new int[]{4, 2};
        album.photo = 1;
        MediaPosition receipt = new MediaPosition();
        receipt.slots = new int[]{4, 2};
        receipt.retainPosition(album);
        expect(receipt.sourceOffset == 20 && receipt.photo == 1);
        receipt.slots = new int[]{2, 4};
        receipt.retainPosition(album);
        expect(receipt.sourceOffset == 20 && receipt.photo == 0);
    }

    private static void paging() throws IOException {
        Paging pages = new Paging();
        expect(!pages.nearEnd(0, 0));
        pages.received(next(0, 20, 20), true);
        expect(!pages.nearEnd(16, 20) && pages.nearEnd(17, 20));
        pages.request();
        expect(!pages.nearEnd(19, 20) && pages.next == 20);
        // A transient failure leaves the same offset for an explicit GET only.
        pages.request();
        expect(pages.next == 20 && !pages.nearEnd(19, 20));
        pages.received(next(20, 20, 40), false);
        expect(!pages.nearEnd(0, 0) && pages.next == 40);
        expect(!pages.nearEnd(19, 20) && pages.next == 40);
        pages.received(next(40, 20, 60), true);
        expect(pages.nearEnd(39, 40));
        pages.received(-1, false);
        expect(!pages.nearEnd(39, 40) && pages.next == -1);
        pages.received(next(0, 20, 20), true);
        expect(pages.nearEnd(19, 20));
        expect(next(20, 1, null) == -1);
        expect(next(9980, 20, 10000) == 10000);
        rejects(() -> next(0, 21, null));
        rejects(() -> next(0, 0, 20));
        rejects(() -> next(0, 20, "20"));
        rejects(() -> next(20, 20, 20));
        rejects(() -> next(20, 20, 60));
        rejects(() -> next(10000, 20, 10020));
    }

    public static void main(String[] args) throws IOException {
        collections();
        receipts();
        laterPageReceipts();
        paging();
        Object[] photos = {4, 1, 3};
        expect(Arrays.equals(slots(photos), new int[]{4, 1, 3}));
        expect(Arrays.equals(gallery(photos, true, false), new int[]{4, 1, 3}));
        expect(Arrays.equals(gallery(photos, false, false), new int[]{4}));
        expect(gallery(photos, true, true).length == 0 && gallery(photos, false, true).length == 0);
        expect(gallery(new Object[]{1, 1}, true, false).length == 0);
        expect(gallery(new Object[]{1, 5}, false, false).length == 0);
        expect(gallery(new Object[]{2}, true, false).length == 1);
        expect(slots(new Object[]{1, 2, 3, 4}).length == 4 && slots(new Object[]{}).length == 0);
        for (Object[] invalid : new Object[][]{{0}, {-1}, {5}, {"2"}, {1.0}, {null}, {1, 2, 1}, {1, 2, 3, 4, 5}})
            rejects(() -> slots(invalid));
        System.out.println("Passed " + checks + " FootVers feed checks for marks, receipts, paging and photo slots.");
    }
}
