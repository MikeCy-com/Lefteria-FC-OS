package cy.lefteria.footvers;

import android.graphics.Bitmap;
import android.view.Gravity;
import android.widget.Button;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.Arrays;
import java.util.HashSet;
import java.util.Objects;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** A peer's authorized network identity and football card. Never reads the private profile endpoint. */
final class MemberProfile {
    private static final String[] FILTERS = {"Όλες", "Φωτογραφίες", "Βίντεο"};
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final UUID member, origin;
    private final int revision;
    private final Runnable parent;
    private int filter;

    MemberProfile(CommunityActivity page, UUID member, UUID origin, int revision, Runnable parent) {
        this.page = page;
        this.member = member;
        this.origin = origin;
        this.revision = revision;
        this.parent = parent;
        screen = new ProfilePages(page);
    }

    private ProfilePages.Card peerCard() throws Exception {
        return new ProfilePages.Card(member, null, page.token);
    }

    private final class Snapshot {
        final ProfilePages.Card football;
        final ClubApi.Page posts;
        final String name, handle, bio;
        final boolean chat, following, mutual;
        final int offset;

        Snapshot(int offset) throws Exception {
            this.offset = offset;
            if (origin != null && !DiscoveryPolicy.author(ClubApi.current(origin.toString(), revision, page.token).post, member))
                throw new ClubApi.Changed();
            JSONObject peer = ClubApi.json(ClubApi.NETWORK + "/members?view=member&member=" + member
                    + "&offset=0", "GET", null, page.token);
            JSONArray found = peer.getJSONArray("items");
            if (found.length() != 1 || !peer.isNull("next_offset")) throw new ClubApi.Denied();
            JSONObject profile = found.getJSONObject(0);
            if (!member.equals(PostComments.uuid(profile.get("member_id")))) throw new ClubApi.Denied();
            name = profile.getString("display_name");
            handle = profile.getString("handle");
            bio = profile.getString("bio");
            following = "active".equals(profile.opt("relationship"));
            mutual = following && "active".equals(profile.opt("inbound"));
            chat = mutual && Boolean.TRUE.equals(profile.opt("can_message"));
            football = peerCard();
            posts = ClubApi.social(FeedPolicy.FOR_YOU, offset, page.token, null, member);
            HashSet<String> ids = new HashSet<>();
            for (ClubApi.Card row : posts.items) if (!ids.add(row.id)) throw new ClubApi.Changed();
            if (peerCard().revision != football.revision) throw new ClubApi.Changed();
        }

        boolean matches(Snapshot other) {
            if (football.revision != other.football.revision || posts.next != other.posts.next
                    || !name.equals(other.name) || !handle.equals(other.handle) || !bio.equals(other.bio)
                    || following != other.following || mutual != other.mutual || chat != other.chat
                    || posts.items.size() != other.posts.items.size()) return false;
            for (int i = 0; i < posts.items.size(); i++) {
                ClubApi.Card a = posts.items.get(i), b = other.posts.items.get(i);
                if (!a.post.sameRevision(b.post) || !Arrays.equals(a.slots, b.slots)
                        || !Objects.equals(a.videoPath, b.videoPath)) return false;
            }
            return true;
        }
    }

    void open() { show(0); }

    private void show(int offset) {
        Runnable reload = () -> show(offset);
        screen.begin("Προφίλ", parent, this::open);
        screen.request(() -> new Snapshot(offset), state -> {
            LinearLayout header = screen.panel(WHITE);
            screen.heading(header, state.name, WHITE);
            header.addView(page.label("@" + state.handle + (state.mutual ? "  ·  Φίλοι" :
                    state.following ? "  ·  Ακολουθείς" : ""), 15, GOLD));
            if (!state.bio.isEmpty()) header.addView(page.label(state.bio, 16, WHITE));
            if (state.chat && Boolean.TRUE.equals(page.settings.opt("messages")))
                screen.primary(header, "Μήνυμα", () -> new Conversations(page).contact(member, state.handle, reload));
            if (state.football.dedicated && state.football.visible)
                screen.preview(state.football, "Ποδοσφαιρική κάρτα");
            int photos = 0, videos = 0;
            for (ClubApi.Card row : state.posts.items) {
                if (row.slots.length > 0) photos++;
                if (row.clip()) videos++;
            }
            screen.heading(page.fields, "Αναρτήσεις", WHITE);
            page.paragraph("Σε αυτή τη σελίδα · " + state.posts.items.size() + " συνολικά, " + photos
                    + " με φωτογραφίες, " + videos + " με βίντεο");
            LinearLayout tabs = new LinearLayout(page);
            tabs.setGravity(Gravity.CENTER_VERTICAL);
            LinearLayout results = new LinearLayout(page);
            results.setOrientation(LinearLayout.VERTICAL);
            for (int i = 0; i < FILTERS.length; i++) {
                int selected = i;
                Button tab = page.action(FILTERS[i], () -> {
                    filter = selected;
                    render(state, tabs, results, reload);
                });
                tab.setTextSize(13);
                tab.setPadding(page.dp(3), 0, page.dp(3), 0);
                tabs.addView(tab, new LinearLayout.LayoutParams(0, -2, i == 1 ? 1.65f : 1f));
            }
            page.fields.addView(tabs, -1, -2);
            page.fields.addView(results, -1, -2);
            render(state, tabs, results, reload);
            if (offset > 0) page.button("Προηγούμενες αναρτήσεις", () -> show(offset - 20));
            if (state.posts.next > 0) page.button("Επόμενες αναρτήσεις", () -> show(state.posts.next));
            page.button("Ανανέωση", this::open);
            monitor(state);
        });
    }

