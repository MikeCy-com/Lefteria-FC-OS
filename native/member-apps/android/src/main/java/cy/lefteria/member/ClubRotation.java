package cy.lefteria.member;

import java.time.*;
import java.util.*;

/** The server owns the match clock and the rotation plan. Only the displayed time advances locally. */
final class ClubRotation {
    record Period(int start,int end,List<String> field,List<String> in,List<String> out) {}
    final ClubMatch sheet;
    final String status;
    final int version,elapsed,duration,step;
    final Instant stamp;
    final long sampled;
    final List<Period> periods;
    final Map<String,ClubMatch.Player> players;

    static boolean eligible(ClubMatch sheet) {
        return sheet!=null && "coach".equals(sheet.role) && ClubAgenda.ACADEMY.equals(sheet.owner) &&
                !sheet.ambiguousSquad && !sheet.stale && sheet.confirmed && sheet.duration>0 && sheet.version>0 &&
                ("selected".equals(sheet.state) || sheet.completed);
    }

    private static int number(Map<String,Object> page,String name,int min,int max) {
        int value=ClubDay.count(page.get(name));
        if (value<min || value>max) throw new SecurityException();
        return value;
    }
    private static List<String> ids(Object raw,Set<String> roster) {
        if (!(raw instanceof List<?> list) || list.size()>roster.size()) throw new SecurityException();
        List<String> keys=new ArrayList<>();
        for (Object value:list) {
            if (!(value instanceof String id) || !roster.contains(id) || keys.contains(id)) throw new SecurityException();
            keys.add(id);
        }
        return Collections.unmodifiableList(keys);
    }
    private static List<String> difference(List<String> first,List<String> second) {
        var result=new ArrayList<>(first);
        result.removeAll(second);
        return result;
    }

    ClubRotation(ClubMatch sheet,Map<String,Object> data,long sampled) {
        if (!eligible(sheet)) throw new SecurityException();
        this.sheet=sheet;
        this.sampled=sampled;
        status=ClubDay.text(data.get("status"),12);
        if (!Arrays.asList("ready","running","paused","finished").contains(status)) throw new SecurityException();
        version=number(data,"version",1,Integer.MAX_VALUE);
        duration=number(data,"duration_seconds",60,10800);
        elapsed=number(data,"elapsed_seconds",0,duration);
        stamp=OffsetDateTime.parse(ClubDay.text(data.get("server_time"),64)).toInstant();
        if (duration!=sheet.duration*60) throw new SecurityException();

        // The clock endpoint has no match echo. Use only its scoped path and verify every attendee in order.
        var roster=new LinkedHashMap<String,ClubMatch.Player>();
        for (var player:sheet.squad) if (sheet.present.contains(player.id)) roster.put(player.id,player);
        var rows=ClubDay.rows(data,"players",60);
        if (rows.size()!=sheet.attendanceOrder.size()) throw new SecurityException();
        for (int i=0;i<rows.size();i++) {
            var row=rows.get(i);
            String key=sheet.attendanceOrder.get(i);
            var expected=roster.get(key);
            if (expected==null || !key.equals(row.get("id")) || !expected.name.equals(row.get("name")) ||
                    !Integer.valueOf(expected.number).equals(row.get("number"))) throw new SecurityException();
        }
        players=Collections.unmodifiableMap(roster);

        List<Period> plan=new ArrayList<>();
        int count=Math.min(sheet.format,rows.size()),start=0;
        List<String> previous=Collections.emptyList();
        for (var row:ClubDay.rows(data,"periods",60)) {
            int from=number(row,"start_seconds",0,duration-1),to=number(row,"end_seconds",1,duration);
            var field=ids(row.get("on_field"),sheet.present);
            var in=ids(row.get("enter"),sheet.present);
            var out=ids(row.get("leave"),sheet.present);
            if (start!=from || to<=from || field.size()!=count ||
                    plan.isEmpty() && !field.equals(sheet.attendanceOrder.subList(0,count)) ||
                    !in.equals(difference(field,previous)) || !out.equals(difference(previous,field)) ||
                    !plan.isEmpty() && in.isEmpty()) throw new SecurityException();
            plan.add(new Period(from,to,field,in,out));
            start=to;
            previous=field;
        }
        if (start!=duration) throw new SecurityException();
        periods=Collections.unmodifiableList(plan);
        step=number(data,"confirmed_step",0,plan.size()-1);
        if (plan.get(step).start>elapsed ||
                "ready".equals(status) && (step!=0 || elapsed!=0 || version!=sheet.version) ||
                "paused".equals(status) && elapsed==duration) throw new SecurityException();
    }

    int seconds(long now) {
        return elapsed+("running".equals(status) ? (int)Math.min(duration-elapsed,Math.max(0,now-sampled)/1000) : 0);
    }
    Period next() { return step+1<periods.size()?periods.get(step+1):null; }
    String names(List<String> ids) {
        List<String> labels=new ArrayList<>();
        for (String id:ids) labels.add(players.get(id).label());
        return String.join(", ",labels);
    }
    static String time(int s) { return String.format(Locale.ROOT,"%02d:%02d",s/60,s%60); }

    boolean allows(String action,int at,LocalDate today) {
        if (version==Integer.MAX_VALUE || "finished".equals(status) || sheet.completed && !"finish".equals(action)) return false;
        return switch(action) {
            case "start" -> "ready".equals(status) && "selected".equals(sheet.state) && sheet.date.equals(today.toString());
            case "pause" -> "running".equals(status) && at<duration;
            case "resume" -> "paused".equals(status) && at<duration;
            case "confirm" -> "running".equals(status) && next()!=null && at>=next().start && at<duration;
            case "finish" -> "running".equals(status) || "paused".equals(status);
            default -> false;
        };
    }

    // A watch may have advanced the clock since it was opened. Never switch to a different step on the user's behalf.
    Map<String,Object> command(ClubRotation fresh,String action,LocalDate today) {
        if (!sheet.sameSheet(fresh.sheet) || !periods.equals(fresh.periods) || !status.equals(fresh.status) ||
                version!=fresh.version || step!=fresh.step || fresh.elapsed<elapsed ||
                !fresh.allows(action,fresh.elapsed,today)) throw new SecurityException();
        Map<String,Object> body=new LinkedHashMap<>();
        body.put("action",action);
        body.put("version",version);
        if ("confirm".equals(action)) body.put("step",step+1);
        return body;
    }
    boolean accepts(ClubRotation saved,String action) {
        String expected=switch(action) {
            case "start","resume","confirm" -> "running";
            case "pause" -> "paused";
            case "finish" -> "finished";
            default -> "";
        };
        return saved.version==version+1 && saved.status.equals(expected) && saved.elapsed>=elapsed &&
                saved.step==step+("confirm".equals(action)?1:0) && periods.equals(saved.periods) &&
                sheet.sameSheet(saved.sheet);
    }
}
