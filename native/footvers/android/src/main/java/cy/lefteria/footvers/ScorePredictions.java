package cy.lefteria.footvers;

import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.time.Instant;
import java.time.LocalDate;
import java.time.LocalDateTime;
import java.time.LocalTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Objects;
import java.util.concurrent.Callable;

/** First-team fixtures and private standings. The OS controls availability and scoring. */
final class ScorePredictions {
    private static final String PATH = "/api/mobile/predictions";
    private static final String TITLE = "Προβλέψεις";
    private static final ZoneId CYPRUS = ZoneId.of("Asia/Nicosia");
    private static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("dd/MM/uuuu", Locale.ROOT);
    private final CommunityActivity page;
    private final String session;

    ScorePredictions(CommunityActivity page) {
        this.page = page;
        session = page.token;
    }

    private void checkSession() throws ClubApi.Denied {
        try {
            if (!page.isFinishing() && !page.isDestroyed() && session.equals(new SessionVault(page).restore())) return;
        } catch (Exception unavailable) { /* Fail closed without clearing a newer login. */ }
        throw new ClubApi.Denied();
    }

    private <T> void request(Callable<T> read, CommunityActivity.Accepted<T> display) {
        page.run(() -> {
            checkSession();
            try { return read.call(); }
            finally { checkSession(); }
        }, result -> {
            checkSession();
            display.apply(result);
        });
    }

    private static int number(Object value, int min, int max) throws IOException {
        if (!(value instanceof Integer n) || n < min || n > max) throw new IOException();
        return n;
    }

    private static String text(Object value, int max) throws IOException {
        if (!(value instanceof String s) || s.length() > max || s.trim().isEmpty() ||
                s.chars().anyMatch(Character::isISOControl)) throw new IOException();
        return s;
    }

    private static String optional(JSONObject data, String key) throws Exception {
        Object value = data.get(key);
        if (value == JSONObject.NULL) return null;
        if (!(value instanceof String s) || s.length() > 512 || s.chars().anyMatch(Character::isISOControl))
            throw new IOException();
        return s;
    }

    private static final class Fixture {
        final String id, home, away, when, time, venue, competition;
        final boolean locked, saved;
        final Instant kickoff;
        final int homeScore, awayScore;

        Fixture(JSONObject item) throws Exception {
            if (!ClubApi.CLUB_ID.equals(item.get("organization_id")) ||
                    !(item.get("locked") instanceof Boolean closed)) throw new IOException();
            locked = closed;
            id = text(item.get("fixture_id"), 128);
            if (!id.equals(id.trim())) throw new IOException();
            home = text(item.get("home_team"), 256);
            away = text(item.get("away_team"), 256);
            competition = optional(item, "competition");
            venue = optional(item, "venue");
            LocalDate day = LocalDate.parse(text(item.get("match_date"), 10));
            time = optional(item, "match_time");
            // Mirror the OS rule for ambiguous or skipped local times. A clock can only close the editor.
            Instant start = null;
            if (time != null && time.matches("([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9])?")) {
                LocalDateTime local = day.atTime(LocalTime.parse(time));
                if (CYPRUS.getRules().getValidOffsets(local).size() == 1) start = local.atZone(CYPRUS).toInstant();
            }
            kickoff = start;
            if (!locked && kickoff == null) throw new IOException();
            when = DATE.format(day) + (kickoff == null ? "" : " · " + time.substring(0, 5) + " ώρα Κύπρου");
            saved = item.get("my_prediction") != JSONObject.NULL;
            JSONObject guess = saved ? item.getJSONObject("my_prediction") : null;
            homeScore = saved ? number(guess.get("home_score"), 0, 20) : 0;
            awayScore = saved ? number(guess.get("away_score"), 0, 20) : 0;
        }

        boolean open() { return !locked && kickoff != null && Instant.now().isBefore(kickoff); }

