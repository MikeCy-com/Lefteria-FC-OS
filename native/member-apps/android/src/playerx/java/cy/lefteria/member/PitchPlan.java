package cy.lefteria.member;

import java.util.*;

/** A shirt number identifies a marker. Its position in the response never does. */
final class PitchPlan {
    record Mark(int number, String kind, int x, int y, String label, String cue) {
        Mark {
            if (number < 1 || number > 22 || x < 0 || x > 100 || y < 0 || y > 100
                    || !Arrays.asList("self","teammate","opponent","space").contains(kind)
                    || label.trim().isEmpty() || cue.trim().isEmpty()) throw new IllegalArgumentException();
        }
        String description(int ball) {
            String role = switch (kind) {
                case "self" -> "Εσύ";
                case "teammate" -> "Συμπαίκτης";
                case "opponent" -> "Αντίπαλος";
                default -> "Χώρος";
            };
            String lane = y < 34 ? "πάνω" : y > 66 ? "κάτω" : "στη μέση";
            String side = x < 34 ? "αριστερά" : x > 66 ? "δεξιά" : "στο κέντρο";
            return number + " · " + role + (ball == number ? " με την μπάλα" : "") +
                    " · " + label + " (" + lane + ", " + side + ")";
        }
    }

    /** Drawing and hit testing use the same inset and points, including the offset ball. */
    record Layout(float width,float height,float density) {
        float radius() { return Math.min(width/27f,17*density); }
        float inset() { return 1.6f*radius(); }
        float x(Mark mark) { return inset()+(width-2*inset())*mark.x()/100; }
        float y(Mark mark) { return inset()+(height-2*inset())*mark.y()/100; }
        float ballX(Mark mark) { return x(mark)+.8f*radius(); }
        float ballY(Mark mark) { return y(mark)+.8f*radius(); }

        Mark hit(PitchPlan scene,float x,float y) {
            if (!(width>0 && height>0 && density>0 && x>=0 && x<=width && y>=0 && y<=height)) return null;
            Mark holder=scene.marker(scene.ball);
            if (Math.hypot(x-ballX(holder),y-ballY(holder))<=.45f*radius()) return holder;
            Mark nearest=null;
            double limit=24*density;
            for (Mark mark:scene.markers) {
                double d=Math.hypot(x-x(mark),y-y(mark));
                if (d<=limit) { nearest=mark; limit=d; }
            }
            return nearest;
        }
    }

    final List<Mark> markers, scan;
    final int ball;

    PitchPlan(List<Mark> scene, int holder) {
        if (scene.size() < 5 || scene.size() > 7) throw new IllegalArgumentException();
        markers = Collections.unmodifiableList(new ArrayList<>(scene));
        ball = holder;
        Set<Integer> numbers = new HashSet<>();
        int selves = 0;
        for (Mark mark : markers) {
            if (!numbers.add(mark.number())) throw new IllegalArgumentException();
            if ("self".equals(mark.kind())) selves++;
        }
        if (selves != 1 || "space".equals(marker(ball).kind())) throw new IllegalArgumentException();

        // Start from possession, then look for pressure and a wider option.
        // Never consult feedback or derive a recommended answer here.
        Set<Mark> route = new LinkedHashSet<>();
        route.add(marker(ball));
        for (String kind : new String[]{"opponent","space","teammate","self"}) {
            for (Mark point : markers) {
                if (kind.equals(point.kind()) && route.add(point)) break;
            }
        }
        route.addAll(markers);
        scan = Collections.unmodifiableList(new ArrayList<>(route).subList(0,3));
    }

    Mark marker(int number) {
        for (Mark marker : markers) if (marker.number() == number) return marker;
        throw new IllegalArgumentException();
    }
}
