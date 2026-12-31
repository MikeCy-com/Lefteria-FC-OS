package cy.lefteria.footvers;

import android.app.AlertDialog;
import android.app.DatePickerDialog;
import android.app.Dialog;
import android.app.TimePickerDialog;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.SystemClock;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONObject;

import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.time.LocalTime;
import java.time.ZoneId;
import java.time.ZonedDateTime;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.*;

/** Club-authorized venue discovery and invitations. No device position required. */
final class World {
    final CommunityActivity page;
    private static final String[] TABS = {"Χάρτης 3D", "Συναντήσεις", "Σελίδες"};
    private final WorldOwners owners;

    World(CommunityActivity page) {
        this.page = page;
        owners = new WorldOwners(this);
    }

    void open() { show(0, ""); }

    void show(int tab, String notice) {
        if (page.isDestroyed() || page.isFinishing()) return;
        if (tab == 2) new ProfilePages(page).begin(TABS[tab], this::open, () -> show(2, ""));
        else page.page(TABS[tab], tab == 0 ? null : this::open);
        page.worldView = true;
        LinearLayout nav = row();
        for (int i = 0; i < TABS.length; i++) {
            int target = i;
            Button link = page.action(TABS[i], () -> show(target, ""));
            link.setTextSize(13);
            link.setTextColor(i == tab ? INK : WHITE);
            link.setBackgroundColor(i == tab ? GOLD : SURFACE);
            link.setSelected(i == tab);
            equal(nav, link, i == 1 ? 1.5f : 1);
        }
        Button retry = page.action("Ανανέωση", () -> show(tab, ""));
        page.fields.addView(retry);
        page.run(() -> load(page.token), data -> {
            if (!page.sameAccount()) { page.finish(); return; }
            switch (tab) {
                case 0 -> {
                    page.fields.removeView(retry);
                    new Explore().display(data);
                }
                case 1 -> invitations(data);
                case 2 -> owners.render(data);
            }
            page.message(notice);
        });
    }

    LinearLayout row() {
        LinearLayout layout = new LinearLayout(page);
        layout.setGravity(Gravity.CENTER_VERTICAL);
        page.fields.addView(layout, -1, -2);
        return layout;
    }

    private void equal(LinearLayout row, View item, float weight) {
        row.addView(item, new LinearLayout.LayoutParams(0, -2, weight));
    }

    void heading(String text) {
        TextView heading = page.label(text, 20, WHITE);
        heading.setTypeface(Typeface.DEFAULT_BOLD);
        heading.setAccessibilityHeading(true);
        page.fields.addView(heading);
    }

    LinearLayout card(String kind, String title, String detail) {
        LinearLayout card = page.column();
        GradientDrawable surface = new GradientDrawable();
        surface.setCornerRadius(page.dp(14));
        surface.setColor(SURFACE);
        card.setBackground(surface);
        LinearLayout.LayoutParams space = new LinearLayout.LayoutParams(-1, -2);
        space.topMargin = page.dp(10);
        page.fields.addView(card, space);
        card.addView(page.label(kind, 13, GOLD));
        TextView name = page.label(title, 19, WHITE);
        name.setTypeface(Typeface.DEFAULT_BOLD);
        name.setAccessibilityHeading(true);
        card.addView(name);
        card.addView(page.label(detail, 15, WHITE));
        return card;
    }

    Spinner choice(String title, String[] choices) { return page.choice(title, choices); }

    Spinner people(WorldCatalog data) {
        String[] people = new String[data.friends.size() + 1];
        people[0] = "Επίλεξε φίλο";
        for (int i = 1; i < people.length; i++) people[i] = data.friends.get(i - 1).label();
        return choice("Φίλοι με αμοιβαία επικοινωνία", people);
    }

