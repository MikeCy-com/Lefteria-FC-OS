package cy.lefteria.footvers;

import java.io.IOException;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.DiscoveryPolicy.*;

/** Exercises production view / receipt rules without a device, live service or account. */
public final class DiscoveryPolicyChecks {
    private static final UUID MEMBER = UUID.fromString("11111111-2222-4333-a444-555555555555");
    private static final String POST = "21111111-2222-4333-a444-555555555555";
    private static final String VIDEO = "31111111-2222-4333-a444-555555555555";
    private static final String PATH = "/api/mobile/fan-community/social/posts/" + POST + "/video/" + VIDEO + "/content";
    private static int checked;

    private static void expect(boolean result) {
        if (!result) throw new AssertionError("Discovery check " + (checked + 1));
        checked++;
    }

    private interface Read { void run() throws IOException; }
    private static void rejects(Read read) {
        try { read.run(); throw new AssertionError("Expected malformed input to fail"); }
        catch (IOException expected) { checked++; }
    }

    private static void topics() throws IOException {
        expect("ματσ".equals(tag(" #ΜΑΤΣ ")));
        expect(matchesTopic("ποδόσφαιρο", "#ΠΟΔΟΣ"));
        expect(matchesTopic("λίγκα_1", "ιγκα_1"));
        expect(matchesTopic("club", "#"));
        expect(!matchesTopic("ποδόσφαιρο", "γήπεδο"));
        expect(!matchesTopic("goal", "a/b"));
        expect("φίλαθλοσ".equals(tag("φι\u0301λαθλος")));
        expect("goal_42".equals(tag("GOAL_42")));
        expect("a".repeat(64).equals(tag("a".repeat(64))));
        for (String invalid : new String[]{null, "", "#", "##abc", "A B", "a".repeat(65), "ABC&tag=x",
                "%2F", "a/b", "α;β", "fοο⚽", "京都", "\u03a2"}) expect(tag(invalid) == null);
        expect(tags(new String[]{"goal", "ματσ"}, 8).size() == 2);
        rejects(() -> tags(new String[]{"goal", "goal"}, 8));
        rejects(() -> tags(new Object[]{"goal", true}, 8));
        rejects(() -> tags(new String[]{"GOAL"}, 8));
        rejects(() -> tags(new String[]{"α", "β"}, 1));
        String[] empty = {}, goal = {"goal"}, club = {"club"}, both = {"club", "goal"};
        rejects(() -> new Interests(-1, empty, empty));
        rejects(() -> new Interests("1", empty, empty));
        rejects(() -> new Interests(0, goal, empty));
        rejects(() -> new Interests(2, goal, both));
        Interests initial = new Interests(0, empty, empty);
        expect(!initial.allows("goal", "clear"));
        expect(!initial.allows("goal", "report"));
        expect(!initial.allows("#goal", "mute"));
        Interests first = new Interests(1, goal, empty);
        expect(initial.confirms("goal", "follow", first));
        expect(!first.allows("goal", "follow"));
        expect(!first.confirms("goal", "mute", new Interests(3, empty, goal)));
        expect(!first.confirms("goal", "mute", new Interests(2, club, goal)));
        expect(!first.confirms("club", "follow", new Interests(2, new String[]{"goal", "club"}, empty)));
        expect(first.confirms("club", "follow", new Interests(2, both, empty)));
        expect(first.confirms("goal", "clear", new Interests(2, empty, empty)));
        Interests hidden = new Interests(2, empty, goal);
        expect(first.confirms("goal", "mute", hidden));
        expect(hidden.suggestions(null) == null && hidden.allows("goal", "clear"));
        expect(hidden.suggestions(tags(goal, 8)).isEmpty());
        expect(hidden.suggestions(tags(both, 8)).equals(tags(club, 8)));
        expect(hidden.confirms("goal", "follow", new Interests(3, goal, empty)));
        String[] fifty = new String[50];
        for (int i = 0; i < fifty.length; i++) fifty[i] = "tag" + i;
        expect(!new Interests(50, fifty, empty).allows("goal", "follow"));
        expect(new Interests(50, fifty, empty).allows("tag0", "mute"));
        expect(!new Interests(Integer.MAX_VALUE, empty, empty).allows("goal", "mute"));
    }

    private static FeedPolicy.Post post(boolean regular, boolean mine, String audience, String author) {
        return new FeedPolicy.Post(POST, 3, regular, mine, audience, author, true, false, false);
    }

