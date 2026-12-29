package cy.lefteria.footvers;

import android.app.Dialog;
import android.graphics.Rect;
import android.os.SystemClock;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.IOException;
import java.math.BigDecimal;
import java.text.NumberFormat;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.GREEK;

/** A preview belongs to one exact, in-memory draft. Nothing here quotes or settles a payment. */
final class AdReach {
    interface ApplyBudget { void send(int cents, UUID estimate, long deadline); }

    private static final String EXPIRED = "Η εκτίμηση έληξε. Υπολόγισε ξανά την απήχηση.";
    private final World world;
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final UUID business;
    private final String name, postId;
    private final int postRevision;
    private final EditText copy, days;
    private final NumberFormat euro;
    private final AdManagement.Report original;
    private final ApplyBudget applyBudget;
    private EditText budget;
    private AdAudience.Picker filters;
    private TextView status, rate;
    private long currentUnit;
    private Button submit;
    private Estimate preview;
    private Dialog confirmation;
    private int edits;
    private final Runnable expiry = () -> invalidate(EXPIRED);

    AdReach(World world, ProfilePages screen, UUID business, String name, ClubApi.Card post,
            EditText copy, EditText days, NumberFormat euro, long unit) {
        this.world = world;
        this.page = world.page;
        this.screen = screen;
        this.business = business;
        this.name = name;
        postId = post == null ? null : post.id;
        postRevision = post == null ? 0 : post.revision;
        this.copy = copy;
        this.days = days;
        this.euro = euro;
        currentUnit = unit;
        original = null;
        applyBudget = null;
    }

    // Both revisions and the estimate bind the new limit to the same campaign.
    AdReach(World world, ProfilePages screen, AdManagement.Report original, NumberFormat euro, ApplyBudget applyBudget) {
        this.world = world;
        page = world.page;
        this.screen = screen;
        this.original = original;
        currentUnit = original.unit;
        this.applyBudget = applyBudget;
        this.euro = euro;
        business = original.business;
        name = original.label;
        postId = null;
        postRevision = 0;
        copy = days = null;
    }

    void render() {
        if (original == null) {
            rate = page.label("", 15, GOLD);
            rate.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
            page.fields.addView(rate);
            price(currentUnit);
        }
        budget = page.input(original == null ? "Συνολικός προϋπολογισμός (€)" : "Νέος συνολικός προϋπολογισμός (€)", "", 9);
        budget.setInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_DECIMAL);
        if (original == null) {
            page.paragraph("Το ποσό είναι το ανώτατο όριο δαπάνης για όλη την περίοδο. " +
                    "Μπορείς να έχεις μία διαφήμιση ή προώθηση σε εξέλιξη ανά σελίδα.");
            filters = new AdAudience.Picker(page, screen, this::edited);
        }
        LinearLayout panel = screen.panel(GOLD);
        screen.heading(panel, "Εκτιμώμενη απήχηση", WHITE);
        panel.addView(page.label("Δες πόσα διαφορετικά άτομα μπορείς να προσεγγίσεις με το ποσό και τη διάρκεια " +
                "που επέλεξες. Η πραγματική απήχηση μπορεί να διαφέρει.", 15, WHITE));
        screen.primary(panel, "Υπολογισμός απήχησης", this::estimate);
        status = page.label("Υπολόγισε την απήχηση για να δεις την πίστωση και τυχόν διαφορά.", 16, GOLD);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        panel.addView(status);
        submit = page.action(original == null ? "Έλεγχος αιτήματος" : "Έλεγχος αλλαγής προϋπολογισμού", this::confirm);
        submit.setVisibility(View.GONE);
        panel.addView(submit);