    void submit(String path, java.util.concurrent.Callable<JSONObject> body, String success, int tab) {
        page.run(() -> {
            if (!page.sameAccount()) throw new ClubApi.Denied();
            WorldCatalog.submit(path, body.call(), page.token);
            return true;
        }, updated -> show(tab, success));
    }

    // Date, time and confirmation dialogs live outside the activity's view tree.
    // Close them whenever an expiry or navigation removes their source screen.
    private void present(Dialog dialog) {
        View owner = page.fields.getChildAt(0);
        if (owner == null || !owner.isAttachedToWindow() || page.isFinishing() || page.isDestroyed()) return;
        View.OnAttachStateChangeListener lifetime = new View.OnAttachStateChangeListener() {
            public void onViewAttachedToWindow(View view) {}
            public void onViewDetachedFromWindow(View view) { dialog.dismiss(); }
        };
        owner.addOnAttachStateChangeListener(lifetime);
        dialog.setOnDismissListener(ignored -> owner.removeOnAttachStateChangeListener(lifetime));
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.show();
    }

    void confirm(String text, Runnable yes) {
        confirm(text, null, yes);
    }

    Dialog confirm(String text, String detail, Runnable yes) {
        View owner = page.fields.getChildAt(0);
        Dialog dialog = new AlertDialog.Builder(page).setTitle(text).setMessage(detail)
                .setPositiveButton("Επιβεβαίωση", (d, i) -> {
                    if (owner != null && owner.isAttachedToWindow() && !page.isFinishing() && !page.isDestroyed()) yes.run();
                }).setNegativeButton("Ακύρωση", null).create();
        present(dialog);
        return dialog;
    }

    /** Expiring commercial and social controls are separate from the public city and its camera. */
    private final class Explore {
        private final LimassolView scene = new LimassolView(page, this::choose);
        private final LinearLayout selected = page.column();
        private final java.util.Map<Page, LinearLayout> adverts = new java.util.IdentityHashMap<>();
        private final List<BoardLayout.Offer> offers = new ArrayList<>();
        private final Button browse = page.action("Πινακίδες", () -> step(null, 1));
        private final Button share = page.action("Κοινή τοποθεσία", this::friends);
        private WorldCatalog catalog;
        private LinearLayout featured, preview;
        private int fixed, oldIndex;

        Explore() {
            int height = Math.min(390, Math.max(245, page.getResources().getConfiguration().screenHeightDp / 2));
            page.fields.addView(scene, -1, page.dp(height));
            browse.setVisibility(View.GONE);
            browse.setFilterTouchesWhenObscured(true);
            share.setVisibility(View.GONE);
            share.setFilterTouchesWhenObscured(true);
            LinearLayout shortcuts = row();
            equal(shortcuts, browse, 1);
            equal(shortcuts, share, 1);
            page.fields.addView(selected, -1, -2);
            selected.setVisibility(View.GONE);
            scene.addTools();
            page.paragraph("Σύρε για μετακίνηση. Με δύο δάχτυλα άλλαξε κλίμακα ή περίστρεψε τον χάρτη. Το ◎ σε επιστρέφει στο Τσίρειο.");
            LinearLayout actions = row();
            equal(actions, page.action("Σάρωση 4K", () -> new WorldScans(World.this).open()), 1);
            equal(actions, page.action("Ανανέωση", this::reload), 1);
            fixed = page.fields.getChildCount();
        }

        private void friends() {
            if (catalog == null || !share.isAttachedToWindow() || !share.hasWindowFocus()) return;
            if (!page.sameAccount()) { page.finish(); return; }
            if (!catalog.clock.fresh() || !catalog.sharing || catalog.friends.isEmpty()) { reload(); return; }
            WorldPresence.choose(World.this, catalog);
        }

