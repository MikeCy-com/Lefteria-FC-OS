package cy.lefteria.footvers;

import static cy.lefteria.footvers.FriendMapPolicy.*;

/** Exercises private map policy with synthetic elapsed times and public, artificial coordinates only. */
public final class FriendMapChecks {
    private static int checked;
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Friend map check " + (checked + 1));
        checked++;
    }

    private static void landscape() {
        LimassolGeometry.Camera camera = new LimassolGeometry.Camera();
        camera.angle = 0;
        for (boolean flat : new boolean[]{true, false}) {
            camera.flat = flat;
            for (int width : new int[]{800, 900, 360}) {
                int height = 272, pad = 48;
                for (int[] delta : new int[][]{{0, 200}, {150, -200}, {200, 0}, {0, 0}}) {
                    double span = pairSpan(delta[0], delta[1], width, height, pad);
                    expect(span > 0 && span <= 1360);
                    camera.center(200, -300, span);
                    float[] m = camera.matrix(width, height);
                    for (int sign : new int[]{-1, 1}) {
                        double e = 200 + sign * delta[0] / 2., n = -300 + sign * delta[1] / 2.;
                        double clip = m[3] * e + m[7] * n + m[15];
                        double x = (1 + (m[0] * e + m[4] * n + m[12]) / clip) * width / 2;
                        double y = (1 - (m[1] * e + m[5] * n + m[13]) / clip) * height / 2;
                        expect(clip >= .08 && x >= pad && x <= width - pad && y >= pad && y <= height - pad);
                    }
                }
            }
        }
        expect(pairSpan(0, 200, 1200, 272, 48) == 0);
        expect(pairSpan(0, 200, 360, 272, 48) > 0);
        expect(pairSpan(1100, 1100, 800, 272, 48) == 0);
        expect(pairSpan(0, 200, 0, 0, 48) == 0);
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
        landscape();
        expiry();
        distanceAndLabels();
        System.out.println("Passed " + checked + " pair projection, freshness, approximate distance, initials and overlap checks.");
    }
}
