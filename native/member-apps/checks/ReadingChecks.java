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
            List<PitchPlan.Mark> route=List.copyOf(pitch.scan);
            for (float density:new float[]{1f,2.75f}) for (int dp:new int[]{240,390,900}) {
                var layout=new PitchPlan.Layout(dp*density,dp*density*2/3,density);
                for (PitchPlan.Mark marker:points) {
                    if (layout.hit(pitch,layout.x(marker),layout.y(marker))!=marker)
                        throw new AssertionError("Wrong marker tapped");
                }
                var holder=pitch.marker(ball);
                if (layout.hit(pitch,layout.ballX(holder),layout.ballY(holder))!=holder ||
                        layout.hit(pitch,0,0)!=null || layout.hit(pitch,Float.NaN,0)!=null ||
                        layout.hit(pitch,-1,layout.y(holder))!=null || !route.equals(pitch.scan))
                    throw new AssertionError("Inspection changed guidance or accepted an off-field tap");
            }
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
        FilmPoints clip = new FilmPoints(180000);
        if (clip.at(0)!=45000 || clip.at(1)!=90000 || clip.at(2)!=135000 ||
                clip.mark(0,90000) || clip.mark(1,135000) || clip.mark(2,180001) ||
                clip.mark(0,-1) || !clip.mark(1,123456) || clip.at(1)!=123456)
            throw new AssertionError("Invalid pause point order");
        reject(() -> new FilmPoints(180001));
        reject(() -> new FilmPoints(0));
        byte[] mp4 = new byte[]{0,0,0,24,'f','t','y','p','i','s','o','m'};
        if (!FilmPoints.mp4(FilmPoints.MAX_BYTES,mp4) || FilmPoints.mp4(FilmPoints.MAX_BYTES+1,mp4)
                || FilmPoints.mp4(512,new byte[12]) || FilmPoints.mp4(512,new byte[0]))
            throw new AssertionError("Invalid clip metadata accepted");
        System.out.println("PlayerX local MP4 constraints and private pause points passed");
        System.out.println("PlayerX pitch, shirt numbers, accessible ball descriptions and scan order passed");
    }
}