        void reload() {
            if (!scene.isAttachedToWindow() || page.isFinishing() || page.isDestroyed()) return;
            page.timer.removeCallbacksAndMessages(null);
            catalog = null;
            closePreview();
            offers.clear();
            browse.setVisibility(View.GONE);
            share.setVisibility(View.GONE);
            scene.setVenues(java.util.Collections.emptyList(), java.util.Collections.emptySet());
            adverts.clear();
            featured = null;
            selected.removeAllViews();
            selected.setVisibility(View.GONE);
            page.fields.removeViews(fixed, page.fields.getChildCount() - fixed);
            if (!page.sameAccount()) { page.finish(); return; }
            page.run(() -> load(page.token), this::display);
        }

        void display(WorldCatalog data) {
            if (!page.sameAccount()) { page.finish(); return; }
            catalog = data;
            if (data.sharing) {
                if (data.friends.isEmpty()) page.paragraph("Η κοινή τοποθεσία απαιτεί δύο ενήλικους φίλους με αμοιβαία επικοινωνία.");
                else share.setVisibility(View.VISIBLE);
            }
            heading("Χώροι συνάντησης");
            List<Page> pins = new ArrayList<>();
            for (Page item : data.venues) if (item.live("listing", data.clock.current()) != null) pins.add(item);
            if (!data.listings) page.paragraph("Οι καταχωρίσεις χώρων δεν είναι ενεργές.");
            else if (pins.isEmpty()) page.paragraph("Δεν υπάρχουν ενεργοί χώροι στον χάρτη.");
            else {
                page.paragraph("Πάτησε μια πινακίδα ή διάλεξε χώρο από τη λίστα για λεπτομέρειες. Εκτός Τσιρείου θα δεις σχηματική κάτοψη.");
                String[] options = new String[pins.size() + 1];
                options[0] = "Επίλεξε χώρο";
                for (int i = 0; i < pins.size(); i++) {
                    Page p = pins.get(i);
                    String type = data.ads.contains(p) && p.board() != null ? " · Διαφήμιση · " : " · ";
                    options[i + 1] = (i + 1) + type + p.name + " · " + p.address;
                }
                Spinner locations = choice("Λίστα χώρων", options);
                page.button("Εστίαση στον χώρο", () -> {
                    int index = locations.getSelectedItemPosition() - 1;
                    if (index < 0 || index >= pins.size()) { page.message("Επίλεξε χώρο από τη λίστα."); return; }
                    if (catalog != data) return;
                    Page venue = pins.get(index);
                    scene.focus(venue);
                    choose(venue, adverts.containsKey(venue) ? venue.board() : null);
                });
            }
            if (!data.ads.isEmpty() && data.clock.paid()) heading("Προβολές επιχειρήσεων");
            for (Page item : data.ads) {
                Campaign ad = item.live("ad", data.clock.current());
                if (ad == null || (!item.mine && ad.delivery == null)) continue;
                LinearLayout panel = card("Χορηγούμενη διαφήμιση · " + category(item.category), item.name,
                        ad.copy + "\n" + item.address + "\n" + item.description);
                BoardLayout.Offer board = pins.contains(item) ? item.board() : null;
                pageLink(panel, item, ad, board);
                if (board != null) {
                    adverts.put(item, panel);
                    offers.add(board);
                } else reels(panel, item, ad, null);
            }
            scene.setVenues(pins, adverts.keySet());
            browse.setText("Πινακίδες · " + offers.size());
            browse.setVisibility(offers.isEmpty() ? View.GONE : View.VISIBLE);
            long end = data.clock.snapshotEnd();
            for (Page item : data.venues) end = Math.min(end, listingEnd(item, "listing"));
            for (Page item : data.ads) end = Math.min(end, listingEnd(item, "ad"));
            expireAt(end, this::reload);
        }