        boolean matches(Fixture latest) {
            return id.equals(latest.id) && home.equals(latest.home) && away.equals(latest.away) &&
                    Objects.equals(kickoff, latest.kickoff) && Objects.equals(time, latest.time) &&
                    Objects.equals(competition, latest.competition) && Objects.equals(venue, latest.venue) &&
                    locked == latest.locked && saved == latest.saved &&
                    homeScore == latest.homeScore && awayScore == latest.awayScore;
        }
    }

    private List<Fixture> upcoming() throws Exception {
        byte[] response = ClubApi.transfer(PATH + "/upcoming", "GET", null, session, false, false, null);
        JSONArray rows = new JSONArray(new String(response, StandardCharsets.UTF_8));
        if (rows.length() > 10) throw new IOException();
        HashSet<String> ids = new HashSet<>();
        List<Fixture> fixtures = new ArrayList<>();
        for (int i = 0; i < rows.length(); i++) {
            Fixture f = new Fixture(rows.getJSONObject(i));
            if (!ids.add(f.id)) throw new IOException();
            fixtures.add(f);
        }
        return fixtures;
    }

    void open() {
        page.page(TITLE, null);
        request(this::upcoming, fixtures -> {
            page.button("Κατάταξη φιλάθλων", this::standings);
            page.button("Ανανέωση αγώνων", this::open);
            if (fixtures.isEmpty()) page.paragraph("Δεν υπάρχουν αγώνες για πρόβλεψη αυτή τη στιγμή.");
            for (Fixture f : fixtures) {
                page.fields.addView(page.label(f.when, 14, CommunityActivity.GOLD));
                page.paragraph(f.home + " – " + f.away);
                if (f.competition != null && !f.competition.trim().isEmpty()) page.paragraph(f.competition);
                if (f.venue != null && !f.venue.trim().isEmpty()) page.paragraph(f.venue);
                if (f.saved) page.paragraph("Η πρόβλεψή σου · " + f.homeScore + " – " + f.awayScore);
                if (f.open()) page.button(f.saved ? "Αλλαγή πρόβλεψης" : "Πρόβλεψε το σκορ", () -> edit(f));
                else page.paragraph("Οι προβλέψεις έκλεισαν.");
            }
        });
    }

    private void edit(Fixture f) {
        try { checkSession(); }
        catch (ClubApi.Denied changed) { page.failed(changed); return; }
        if (!f.open()) { closed(); return; }
        page.page("Πρόβλεψη σκορ", this::open);
        TextView heading = page.label(f.when, 16, CommunityActivity.WHITE);
        page.fields.addView(heading);
        page.paragraph("Διάλεξε από 0 έως 20 γκολ για κάθε ομάδα.");
        int[] goals = {f.homeScore, f.awayScore};
        Button save = page.action("Αποθήκευση πρόβλεψης", () -> {
            if (!heading.isAttachedToWindow()) return;
            if (f.open()) save(f, goals[0], goals[1]);
            else closed();
        });
        Runnable update = () -> save.setEnabled(!f.saved || goals[0] != f.homeScore || goals[1] != f.awayScore);
        stepper(f.home, goals, 0, update);
        stepper(f.away, goals, 1, update);
        page.fields.addView(save);
        // page() removes this callback on save, back, account failure or background.
        page.timer.postDelayed(this::closed, Math.max(0, f.kickoff.toEpochMilli() - System.currentTimeMillis()));
    }

    private void stepper(String team, int[] goals, int side, Runnable update) {
        page.fields.addView(page.label(team, 16, CommunityActivity.GOLD));
        LinearLayout row = new LinearLayout(page);
        row.setGravity(Gravity.CENTER_VERTICAL);
        TextView value = page.label("", 24, CommunityActivity.WHITE);
        value.setGravity(Gravity.CENTER);
        value.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        class Stepper {
            final Button minus = page.action("−", () -> change(-1));
            final Button plus = page.action("+", () -> change(1));

            void change(int delta) {
                int next = goals[side] + delta;
                if (next < 0 || next > 20) return;
                goals[side] = next;
                value.setText(String.valueOf(next));
                value.setContentDescription(team + " · " + next + " γκολ");
                minus.setEnabled(next > 0);
                plus.setEnabled(next < 20);
                update.run();
            }
        }
        Stepper counter = new Stepper();
        counter.change(0);
        Button minus = counter.minus, plus = counter.plus;
        minus.setContentDescription("Μείωση γκολ · " + team);
        plus.setContentDescription("Αύξηση γκολ · " + team);
        row.addView(minus);
        row.addView(value, new LinearLayout.LayoutParams(0, -2, 1));
        row.addView(plus);
        page.fields.addView(row);
    }

