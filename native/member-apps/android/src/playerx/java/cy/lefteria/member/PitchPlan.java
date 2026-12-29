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