    private static void clips() {
        FeedPolicy.Post regular = post(true, false, "friends", MEMBER.toString());
        expect(peerProjection("private", false, false, 0, false));
        expect(peerProjection("private", true, true, 7, false));
        expect(!peerProjection("private", true, false, 7, false));
        expect(!peerProjection("private", false, true, 0, false));
        expect(!peerProjection("private", false, false, 1, false));
        expect(!peerProjection("private", true, true, 0, false));
        expect(!peerProjection("paid", true, true, 7, false));
        expect(!peerProjection("private", true, true, 7, true));
        expect(author(regular, MEMBER));
        expect(!author(regular, UUID.fromString(POST)));
        expect(!author(post(true, true, "public", MEMBER.toString()), MEMBER));
        expect(!author(post(true, false, "public", null), MEMBER));
        expect(regular.belongs(FeedPolicy.TOPICS) && regular.belongs(FeedPolicy.TAG));
        expect(clip(regular, PATH, 0, false));
        expect(selected(regular, PATH, POST, 3, PATH, MEMBER.toString()));
        expect(!selected(regular, PATH, POST, 4, PATH, MEMBER.toString()));
        expect(!selected(regular, PATH, VIDEO, 3, PATH, MEMBER.toString()));
        expect(!selected(regular, PATH, POST, 3, PATH, null));
        expect(!selected(regular, PATH, POST, 3, PATH.replace(VIDEO, POST), MEMBER.toString()));
        expect(!clip(regular, PATH, 1, false));
        expect(!clip(regular, PATH, 0, true));
        for (String path : new String[]{null, "https://example.invalid/video", PATH + "?id=x",
                PATH.replace(POST, MEMBER.toString()), PATH.replace(VIDEO, "00000000-0000-0000-0000-000000000000"),
                PATH.replace(VIDEO, "x".repeat(36)), PATH.replace("content", "thumbnail"), PATH + "/.."})
            expect(!clip(regular, path, 0, false));
        for (FeedPolicy.Post row : new FeedPolicy.Post[]{post(false, false, "public", MEMBER.toString()),
                post(true, false, "private", MEMBER.toString())}) {
            expect(!clip(row, PATH, 0, false));
            expect(!author(row, MEMBER));
            expect(!row.belongs(FeedPolicy.TOPICS) && !row.belongs(FeedPolicy.TAG));
        }
        expect(portraitRail(360, 720) && portraitRail(430, 850));
        expect(!portraitRail(720, 360) && !portraitRail(360, 490));
        expect(!portraitRail(260, 640) && !portraitRail(640, 640));
        expect(scanAgain(1, false, 20) && scanAgain(2, false, 40));
        expect(!scanAgain(3, false, 60) && !scanAgain(1, true, 20) && !scanAgain(1, false, -1));
    }

    private static void transport() {
        expect(clipTime(-1).equals("--:--") && clipTime(0).equals("0:00"));
        expect(clipTime(59_999).equals("0:59") && clipTime(60_000).equals("1:00"));
        expect(clipTime(125_100).equals("2:05") && clipTime(3_600_000).equals("60:00"));
        expect(clipSeek(1_000, -1) == -1 && clipSeek(0, 0) == -1);
        expect(clipSeek(2_000L - 5_000, 10_000) == 0);
        expect(clipSeek(2_000L + 5_000, 10_000) == 7_000);
        expect(clipSeek(9_000L + 5_000, 10_000) == 9_900);
        expect(clipSeek(10_000, 10_000) < 10_000 && clipSeek(1_000, 60) == 0);
        expect(clipSeek(Long.MIN_VALUE, 5_000) == 0);
        expect(clipSeek((long) Integer.MAX_VALUE + 5_000, Integer.MAX_VALUE) == Integer.MAX_VALUE - 100);
    }

    private static void chat() throws IOException {
        expect(sequence(3, 0, 0) == 3 && sequence(12L, 3, 13) == 12);
        rejects(() -> sequence(2, 2, 0));
        rejects(() -> sequence(3, 5, 0));
        rejects(() -> sequence(0, 0, 0));
        rejects(() -> sequence(12L, 0, 12));
        rejects(() -> sequence(1.0, 0, 0));
        rejects(() -> sequence("4", 0, 0));
        expect(fold("Κόσμος").equals(fold("ΚΌΣΜΟΣ")));
        String full = "😀".repeat(500);
        expect(messageReady(full, false) && !messageReady(full + "α", false));
        expect(!messageReady("  \n\u00a0", false) && messageReady("", true));
        expect(!messageReady(full + "x", true));
        expect(messageMatches("Αγώνας στην Πάφο", "παφο αγωνας"));
        expect(!messageMatches("Αγώνας στην Πάφο", "παφο Λευκωσία"));
        Attempt first = Attempt.begin(null, MEMBER, "Γεια", 33);
        Attempt retry = Attempt.begin(first, MEMBER, first.body, 45);
        expect(first == retry && first.id.equals(retry.id) && retry.watermark == 33);
        expect(!first.id.equals(Attempt.begin(first, MEMBER, "Άλλο", 45).id));
        expect(!first.id.equals(Attempt.begin(first, UUID.fromString(POST), first.body, 45).id));
        expect(sent(33, 45, true, false, "Γεια", first.body));
        expect(!sent(33, 33, true, false, "Γεια", first.body));
        expect(!sent(33, 45, false, false, "Γεια", first.body));
        expect(!sent(33, 45, true, true, "Γεια", first.body));
        expect(!sent(33, 45, true, false, "Άλλο", first.body));
    }