    private void closed() {
        page.page(TITLE, null);
        page.message("Οι προβλέψεις για αυτόν τον αγώνα έκλεισαν.");
        page.button("Ανανέωση αγώνων", this::open);
    }

    private enum Save { CONFIRMED, CLOSED, STALE, UNKNOWN }

    private void save(Fixture f, int home, int away) {
        // Remove the draft before dispatch. A missing receipt never authorizes a second write.
        page.page(TITLE, null);
        request(() -> {
            // Detect changes to the game or an existing pick made on another device.
            // The OS remains authoritative if a concurrent update follows this read.
            List<Fixture> latest = upcoming();
            checkSession();
            if (latest.stream().noneMatch(f::matches)) return Save.STALE;
            if (!f.open()) return Save.CLOSED;
            JSONObject body = new JSONObject().put("fixture_id", f.id).put("home_score", home).put("away_score", away);
            try {
                JSONObject receipt = ClubApi.json(PATH, "POST", body, session);
                return receipt.length() == 1 && Boolean.TRUE.equals(receipt.opt("ok")) ? Save.CONFIRMED : Save.UNKNOWN;
            } catch (ClubApi.SessionExpired | ClubApi.Denied denied) { throw denied; }
            catch (ClubApi.Changed conflict) { return Save.CLOSED; }
            catch (Exception unavailable) { return Save.UNKNOWN; }
        }, result -> {
            if (result == Save.CLOSED) { closed(); return; }
            if (result == Save.STALE)
                page.message("Τα στοιχεία του αγώνα ή η πρόβλεψή σου άλλαξαν. Ανανέωσε τους αγώνες.");
            else page.message(result == Save.CONFIRMED ? "Η πρόβλεψή σου αποθηκεύτηκε." :
                        "Η αποθήκευση δεν επιβεβαιώθηκε. Ανανέωσε τους αγώνες και έλεγξε την πρόβλεψή σου.");
            page.button("Ανανέωση αγώνων", this::open);
        });
    }

    private List<String> board() throws Exception {
        JSONObject data = ClubApi.json(PATH + "/leaderboard", "GET", null, session);
        JSONArray rows = data.getJSONArray("leaderboard");
        if (rows.length() > 50) throw new IOException();
        List<String> lines = new ArrayList<>();
        Object mine = data.get("my_rank");
        if (mine != JSONObject.NULL) lines.add("Η θέση σου · #" + number(mine, 1, Integer.MAX_VALUE));
        if (rows.length() == 0) lines.add("Δεν υπάρχουν ακόμη βαθμολογημένες προβλέψεις.");
        // Ranks are unique. Server-supplied anonymous display names can repeat.
        for (int i = 0; i < rows.length(); i++) {
            JSONObject row = rows.getJSONObject(i);
            int rank = number(row.get("rank"), 1, 50);
            int predictions = number(row.get("predictions"), 0, Integer.MAX_VALUE);
            int exacts = number(row.get("exacts"), 0, predictions);
            int points = number(row.get("points"), 0, Integer.MAX_VALUE);
            if (rank != i + 1) throw new IOException();
            lines.add("#" + rank + " · " + text(row.get("name"), 128) + " · " + points +
                    " πόντοι\nΑκριβή σκορ · " + exacts + " από " + predictions);
        }
        return lines;
    }

    private void standings() {
        page.page("Κατάταξη", this::open);
        request(this::board, lines -> {
            page.button("Ανανέωση κατάταξης", this::standings);
            page.paragraph("5 πόντοι για το ακριβές σκορ. 2 για σωστό νικητή ή ισοπαλία.");
            for (String line : lines) page.paragraph(line);
        });
    }
}