        private boolean current(Page item, BoardLayout.Offer board) {
            if (catalog == null || !scene.isAttachedToWindow() || !scene.hasWindowFocus()
                    || !catalog.venues.contains(item) || page.isFinishing() || page.isDestroyed()) return false;
            if (!page.sameAccount()) { page.finish(); return false; }
            if (item.live("listing", catalog.clock.current()) == null
                    || board == null && adverts.containsKey(item)
                    || board != null && (!adverts.containsKey(item) || !catalog.ads.contains(item)
                    || !offers.contains(board) || !board.matches(item.board(), SystemClock.elapsedRealtime()))) {
                reload();
                return false;
            }
            return true;
        }

        private void step(BoardLayout.Offer from, int direction) {
            if (catalog == null || !scene.isAttachedToWindow()) return;
            int index = BoardLayout.step(offers, from, direction, SystemClock.elapsedRealtime());
            if (index < 0) { reload(); return; }
            BoardLayout.Offer next = offers.get(index);
            for (Page venue : catalog.venues) {
                if (venue.id.equals(next.page())) { choose(venue, next); return; }
            }
            reload();
        }

        private void closePreview() {
            preview = null;
            scene.preview(null, null);
            browse.setVisibility(offers.isEmpty() ? View.GONE : View.VISIBLE);
        }

        private void clearDetails() {
            if (featured != null) {
                selected.removeView(featured);
                page.fields.addView(featured, oldIndex);
                featured = null;
            }
            selected.removeAllViews();
            selected.setVisibility(View.GONE);
        }

        private Button previewAction(String title, String label, Runnable task) {
            LinearLayout owner = preview;
            Button action = page.action(title, () -> {
                if (preview == owner && owner.isAttachedToWindow() && owner.hasWindowFocus()) task.run();
            });
            action.setContentDescription(label);
            action.setTooltipText(label);
            action.setFilterTouchesWhenObscured(true);
            action.setPadding(page.dp(3), 0, page.dp(3), 0);
            action.setMinWidth(page.dp(48));
            action.setMinimumWidth(page.dp(48));
            action.setMinHeight(page.dp(48));
            action.setMinimumHeight(page.dp(48));
            return action;
        }

        // This preview has no delivery observer. Only the original qualified card can record exposure.
        private void choose(Page item, BoardLayout.Offer board) {
            if (!current(item, board)) return;
            clearDetails();
            if (board == null) { details(item, null); return; }
            preview = page.column();
            preview.setClickable(true);
            preview.setSaveFromParentEnabled(false);
            preview.setBackgroundColor(0xf40c141b);
            LinearLayout header = new LinearLayout(page);
            header.setGravity(Gravity.CENTER_VERTICAL);
            LinearLayout identity = new LinearLayout(page);
            identity.setOrientation(LinearLayout.VERTICAL);
            TextView label = page.label("ΔΙΑΦΗΜΙΣΗ   ·   " + (offers.indexOf(board) + 1) + " / " + offers.size(), 12, GOLD);
            label.setPadding(0, 0, 0, 0);
            identity.addView(label);
            TextView name = page.label(item.name, 17, WHITE);
            name.setTypeface(Typeface.DEFAULT_BOLD);
            name.setMaxLines(1);
            name.setEllipsize(TextUtils.TruncateAt.END);
            name.setAccessibilityHeading(true);
            name.setPadding(0, page.dp(2), 0, 0);
            identity.addView(name);
            equal(header, identity, 1);
            header.addView(previewAction("◎", "Εστίαση στον χώρο", () -> {
                if (current(item, board)) scene.focus(item);
            }), page.dp(48), page.dp(48));
            header.addView(previewAction("×", "Κλείσιμο προεπισκόπησης", this::closePreview), page.dp(48), page.dp(48));
            preview.addView(header, -1, -2);
            TextView copy = page.label(board.copy(), 15, WHITE);
            copy.setPadding(0, page.dp(3), 0, page.dp(5));
            copy.setMaxLines(2);
            copy.setEllipsize(TextUtils.TruncateAt.END);
            preview.addView(copy);
            LinearLayout actions = new LinearLayout(page);
            actions.setGravity(Gravity.CENTER_VERTICAL);
            if (offers.size() > 1) actions.addView(previewAction("‹", "Προηγούμενη πινακίδα",
                    () -> step(board, -1)), page.dp(48), page.dp(48));
            Button inspect = previewAction("Δες την προβολή", "Δες την προβολή · " + item.name,
                    () -> details(item, board));
            inspect.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
            inspect.setTextColor(INK);
            equal(actions, inspect, 1);
            if (offers.size() > 1) actions.addView(previewAction("›", "Επόμενη πινακίδα",
                    () -> step(board, 1)), page.dp(48), page.dp(48));
            preview.addView(actions, -1, -2);
            browse.setVisibility(View.GONE);
            scene.preview(preview, board);
            scene.focus(item);
            page.scroll.scrollTo(0, scene.getTop());
        }