    private void render(Snapshot state, LinearLayout tabs, LinearLayout results, Runnable reload) {
        results.removeAllViews();
        for (int i = 0; i < tabs.getChildCount(); i++) {
            Button tab = (Button) tabs.getChildAt(i);
            tab.setSelected(i == filter);
            tab.setTextColor(i == filter ? GOLD : WHITE);
        }
        for (ClubApi.Card row : state.posts.items) {
            if (filter == 1 && row.slots.length == 0 || filter == 2 && !row.clip()) continue;
            LinearLayout panel = page.column();
            panel.setBackgroundColor(CommunityActivity.SURFACE);
            String kind = row.clip() ? "Βίντεο" : row.slots.length > 0 ? "Φωτογραφίες · " + row.slots.length : "Ανάρτηση";
            panel.addView(page.label(kind + "    ♡ " + row.likes, 14, GOLD));
            if (!row.body.isEmpty()) panel.addView(page.label(row.body, 16, WHITE));
            if (row.slots.length > 0 || row.clip())
                panel.addView(page.action(row.clip() ? "Αναπαραγωγή" : "Προβολή φωτογραφιών",
                        () -> media(state, row, 0, reload)));
            panel.addView(page.action("Σχόλια", () -> {
                PostComments comments = new PostComments(page, UUID.fromString(row.id));
                comments.backToPost = reload;
                comments.open();
            }));
            LinearLayout.LayoutParams space = new LinearLayout.LayoutParams(-1, -2);
            space.topMargin = page.dp(10);
            results.addView(panel, space);
        }
        if (results.getChildCount() == 0) results.addView(page.label(
                "Δεν υπάρχουν τέτοιες αναρτήσεις σε αυτή τη σελίδα.", 16, WHITE));
    }

    private void current(Snapshot state, ClubApi.Card row) throws Exception {
        if (!page.sameAccount() || peerCard().revision != state.football.revision) throw new ClubApi.Denied();
        ClubApi.Card fresh = ClubApi.current(row.id, row.revision, page.token);
        if (!row.post.sameRevision(fresh.post) || !Arrays.equals(row.slots, fresh.slots)
                || !Objects.equals(row.videoPath, fresh.videoPath)) throw new ClubApi.Changed();
    }

    private void media(Snapshot state, ClubApi.Card row, int photo, Runnable back) {
        screen.begin(row.clip() ? "Βίντεο" : "Φωτογραφίες", back, back);
        page.paragraph(state.name);
        if (row.clip()) {
            screen.request(() -> { current(state, row); return row.videoPath; }, path -> {
                page.movie(path, () -> current(state, row));
                monitor(state);
            });
            return;
        }
        String path = ClubApi.SOCIAL + "/posts/" + row.id + "/images/" + row.slots[photo];
        screen.request(() -> {
            current(state, row);
            Bitmap picture = ClubApi.cover(path, page.token);
            current(state, row);
            if (picture == null) throw new ClubApi.Changed();
            return picture;
        }, picture -> {
            String position = (photo + 1) + " / " + row.slots.length;
            ImageView image = new ImageView(page);
            image.setContentDescription("Φωτογραφία " + position);
            image.setAdjustViewBounds(true);
            image.setImageBitmap(picture);
            page.fields.addView(image, -1, -2);
            TextView counter = page.label(position, 15, GOLD);
            counter.setGravity(Gravity.CENTER);
            page.fields.addView(counter);
            if (photo > 0) page.button("Προηγούμενη", () -> media(state, row, photo - 1, back));
            if (photo + 1 < row.slots.length) page.button("Επόμενη", () -> media(state, row, photo + 1, back));
            monitor(state);
        });
    }

    private void monitor(Snapshot state) {
        page.whenIdle(45_000L, () -> screen.request(() -> new Snapshot(state.offset), latest -> {
            if (!state.matches(latest)) open();
            else monitor(latest);
        }));
    }
}
