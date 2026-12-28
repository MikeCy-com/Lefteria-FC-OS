package cy.lefteria.footvers;

import static cy.lefteria.footvers.FriendMapPolicy.*;

/** Exercises private map policy with synthetic elapsed times and public, artificial coordinates only. */
public final class FriendMapChecks {
    private static int checked;
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Friend map check " + (checked + 1));
        checked++;
    }

    private static void expiry() {
        expect(until(50_000, 99_000, 70_000, 65_000, 48_000, false) == 0);
        expect(until(50_000, 99_000, 70_000, 65_000, 48_000, true) == 65_000);
        expect(until(50_000, 60_000, 70_000, 65_000, 48_000, true) == 60_000);
        expect(until(50_000, 99_000, 55_000, 65_000, 48_000, true) == 55_000);
        expect(until(50_000, 99_000, 70_000, 65_000, 23_000, true) == 53_000);
        expect(until(50_000, 99_000, 70_000, 65_000, 53_001, true) == 0);
        expect(until(50_000, 99_000, 70_000, 65_000, 20_000, true) == 0);
        expect(until(50_000, 50_000, 70_000, 65_000, 48_000, true) == 0);
        expect(until(50_000, 99_000, 50_000, 65_000, 48_000, true) == 0);
        expect(until(50_000, 99_000, 70_000, 50_000, 48_000, true) == 0);
    }

    private static void distanceAndLabels() {
        expect(distance(0, 0, 0, 0).equals("< 10 μ."));
        expect(distance(0, 0, 0, .001).equals("≈ 110 μ."));
        expect(distance(0, 179.999, 0, -179.999).equals("≈ 220 μ."));
        expect(distance(60, 0, 60, .001).equals("≈ 60 μ."));
        expect(distance(0, 0, 1, 0).endsWith("χλμ."));
        expect(distance(95, 0, 0, 0).isEmpty());
        expect(distance(0, 0, 0, Double.NaN).isEmpty());
        expect(initials("  Νίκος   Ανδρέου  ").equals("ΝΑ"));
        expect(initials("anna maria o").equals("AO"));
        expect(initials("123").equals("Φ"));
        for (float scale : new float[]{1f, 1.5f, 3f}) {
            float width = 300 * scale;
            for (float center : new float[]{0, width / 2, width}) {
                Labels pair = labels(center, center, width, scale);
                expect(pair.self() >= 22 * scale && pair.friend() <= width - 22 * scale);
                expect(pair.friend() - pair.self() >= 45 * scale);
            }
            Labels reversed = labels(102 * scale, 100 * scale, width, scale);
            expect(reversed.self() - reversed.friend() >= 45 * scale);
            Labels apart = labels(40 * scale, 250 * scale, width, scale);
            expect(apart.self() == 40 * scale && apart.friend() == 250 * scale);
        }
    }

    public static void main(String[] args) {
        expiry();
        distanceAndLabels();
        System.out.println("Passed " + checked + " fresh pair, approximate distance, initials and overlap checks.");
    }
}