        private void details(Page item, BoardLayout.Offer board) {
            if (!current(item, board)) return;
            closePreview();
            // Reparent the existing sponsored card without allocating another delivery observer.
            selected.setVisibility(View.VISIBLE);
            select(catalog, item, selected, board);
            LinearLayout ad = adverts.get(item);
            if (ad != null && item.live("ad", catalog.clock.current()) != null) {
                oldIndex = page.fields.indexOfChild(ad);
                if (oldIndex < 0) return;
                page.fields.removeView(ad);
                featured = ad;
                selected.addView(ad, board != null ? 0 : selected.getChildCount());
            }
            selected.addView(page.action("Πίσω στον χάρτη", () -> {
                clearDetails();
                page.scroll.smoothScrollTo(0, scene.getTop());
            }));
        }
    }

    private void reels(LinearLayout panel, Page item, Campaign campaign, BoardLayout.Offer board) {
        long end = board == null ? listingEnd(item, campaign.kind) : board.until();
        panel.addView(page.action("Reels σελίδας", () -> {
            long now = SystemClock.elapsedRealtime();
            if (!panel.isAttachedToWindow() || !panel.hasWindowFocus()) return;
            if (!page.sameAccount() || now >= end || (board != null && !board.matches(item.board(), now))
                    || campaign != item.live(campaign.kind, item.clock.current())) { open(); return; }
            new BusinessPosts(page, item.id, this::open).reels(0);
        }));
    }

    private void pageLink(LinearLayout panel, Page item, Campaign campaign, BoardLayout.Offer board) {
        long end = board == null ? listingEnd(item, campaign.kind) : board.until();
        if (item.mine || end <= android.os.SystemClock.elapsedRealtime()) return;
        BusinessSignals signals = BusinessSignals.paid(item.id, campaign.id, campaign.delivery, page.token, end);
        signals.impression(panel);
        panel.addView(page.action("Άνοιγμα σελίδας", () -> {
            long now = SystemClock.elapsedRealtime();
            if (!panel.isAttachedToWindow() || !panel.hasWindowFocus()) return;
            if (end <= now || !page.sameAccount()
                    || (board != null && !board.matches(item.board(), now))
                    || campaign != item.live(campaign.kind, item.clock.current())) { open(); return; }
            signals.click(panel);
            new BusinessPosts(page, item.id, this::open).open(true);
        }));
    }

    void boost(UUID business, String name, ClubApi.Card post, Runnable back) {
        owners.quote(business, name, "ad", post, back);
    }

    private long listingEnd(Page item, String kind) {
        Campaign source = item.live(kind, item.clock.current());
        if (source == null) return 0;
        return Math.min(item.clock.deliveryEnd(), item.clock.deadline(source.expiry));
    }

    // Measure after layout construction. Never add list rendering time to the
    // server's deadline. Navigation removes all callbacks on this page timer.
    private void expireAt(long end, Runnable reload) {
        page.timer.postDelayed(reload, Math.max(0, end - android.os.SystemClock.elapsedRealtime()));
    }

