package cy.lefteria.member;

import java.util.*;

final class ReadingChecks {
    private static PitchPlan.Mark point(int number,String role) {
        return new PitchPlan.Mark(number,role,number*4,50,"Διάταξη","Κοίτα γύρω σου");
    }

    private static void reject(Runnable check) {
        try { check.run(); } catch (IllegalArgumentException expected) { return; }
        throw new AssertionError("Invalid pitch accepted");
    }

    public static void main(String[] args) {
        List<PitchPlan.Mark> points = List.of(point(8,"self"),point(22,"teammate"),
                point(11,"opponent"),point(3,"space"),point(17,"teammate"));
        for (int ball : new int[]{8,22,11}) {
            PitchPlan pitch = new PitchPlan(points,ball);
            if (pitch.scan.size()!=3 || new HashSet<>(pitch.scan).size()!=3 ||
                    !pitch.scan.contains(pitch.marker(ball)) ||
                    !pitch.marker(ball).description(ball).contains("με την μπάλα") ||
                    !pitch.marker(8).description(ball).contains("Εσύ") ||
                    pitch.marker(22).number()!=22) throw new AssertionError("Guided scan mismatch");
            reject(() -> pitch.marker(1));
        }
        reject(() -> new PitchPlan(points,3));
        reject(() -> new PitchPlan(points,4));
        reject(() -> new PitchPlan(points.subList(0,4),8));
        for (PitchPlan.Mark invalid : List.of(point(8,"opponent"),point(12,"self"))) {
            var changed = new ArrayList<>(points);
            changed.add(invalid);
            reject(() -> new PitchPlan(changed,8));
        }
        reject(() -> point(23,"opponent"));
        reject(() -> point(12,"unknown"));
        reject(() -> new PitchPlan.Mark(8,"self",41,101,"Διάταξη","Κοίτα"));
        System.out.println("PlayerX pitch, shirt numbers, accessible ball descriptions and scan order passed");
    }
}
