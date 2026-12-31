package cy.lefteria.footvers;

import java.io.IOException;
import java.math.BigDecimal;
import java.text.Normalizer;
import java.text.NumberFormat;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.UUID;
import java.util.regex.Pattern;

/** Published terms describe a potential purchase only. No plan grants access. */
final class SubscriptionPlanPolicy {
    static final int LIMIT = 25;
    static final long LIFETIME_MS = 25_000;
    private static final Pattern NAME = Pattern.compile("[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0-9 +-]{2,48}");

    static final class Plan {
        final String id, name;
        final int revision, days, cents;
        final boolean interested;

        Plan(Object key, Object version, Object title, Object duration, Object amount, Object choice) throws IOException {
            if (!(key instanceof String uuid) || uuid.length() != 36 ||
                    !(version instanceof Integer rev) || rev < 2 ||
                    !(title instanceof String text) || !NAME.matcher(text).matches() ||
                    !Normalizer.isNormalized(text, Normalizer.Form.NFC) || text.startsWith(" ") ||
                    text.endsWith(" ") || text.contains("  ") || !text.chars().anyMatch(Character::isLetter) ||
                    !(duration instanceof Integer length) || length < 1 || length > 366 ||
                    !(amount instanceof Integer price) || price < 1 || price > 1_000_000 ||
                    !(choice instanceof Boolean selected)) throw new IOException();
            try {
                UUID parsed = UUID.fromString(uuid);
                if (!parsed.toString().equals(uuid) || parsed.equals(new UUID(0, 0))) throw new IOException();
            } catch (IllegalArgumentException invalid) { throw new IOException(); }
            id = uuid;
            revision = rev;
            name = text;
            days = length;
            cents = price;
            interested = selected;
        }

        boolean sameTerms(Plan other) {
            return other != null && id.equals(other.id) && revision == other.revision &&
                    name.equals(other.name) && days == other.days && cents == other.cents;
        }

        String price() {
            NumberFormat euro = NumberFormat.getCurrencyInstance(Locale.forLanguageTag("el-CY"));
            euro.setCurrency(java.util.Currency.getInstance("EUR"));
            return euro.format(BigDecimal.valueOf(cents, 2));
        }

        String duration() { return days == 1 ? "1 ημέρα" : days + " ημέρες"; }
    }

    final boolean canExpress;
    final List<Plan> plans;

    SubscriptionPlanPolicy(Object eligible, List<Plan> rows) throws IOException {
        if (!(eligible instanceof Boolean allowed) || rows == null || rows.size() > LIMIT) throw new IOException();
        HashSet<String> seen = new HashSet<>();
        Plan prior = null;
        for (Plan row : rows) {
            if (row == null || !seen.add(row.id) || prior != null &&
                    (row.days < prior.days || row.days == prior.days && row.cents < prior.cents)) throw new IOException();
            prior = row;
        }
        canExpress = allowed;
        plans = Collections.unmodifiableList(new ArrayList<>(rows));
    }

    // Only the current row can initiate a change. Losing opt-in eligibility
    // must never remove the ability to withdraw a previous choice.
    boolean allows(Plan row) {
        return row != null && (canExpress || row.interested) && plans.contains(row);
    }

    boolean confirms(Plan previous, SubscriptionPlanPolicy receipt) {
        if (!allows(previous) || receipt == null) return false;
        for (Plan row : receipt.plans) {
            if (previous.sameTerms(row)) return row.interested != previous.interested;
        }
        return false;
    }

    static boolean fresh(long start, long accessUntil, long now) {
        return start >= 0 && now >= start && now - start < LIFETIME_MS && now < accessUntil;
    }
}