    private void select(WorldCatalog data, Page venue, LinearLayout selection, BoardLayout.Offer board) {
        Campaign listing = venue.live("listing", data.clock.current());
        if (listing == null) { open(); return; }
        selection.removeAllViews();
        LinearLayout details = page.column();
        selection.addView(details);
        details.setBackgroundColor(SURFACE);
        details.addView(page.label("Χορηγούμενος χώρος · " + category(venue.category), 13, GOLD));
        details.addView(page.label(venue.name, 20, WHITE));
        details.addView(page.label(venue.address + "\n" + venue.description + "\n" + listing.copy, 15, WHITE));
        if (board == null) pageLink(details, venue, listing, null);
        reels(details, venue, listing, board);
        if (data.invites && !data.friends.isEmpty())
            details.addView(page.action("Συνάντηση εδώ", () -> {
                if (!details.isAttachedToWindow() || !details.hasWindowFocus()) return;
                if (!page.sameAccount() || (board != null && !board.matches(venue.board(), SystemClock.elapsedRealtime()))) {
                    open();
                    return;
                }
                invite(data, venue);
            }));
        else if (data.invites) details.addView(page.label("Δεν υπάρχουν διαθέσιμοι φίλοι για πρόσκληση.", 15, WHITE));
        selection.post(() -> {
            if (details.isAttachedToWindow() && selection.isShown())
                page.scroll.smoothScrollTo(0, selection.getTop() - page.dp(20));
        });
    }

    private void invite(WorldCatalog data, Page venue) {
        Campaign listing = venue.live("listing", data.clock.current());
        if (listing == null) { open(); return; }
        page.page("Νέα συνάντηση", this::open);
        // page.page clears the map timer. The selection and any dialogs need
        // their own deadline, independent of the next successful network read.
        expireAt(listingEnd(venue, "listing"), () -> show(0, "Επίλεξε ξανά τον χώρο για επιβεβαίωση."));
        heading(venue.name);
        page.paragraph(venue.address);
        Spinner person = people(data);
        ZonedDateTime initial = data.clock.current().atZone(ZoneId.systemDefault()).plusHours(1).withSecond(0).withNano(0);
        LocalDate[] date = {initial.toLocalDate()};
        LocalTime[] clock = {initial.toLocalTime()};
        TextView when = page.label(local(initial.toInstant()), 18, WHITE);
        page.fields.addView(when);
        Runnable update = () -> when.setText(local(date[0].atTime(clock[0]).atZone(initial.getZone()).toInstant()));
        page.button("Ημερομηνία", () -> {
            DatePickerDialog dialog = new DatePickerDialog(page, (view, year, month, day) -> {
                date[0] = LocalDate.of(year, month + 1, day);
                update.run();
            }, date[0].getYear(), date[0].getMonthValue() - 1, date[0].getDayOfMonth());
            dialog.getDatePicker().setMinDate(data.clock.current().toEpochMilli());
            present(dialog);
        });
        page.button("Ώρα", () -> present(new TimePickerDialog(page, (view, hour, minute) -> {
            clock[0] = LocalTime.of(hour, minute);
            update.run();
        }, clock[0].getHour(), clock[0].getMinute(), true)));
        page.paragraph("Ώρα συσκευής · " + ZoneId.systemDefault().getId() +
                "\nΕντός 30 ημερών, πριν από τη λήξη της καταχώρισης στις " + local(listing.expiry) + ".");
        UUID request = UUID.randomUUID();
        page.button("Πρόσκληση σε συνάντηση", () -> {
            int selected = person.getSelectedItemPosition() - 1;
            if (selected < 0) { page.message("Επίλεξε φίλο."); return; }
            Friend friend = data.friends.get(selected);
            Instant start = date[0].atTime(clock[0]).atZone(initial.getZone()).toInstant();
            Instant now = data.clock.current();
            if (!data.clock.paid()) { open(); return; }
            if (!start.isAfter(now) || start.isAfter(now.plus(Duration.ofDays(30))) || venue.live("listing", start) == null) {
                page.message("Διάλεξε μελλοντική ώρα εντός της περιόδου προβολής."); return;
            }
            confirm(friend.label() + " · " + venue.name + " · " + local(start) + " · Αποστολή;", () -> {
                if (!data.canInvite(venue.id, friend.id, start)) { open(); return; }
                page.page("Συνάντηση", this::open);
                page.button("Πίσω στον χάρτη", this::open);
                page.run(() -> load(page.token), fresh -> {
                    if (!data.canInvite(venue.id, friend.id, start) || !fresh.canInvite(venue.id, friend.id, start)) {
                        show(0, "Ο χώρος, η ώρα ή ο φίλος δεν είναι διαθέσιμος."); return;
                    }
                    submit("/meetups", () -> {
                        if (!data.canInvite(venue.id, friend.id, start) || !fresh.canInvite(venue.id, friend.id, start))
                            throw new ClubApi.Changed();
                        return new JSONObject().put("id", request.toString())
                                .put("member_id", friend.id.toString()).put("business_id", venue.id.toString())
                                .put("starts_at", start.toString());
                    }, "Η πρόσκληση στάλθηκε.", 1);
                });
            });
        });
    }