        TextWatcher changes = new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) { edited(); }
            @Override public void afterTextChanged(Editable value) {}
        };
        if (copy != null) copy.addTextChangedListener(changes);
        if (days != null) days.addTextChangedListener(changes);
        budget.addTextChangedListener(changes);
    }

    private void price(long unit) {
        currentUnit = unit;
        rate.setText("Τρέχουσα τιμή · " + AdFunds.rate(euro, unit) +
                " Η τιμή της εκτίμησης κλειδώνει με την επιτυχή υποβολή.");
    }

    private void refreshPrice(String message) {
        invalidate(message);
        screen.request(() -> AdAccount.load(business, "spending", null, page.token), account -> {
            if (account.balance.held()) throw new ClubApi.Changed();
            price(account.price);
            status.setText(message + "\n" + AdFunds.rate(euro, account.price));
            reveal(status);
        });
    }

    private void edited() {
        edits++;
        invalidate("Υπολόγισε την απήχηση για τις τρέχουσες επιλογές.");
    }

    private void invalidate(String message) {
        page.timer.removeCallbacks(expiry);
        if (confirmation != null) {
            confirmation.dismiss();
            confirmation = null;
        }
        preview = null;
        submit.setVisibility(View.GONE);
        status.setText(message);
    }

    private final class Draft {
        final String text;
        final int duration, cents, version;
        final AdAudience audience;

        Draft(String text, int duration, int cents) {
            this.text = text;
            this.duration = duration;
            this.cents = cents;
            audience = filters == null ? null : filters.selected();
            version = edits;
        }

        JSONObject request() throws Exception {
            if (original != null) return original.versioned().put("budget_cents", cents);
            JSONObject body = new JSONObject().put("business_id", business.toString()).put("days", duration)
                    .put("budget_cents", cents).put("audience", audience.json());
            if (postId == null) return body.put("copy", text);
            return body.put("post_id", postId).put("revision", postRevision);
        }

        String summary() {
            return euro.format(BigDecimal.valueOf(cents, 2)) + " · " + duration + " ημ." +
                    (audience == null ? "" : "\n" + audience.describe());
        }
    }

    private static final class Estimate {
        final Draft draft;
        final String result;
        final UUID id;
        final long deadline;
        final AdFunds.Preview funds;
        final boolean checkPrice;

        Estimate(Draft draft, String message) {
            this(draft, message, false);
        }

        Estimate(Draft draft, String message, boolean checkPrice) {
            this.draft = draft;
            result = message;
            this.checkPrice = checkPrice;
            id = null;
            deadline = 0;
            funds = null;
        }

        Estimate(Draft draft, JSONObject data, WorldCatalog.Clock clock, long sent) throws Exception {
            this.draft = draft;
            checkPrice = false;
            clock.validate();
            boolean noRange = data.isNull("lower") && data.isNull("upper");
            switch (data.getString("status")) {
                case "too_small" -> {
                    if ((draft.audience != null && draft.audience.broad()) || !noRange || !data.isNull("estimate_id")
                            || !data.isNull("valid_until")) throw new IOException();
                    result = draft.audience == null
                            ? "Το κοινό είναι πολύ μικρό για αυτή την αλλαγή. Το όριο δεν άλλαξε."
                            : "Το κοινό είναι πολύ μικρό. Αφαίρεσε φίλτρα ή πρόσθεσε περισσότερες επιλογές και υπολόγισε ξανά.";
                    id = null;
                    deadline = 0;
                    funds = null;
                    return;
                }
                case "insufficient_data" -> {
                    if ((draft.audience != null && !draft.audience.broad()) || !noRange) throw new IOException();
                    result = "Δεν υπάρχουν αρκετά στοιχεία για αριθμητική εκτίμηση. Μπορείς να συνεχίσεις χωρίς φίλτρα.";
                }
                case "estimated" -> {
                    if (!(data.get("lower") instanceof Integer lower) || lower < 0
                            || !(data.get("upper") instanceof Integer upper) || upper < lower) throw new IOException();
                    NumberFormat integer = NumberFormat.getIntegerInstance(GREEK);
                    result = "Εκτίμηση · " + integer.format(lower) + "–" + integer.format(upper) + " διαφορετικά άτομα";
                }
                default -> throw new IOException();
            }
            id = PostComments.uuid(data.get("estimate_id"));
            funds = AdFunds.Preview.read(data, draft.cents, draft.audience == null);
            // HTTPS Date and monotonic elapsed time, capped from request start even on a slow response.
            deadline = Math.min(sent + 300_000L, clock.deadline(WorldCatalog.time(data, "valid_until")));
        }
    }

    private void estimate() {
        invalidate(original == null ? "Έλεγξε το κείμενο, τις ημέρες και το ποσό." : "Έλεγξε το νέο ποσό.");
        String text = copy == null ? "" : copy.getText().toString().trim().replace('\n', ' ');
        if (copy != null && text.isEmpty()) {
            copy.setError("Γράψε το κείμενο προβολής.");
            copy.requestFocus();
            return;
        }
        int duration = original == null ? WorldOwners.duration(days) : original.days;
        if (duration == 0) return;
        int cents = WorldOwners.budget(budget);
        if (cents < 1 || cents > 10_000_000) {
            budget.setError("Βάλε ποσό από 0,01 έως 100.000 € με έως δύο δεκαδικά ψηφία.");
            budget.requestFocus();
            return;
        }
        if (original != null && original.budget != null && original.budget == cents) {
            budget.setError("Βάλε διαφορετικό ποσό από τον τρέχοντα προϋπολογισμό.");
            budget.requestFocus();
            return;
        }
        if (original != null && cents < original.spend + currentUnit && cents != original.spend) {
            String floor = original.spend > 0 ? AdFunds.money(euro, original.spend) + " για να σταματήσουν οι εμφανίσεις ή " : "";
            budget.setError(original.spend + currentUnit > 10_000_000
                    ? "Το μόνο διαθέσιμο όριο είναι η τρέχουσα δαπάνη των " + AdFunds.money(euro, original.spend) + "."
                    : "Όρισε " + floor + "τουλάχιστον " + AdFunds.money(euro, original.spend + currentUnit) +
                    " για μία ακόμη εμφάνιση.");
            budget.requestFocus();
            return;
        }
        Draft draft = new Draft(text, duration, cents);
        status.setText("Υπολογισμός απήχησης…");
        if (filters != null) filters.enable(false);
        screen.request(() -> {
            try {
                long sent = SystemClock.elapsedRealtime();
                WorldCatalog.Clock clock = new WorldCatalog.Clock();
                JSONObject result = ClubApi.world(original == null ? "/reach" : "/ad-budget-preview",
                        draft.request(), page.token, clock);
                return new Estimate(draft, result, clock, sent);
            } catch (ClubApi.Limited limited) {
                return new Estimate(draft, "Έφτασες το όριο υπολογισμών. Δοκίμασε ξανά αργότερα.");
            } catch (ClubApi.InputError invalid) {
                if (original == null) return new Estimate(draft,
                        "Έλεγξε τα στοιχεία και το όριο. Χρειάζεται ποσό για μία τουλάχιστον εμφάνιση.", true);
                return new Estimate(draft, "Έλεγξε το νέο όριο. Ανανέωσε τη διαφήμιση αν η δαπάνη άλλαξε.");
            } catch (ClubApi.Changed | ClubApi.SessionExpired | ClubApi.Denied stale) {
                throw stale;
            } catch (IOException unavailable) {
                return new Estimate(draft, "Δεν λάβαμε έγκυρη εκτίμηση. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.");
            }
        }, reply -> {
            if (filters != null) filters.enable(true);
            if (draft.version != edits) return;
            if (reply.id == null) {
                if (reply.checkPrice) refreshPrice(reply.result);
                else { invalidate(reply.result); reveal(status); }
                return;
            }
            if (original != null && (reply.funds.spent() < original.spend || reply.funds.unit() != original.unit))
                throw new ClubApi.Changed();
            if (reply.funds.spent() + reply.funds.unit() > draft.cents && reply.funds.spent() != draft.cents)
                throw new ClubApi.Changed();
            boolean repriced = original == null && currentUnit != reply.funds.unit();
            if (repriced) price(reply.funds.unit());
            long remaining = reply.deadline - SystemClock.elapsedRealtime();
            if (remaining <= 0) { invalidate(EXPIRED); return; }
            preview = reply;
            status.setText((repriced ? "Η τιμή ανά εμφάνιση άλλαξε. Έλεγξε τη νέα εκτίμηση.\n" : "") +
                    overview(reply) + "\nΗ εκτίμηση ισχύει έως 5 λεπτά.");
            submit.setVisibility(View.VISIBLE);
            reveal(submit);
            page.timer.postDelayed(expiry, remaining);
        });
    }

    private String overview(Estimate estimate) {
        return estimate.result + (original == null ? "\nΣυνολικό όριο · " : "\nΝέο όριο · ") + estimate.draft.summary() + "\n" +
                estimate.funds.summary(euro, original != null);
    }

    private String fundingNotice(Estimate estimate) {
        if (estimate.funds.due() > 0) {
            return "Χρειάζεται προσφορά για τη διαφορά. Μέχρι την επιβεβαίωση και την έγκρισή της, " +
                    "η διαφήμιση μπορεί να χρησιμοποιήσει μόνο το καλυμμένο ποσό.";
        }
        if (estimate.funds.spent() == estimate.draft.cents)
            return "Το όριο θα εξαντληθεί. Δεν θα γίνουν άλλες πληρωμένες προβολές μέχρι να αυξήσεις το όριο.";
        if (original != null && estimate.draft.cents < original.budget)
            return "Όποιο ποσό αποδεσμευτεί θα είναι διαθέσιμο για διαφημίσεις της ίδιας σελίδας.";
        return "Η πίστωση καλύπτει το ποσό που απομένει. Δεν χρειάζεται πρόσθετη πληρωμή.";
    }

    private void reveal(View result) {
        result.post(() -> {
            if (page.profileView == screen && result.isShown())
                result.requestRectangleOnScreen(new Rect(0, 0, result.getWidth(), result.getHeight()));
        });
    }

    private boolean fresh(Estimate estimate) {
        if (estimate == null || estimate != preview || estimate.draft.version != edits || page.profileView != screen)
            return false;
        if (!page.sameAccount()) { page.finish(); return false; }
        if (estimate.deadline <= SystemClock.elapsedRealtime()) { invalidate(EXPIRED); return false; }
        return true;
    }

    private void confirm() {
        Estimate estimate = preview;
        if (!fresh(estimate)) return;
        if (confirmation != null && confirmation.isShowing()) return;
        if (original != null) {
            confirmation = world.confirm("Αλλαγή ορίου δαπάνης;", name +
                    "\n\nΤρέχον όριο · " + AdFunds.money(euro, original.budget) + "\n" + overview(estimate) +
                    "\n\n" + original.budgetTerms() + " " + fundingNotice(estimate) +
                    " Η επιβεβαίωση δεν χρεώνει κάρτα.", () -> {
                if (!fresh(estimate)) return;
                invalidate("Ενημέρωση ορίου…");
                applyBudget.send(estimate.draft.cents, estimate.id, estimate.deadline);
            });
            return;
        }
        String source = postId == null ? estimate.draft.text : "Προώθηση ανάρτησης · Έκδοση " + postRevision;
        confirmation = world.confirm("Υποβολή για έγκριση;", name + "\n" + source + "\n\n" +
                overview(estimate) + "\n\n" + fundingNotice(estimate) +
                " Η υποβολή δεν σε χρεώνει. Η απήχηση δεν είναι εγγυημένη.", () -> {
            if (!fresh(estimate)) return;
            invalidate("Υποβολή αιτήματος…");
            filters.enable(false);
            UUID id = UUID.randomUUID();
            screen.request(() -> {
                if (estimate.deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Changed();
                JSONObject body = estimate.draft.request().put("id", id.toString()).put("estimate_id", estimate.id.toString());
                if (postId == null) body.put("kind", "ad");
                try {
                    WorldCatalog.submit(postId == null ? "/campaigns" : "/boost", body, page.token);
                } catch (ClubApi.Changed stale) {
                    return false;
                }
                return true;
            }, accepted -> {
                if (accepted) world.show(2, "Η διαφήμιση υποβλήθηκε για έγκριση.");
                else {
                    filters.enable(true);
                    refreshPrice("Η εκτίμηση ή τα στοιχεία άλλαξαν. Έλεγξε την τιμή και υπολόγισε ξανά.");
                }
            });
        });
    }
}