    private static void delivery() throws Exception {
        Delivery text = new Delivery();
        Attempt first = text.prepare(MEMBER, "Γεια", 33);
        // A failed eligibility read never reaches dispatch.
        expect(!text.uncertain() && exit(first.body, text.uncertain()) == Exit.DISCARD);
        try {
            text.dispatch(first, () -> {
                expect(text.owns(first));
                throw new IOException("unconfirmed");
            });
            throw new AssertionError();
        } catch (IOException expected) {
            expect(text.uncertain() && text.prepare(MEMBER, "Γεια", 47) == first);
        }
        // A subsequent failed preflight leaves the original attempt untouched.
        text.prepare(MEMBER, "Άλλο", 51);
        expect(text.owns(first) && first.watermark == 33);
        text.clear();
        expect(!text.uncertain() && text.prepare(MEMBER, "Γεια", 47) != first);
        Delivery share = new Delivery();
        Attempt post = share.reference(MEMBER, "", "/posts/1", 4);
        expect(exit("", share.uncertain()) == Exit.LEAVE);
        share.dispatch(post, () -> null);
        expect(exit("", share.uncertain()) == Exit.UNCERTAIN);
        expect(share.reference(MEMBER, "", "/posts/1", 4) == post);
        expect(share.reference(MEMBER, "", "/posts/1", 5) != post);
        expect(share.reference(MEMBER, "", "/stories/1", 4) != post);
        expect(share.reference(MEMBER, "Ναι", "/posts/1", 4) != post && share.owns(post));
    }

    private static void contacts() {
        ContactQuery applied = new ContactQuery(" Νίκος ", 20);
        expect(applied.number() == 2 && applied.matches("Νίκος") && !applied.matches("Μαρία"));
        expect(applied.next().offset == 40 && applied.next().matches("Νίκος"));
        expect(applied.previous().offset == 0 && applied.previous().previous() == null);
        expect(applied.offset == 20 && applied.accepts(List.of(), null));
        expect(!applied.accepts(List.of(MEMBER), 40));
        expect(!applied.accepts(List.of(MEMBER, MEMBER), null));
        expect(!applied.accepts(List.of(new UUID(0, 0)), null));
        List<UUID> ids = new ArrayList<>();
        for (int i = 1; i <= 20; i++) ids.add(new UUID(0, i));
        expect(applied.accepts(ids, 40) && applied.accepts(ids, null));
        HashMap<UUID, String> handles = new HashMap<>();
        for (int i = 0; i < ids.size(); i++) handles.put(ids.get(i), "nikos" + i);
        expect(recipientCheck(handles, true, MEMBER, "nikos", applied) == RecipientCheck.CHECK_SELECTION);
        expect(recipientCheck(handles, true, MEMBER, "nikos", new ContactQuery("nikos", 40)) == RecipientCheck.CHECK_SELECTION);
        expect(recipientCheck(handles, true, MEMBER, "nikos", new ContactQuery("", 0)) == RecipientCheck.CHECK_SELECTION);
        expect(recipientCheck(handles, false, MEMBER, "nikos", applied) == RecipientCheck.DENIED);
        expect(recipientCheck(handles, true, MEMBER, "nikos", null) == RecipientCheck.DENIED);
        expect(recipientCheck(handles, true, MEMBER, "nikos", new ContactQuery("NIKOS", 0)) == RecipientCheck.DENIED);
        expect(recipientCheck(handles, true, MEMBER, "nikos1", applied) == RecipientCheck.DENIED);
        expect(recipientCheck(handles, true, ids.get(0), "nikos", applied) == RecipientCheck.DENIED);
        expect(recipientCheck(handles, true, ids.get(0), "nikos0", applied) == RecipientCheck.VERIFIED);
        handles.clear();
        handles.put(MEMBER, "nikos");
        expect(recipientCheck(handles, false, MEMBER, "nikos", null) == RecipientCheck.VERIFIED);
        expect(recipientCheck(handles, false, MEMBER, "nikos2", null) == RecipientCheck.DENIED);
        expect(!applied.accepts(ids, 20) && !applied.accepts(ids, 60) && !applied.accepts(ids, "40"));
        ContactQuery end = new ContactQuery("", 10_000);
        expect(end.next() == null && !end.accepts(ids, 10_020));
        ids.add(MEMBER);
        expect(!applied.accepts(ids, null));
        expect(exit("", false) == Exit.LEAVE && exit("draft", false) == Exit.DISCARD);
        expect(exit("", true) == Exit.UNCERTAIN && exit("draft", true) == Exit.UNCERTAIN);
        expect(canNavigate(1, 1, true, false, false));
        expect(!canNavigate(1, 2, true, false, false) && !canNavigate(1, 1, false, false, false));
        expect(!canNavigate(1, 1, true, true, false) && !canNavigate(1, 1, true, false, true));
    }

    public static void main(String[] args) throws Exception {
        delivery();
        contacts();
        topics();
        clips();
        transport();
        expect(rememberClip(true, false, false, 2, 3));
        expect(!rememberClip(true, false, false, -1, 3));
        expect(!rememberClip(true, false, false, 3, 3));
        expect(!rememberClip(true, false, true, 0, 3));
        expect(!rememberClip(true, true, false, 0, 3));
        expect(!rememberClip(false, false, false, 0, 3));
        chat();
        System.out.println("Discovery, profile, video and messaging checks passed: " + checked);
    }
}
