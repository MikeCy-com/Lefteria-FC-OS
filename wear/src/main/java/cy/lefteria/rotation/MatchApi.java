package cy.lefteria.rotation;

import android.content.Context;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URI;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONArray;
import org.json.JSONObject;

final class MatchApi {
    static final class HttpError extends IOException {
        private static final long serialVersionUID = 1L;
        final int status;
        HttpError(int status) { super("Match request failed"); this.status=status; }
    }
    static JSONObject send(Context context, byte[] secret, String action, int version, int step) throws Exception {
        JSONObject body=new JSONObject().put("action",action);
        if(action.equals("confirm")) body.put("version",version).put("step",step);
        JSONObject state=request(context, secret, false, body);
        String status=state.getString("status");
        if(!(status.equals("running")||status.equals("paused")||status.equals("finished")||status.equals("ready")) ||
            state.getInt("version")<1 || state.getInt("elapsed_seconds")<0 || state.getInt("duration_seconds")<1 ||
            state.getJSONArray("enter").length()>30 || state.getJSONArray("leave").length()>30)
            throw new IOException("Invalid match state");
        return state;
    }
    static JSONObject request(Context context, byte[] secret, boolean training, JSONObject body) throws Exception {
        String path=training ? "/api/watch/training-clock" : "/api/watch/rotation-clock";
        URL url = URI.create(context.getString(R.string.club_origin) + path).toURL();
        HttpsURLConnection c=(HttpsURLConnection)url.openConnection();
        try {
            c.setRequestMethod("POST");
            c.setInstanceFollowRedirects(false);
            c.setConnectTimeout(4000); c.setReadTimeout(5000);
            c.setUseCaches(false); c.setDoOutput(true);
            c.setRequestProperty("Content-Type","application/json");
            c.setRequestProperty("Authorization",(training ? "TrainingWatch " : "MatchWatch ")+WatchKey.hex(secret));
            try(OutputStream out=c.getOutputStream()) { out.write(body.toString().getBytes(StandardCharsets.UTF_8)); }
            int code=c.getResponseCode();
            if(code!=200) throw new HttpError(code);
            try(InputStream in=c.getInputStream(); ByteArrayOutputStream out=new ByteArrayOutputStream()) {
                byte[] buffer=new byte[2048]; int n;
                while((n=in.read(buffer))!=-1) {
                    if(out.size()+n>32768) throw new IOException("Oversized match response");
                    out.write(buffer,0,n);
                }
                return new JSONObject(out.toString("UTF-8"));
            }
        } finally { c.disconnect(); }
    }
    static String names(JSONArray players) {
        StringBuilder list=new StringBuilder();
        for(int i=0;i<players.length();i++) {
            JSONObject p=players.optJSONObject(i);
            if(p==null)continue;
            if(list.length()>0)list.append(", ");
            if(!p.isNull("number"))list.append(p.optString("number")).append(" ");
            list.append(p.optString("name",""));
        }
        return list.toString();
    }
}
