package cy.lefteria.member;

import java.time.*;
import java.time.format.DateTimeFormatter;
import java.util.Locale;
import java.util.Map;

/** An exercise preview may stay behind the dialog. The transfer code never belongs to it. */
record WeeklyAssignment(LocalDate monday, Position position, boolean fixed, Integer version,
                        String title,String objective,Integer size) {
    enum Position {
        GOALKEEPER("Τερματοφύλακας","goalkeeper"), DEFENDER("Αμυντικός","defender"),
        FULLBACK("Πλάγιος αμυντικός","defender"), MIDFIELDER("Μέσος","midfielder"),
        WINGER("Εξτρέμ","forward"), STRIKER("Επιθετικός","forward");
        final String label,art;
        Position(String label,String art) { this.label=label; this.art=art; }
        String id() { return name().toLowerCase(Locale.ROOT); }
        static Position of(Object key) {
            if (key==null) return null;
            for (Position item:values()) if (item.id().equals(key)) return item;
            throw new IllegalArgumentException();
        }
    }

    private static String line(Object input,int max) {
        if (!(input instanceof String s) || s.trim().isEmpty() || s.length()>max ||
                s.codePoints().anyMatch(c->c=='<' || c=='>' || Character.isISOControl(c) ||
                        Character.getType(c)==Character.FORMAT || c==0x2028 || c==0x2029))
            throw new IllegalArgumentException();
        return s;
    }

    private static WeeklyAssignment read(Map<String,Object> row,Position selected) {
        LocalDate week=LocalDate.parse(line(row.get("week_start"),10));
        Position position=Position.of(row.get("position"));
        if (week.getDayOfWeek()!=DayOfWeek.MONDAY || !(row.get("fixed_position") instanceof Boolean fixed)
                || fixed && position==null || selected!=null && selected!=position)
            throw new IllegalArgumentException();
        if (row.get("version")==null) {
            if (row.get("title")!=null || row.get("objective")!=null || row.get("size")!=null)
                throw new IllegalArgumentException();
            return new WeeklyAssignment(week,position,fixed,null,null,null,null);
        }
        if (position==null || !(row.get("version") instanceof Integer v) || v<1 ||
                !(row.get("size") instanceof Integer n) || n!=5 && n!=7 && n!=9 && n!=11)
            throw new IllegalArgumentException();
        return new WeeklyAssignment(week,position,fixed,v,line(row.get("title"),96),line(row.get("objective"),240),n);
    }

    static WeeklyAssignment preview(Map<String,Object> row,Position selected) {
        if (row.get("code")!=null || row.get("expires_at")!=null) throw new IllegalArgumentException();
        return read(row,selected);
    }

    String date() { return monday.format(DateTimeFormatter.ofPattern("dd.MM.yyyy",Locale.ROOT)); }

    static final class Pass {
        final String code;
        final Instant expiry;
        private Pass(String code,Instant expiry) { this.code=code; this.expiry=expiry; }
        long remaining(Instant now) { return Math.max(0,Duration.between(now,expiry).toMillis()); }
        String grouped() { return code.substring(0,4)+" "+code.substring(4,8)+" "+code.substring(8,12)+" "+code.substring(12); }
    }

    Pass verify(Map<String,Object> row,Instant now) {
        if (version==null || !equals(read(row,position)) || !(row.get("code") instanceof String code)
                || !code.matches("[0-9A-F]{16}")) throw new IllegalArgumentException();
        Instant expires=OffsetDateTime.parse(line(row.get("expires_at"),48)).toInstant();
        Instant end=monday.plusWeeks(1).atStartOfDay(ZoneId.of("Asia/Nicosia")).toInstant();
        if (!expires.isAfter(now) || expires.isAfter(now.plusSeconds(300)) || expires.isAfter(end) ||
                now.isBefore(monday.atStartOfDay(ZoneId.of("Asia/Nicosia")).toInstant()))
            throw new IllegalArgumentException();
        return new Pass(code,expires);
    }
}
