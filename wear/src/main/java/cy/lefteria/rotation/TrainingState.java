package cy.lefteria.rotation;

import android.os.SystemClock;
import java.io.IOException;
import java.util.Locale;
import org.json.JSONArray;
import org.json.JSONObject;

final class TrainingState {
    final String status, title, nextTitle, kind;
    final int version, step, count, duration, elapsed;
    final long received = SystemClock.elapsedRealtime();

    TrainingState(JSONObject raw) throws Exception {
        status=raw.getString("status"); version=raw.getInt("version");
        step=raw.getInt("step"); elapsed=raw.getInt("elapsed_seconds");
        JSONArray steps=raw.getJSONArray("steps"); count=steps.length();
        if (!("ready".equals(status)||"running".equals(status)||"paused".equals(status)||
                "break".equals(status)||"finished".equals(status)) || version<1 || count<1 || count>24 ||
                step<0 || step>=count) throw new IOException("Invalid training clock");
        for (int i=0;i<count;i++) {
            JSONObject item=steps.getJSONObject(i);
            String name=item.getString("title"), type=item.getString("kind");
            int seconds=item.getInt("duration_seconds");
            if(name.trim().isEmpty() || name.length()>180 || seconds<1 || seconds>7200 ||
                !("recovery".equals(type)||"drill".equals(type))) throw new IOException("Invalid training step");
        }
        JSONObject current=steps.getJSONObject(step);
        title=current.getString("title"); kind=current.getString("kind"); duration=current.getInt("duration_seconds");
        nextTitle=step+1<count?steps.getJSONObject(step+1).getString("title"):null;
        if(elapsed<0||elapsed>duration)throw new IOException("Invalid elapsed time");
    }
    boolean fresh() {return SystemClock.elapsedRealtime()-received<15000;}
    int remaining() {
        int delta="running".equals(status)?(int)((SystemClock.elapsedRealtime()-received)/1000):0;
        return Math.max(0,duration-elapsed-delta);
    }
    String countdown() {int remaining=remaining();return String.format(Locale.ROOT,"%02d:%02d",remaining/60,remaining%60);}
    String primaryAction() {
        switch(status) {
            case "ready":return "start";
            case "paused":return "resume";
            case "running":return "pause";
            case "break":return "next";
            default:return "";
        }
    }
}