    private void invitations(WorldCatalog data) {
        if (!data.invites) { page.paragraph("Οι συναντήσεις δεν είναι ενεργές."); return; }
        long next = data.clock.paid() ? data.clock.deliveryEnd() : data.clock.snapshotEnd();
        if (data.clock.paid()) page.button("Βρες χώρο στον χάρτη", this::open);
        if (data.meetings.isEmpty()) page.paragraph("Δεν έχεις προγραμματισμένες συναντήσεις.");
        for (Meeting m : data.meetings) {
            if (!m.visible(data.clock)) continue;
            next = Math.min(next, data.clock.deadline(m.start));
            LinearLayout entry = card(state(m.state) + " · " + (m.incoming ? "Πρόσκληση από " : "Πρόσκληση σε ")
                    + m.friend.label(), local(m.start), m.held ? "Ο χώρος είναι προσωρινά μη διαθέσιμος." : m.location);
            if (m.allows(data.clock, "accept"))
                entry.addView(page.action("Αποδοχή", () -> reply(data, m, "accept", "Αποδοχή")));
            if (m.allows(data.clock, "decline"))
                entry.addView(page.action("Άρνηση", () -> reply(data, m, "decline", "Άρνηση")));
            if (m.allows(data.clock, "cancel"))
                entry.addView(page.action("Ακύρωση συνάντησης", () -> reply(data, m, "cancel", "Ακύρωση")));
        }
        expireAt(next, () -> show(1, ""));
    }

    private void reply(WorldCatalog data, Meeting m, String decision, String label) {
        if (!m.allows(data.clock, decision)) { show(1, ""); return; }
        confirm(label + " · " + m.friend.label() + " · " + local(m.start) + ";", () -> {
            if (!m.allows(data.clock, decision)) { show(1, ""); return; }
            page.page("Συνάντηση", () -> show(1, ""));
            page.button("Πίσω στις συναντήσεις", () -> show(1, ""));
            page.run(() -> load(page.token), fresh -> {
                if (!m.allows(data.clock, decision) || !m.allows(fresh.clock, decision)
                        || fresh.meetings.stream().noneMatch(m::sameAs)) {
                    show(1, "Οι λεπτομέρειες της συνάντησης άλλαξαν."); return;
                }
                submit("/meetups/respond", () -> {
                    if (!m.allows(data.clock, decision) || !m.allows(fresh.clock, decision))
                        throw new ClubApi.Changed();
                    return new JSONObject().put("id", m.id.toString()).put("decision", decision);
                }, "Η απάντηση καταχωρίστηκε.", 1);
            });
        });
    }
}
