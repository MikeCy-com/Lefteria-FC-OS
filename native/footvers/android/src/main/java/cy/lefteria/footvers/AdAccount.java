package cy.lefteria.footvers;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.BusinessInsights.count;
import static cy.lefteria.footvers.PostComments.uuid;
import static cy.lefteria.footvers.WorldCatalog.time;

/** One authenticated business account page. Keep references on this screen only. */
final class AdAccount {
    final AdFunds.Balance balance;
    final long reserved, spent, price, shortfall;
    final boolean topUp, bank, card;
    final Deposit pending;
    final List<Entry> entries = new ArrayList<>();
    final String next;

    record Deposit(UUID id, String name, int cents, String method, Instant requested, boolean awaiting, Instant paid) {}
    record Entry(String kind, String status, int cents, Instant occurred, String method, UUID campaign,
                 UUID request, Integer revision, Integer impressions, Long unit, Instant verified) {
        boolean spending() { return kind.equals("spend") || kind.equals("legacy_spend"); }
    }

    static AdAccount load(UUID business, String filter, String before, String token) throws Exception {
        JSONObject body = new JSONObject().put("business_id", business.toString()).put("filter", filter)
                .put("before", before);
        return new AdAccount(business, filter, before, ClubApi.json(WorldCatalog.PATH + "/ad-wallet", "POST", body, token));
    }

    private AdAccount(UUID business, String filter, String before, JSONObject data) throws Exception {
        if (!business.equals(uuid(data.get("business_id")))) throw new ClubApi.Denied();
        balance = new AdFunds.Balance(count(data, "available_cents"), flag(data, "funds_held"));
        reserved = count(data, "reserved_cents");
        spent = count(data, "spend_cents");
        shortfall = count(data, "shortfall_cents");
        price = AdFunds.unit(data);
        bank = flag(data, "bank_transfer");
        card = flag(data, "card");
        pending = data.isNull("pending") ? null : deposit(business, data.getJSONObject("pending"));
        topUp = flag(data, "can_top_up") && pending == null && (bank || card);
        JSONArray rows = data.getJSONArray("entries");
        if (rows.length() > 25) throw new IOException();
        for (int i = 0; i < rows.length(); i++) {
            Entry item = entry(rows.getJSONObject(i));
            if (filter.equals("spending") && !item.spending() || filter.equals("payments") && item.spending())
                throw new IOException();
            entries.add(item);
        }
        next = data.isNull("next_before") ? null : data.getString("next_before");
        if (next != null && (entries.isEmpty() || !next.matches("[A-Za-z0-9._-]{1,120}") || next.equals(before)))
            throw new IOException();
    }

    private static boolean flag(JSONObject data, String key) throws Exception {
        if (!(data.get(key) instanceof Boolean value)) throw new IOException();
        return value;
    }

    private static int positive(JSONObject data, String key) throws Exception {
        if (!(data.get(key) instanceof Integer value) || value <= 0) throw new IOException();
        return value;
    }

    private static Deposit deposit(UUID business, JSONObject data) throws Exception {
        if (!business.equals(uuid(data.get("business_id")))) throw new ClubApi.Denied();
        String name = data.getString("business_name");
        String method = data.getString("method");
        int cents = positive(data, "amount_cents");
        if (name.trim().isEmpty() || cents > 10_000_000 || !(method.equals("bank_transfer") || method.equals("card")))
            throw new IOException();
        boolean awaiting = switch (data.getString("status")) {
            case "received" -> false;
            case "awaiting" -> true;
            default -> throw new IOException();
        };
        Instant paid = data.isNull("paid_at") ? null : time(data, "paid_at");
        if (awaiting && paid != null) throw new IOException();
        return new Deposit(uuid(data.get("request_id")), name, cents, method, time(data, "requested_at"), awaiting, paid);
    }

    private static Entry entry(JSONObject data) throws Exception {
        String kind = data.getString("kind");
        String status = data.getString("status");
        int amount = positive(data, "amount_cents");
        String method = data.getString("method");
        UUID campaign = data.isNull("campaign_id") ? null : uuid(data.get("campaign_id"));
        UUID request = data.isNull("request_id") ? null : uuid(data.get("request_id"));
        Integer revision = data.isNull("quote_revision") ? null : positive(data, "quote_revision");
        Integer views = data.isNull("impressions") ? null : positive(data, "impressions");
        Long unit = data.isNull("unit_cost_cents") ? null : AdFunds.unit(data);
        if (kind.equals("spend") && (views == null || unit == null || amount != unit * views))
            throw new IOException();
        return new Entry(kind, status, amount, time(data, "occurred_at"), method, campaign, request, revision, views,
                unit, data.isNull("verified_at") ? null : time(data, "verified_at"));
    }
}
