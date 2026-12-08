package cy.lefteria.rotation;

import android.Manifest;
import android.app.Activity;
import android.app.NotificationManager;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.*;
import java.util.Arrays;
import java.util.Locale;
import org.json.JSONObject;

public final class MatchActivity extends Activity {
    private TextView clock,change,info,code;
    private Button connect,confirm,stop,training;
    private String fingerprint="",localMessage="";
    private final Handler handler=new Handler(Looper.getMainLooper());
    private final Runnable tick=new Runnable(){public void run(){render();handler.postDelayed(this,500);}};

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        int pad=(int)(getResources().getDisplayMetrics().density*16);
        LinearLayout layout=new LinearLayout(this);layout.setOrientation(LinearLayout.VERTICAL);
        layout.setGravity(Gravity.CENTER_HORIZONTAL);layout.setPadding(pad,pad,pad,pad);
        ScrollView scroll=new ScrollView(this);scroll.addView(layout);setContentView(scroll);
        clock=text(layout,27);change=text(layout,17);info=text(layout,14);code=text(layout,16);
        connect=button(layout,"Σύνδεση αγώνα",this::startMonitoring);
        training=button(layout,"Προπόνηση",()->startActivity(new Intent(this,TrainingActivity.class)));
        confirm=button(layout,"Έγινε η αλλαγή",()->{
            MatchService.Snapshot s=MatchService.latest;
            if(s.canConfirm()){confirm.setEnabled(false);startForegroundService(MatchService.confirmIntent(this,s));}
        });
        stop=button(layout,"Τερματισμός παρακολούθησης",()->{
            stopService(new Intent(this,MatchService.class));WatchKey.clear(this);fingerprint="";
        });
    }
    private TextView text(LinearLayout parent,int size){
        TextView view=new TextView(this);view.setTextSize(size);view.setGravity(Gravity.CENTER);parent.addView(view);return view;
    }
    private Button button(LinearLayout parent,String title,Runnable action){
        Button view=new Button(this);view.setText(title);view.setAllCaps(false);view.setOnClickListener(v->action.run());parent.addView(view);return view;
    }
    private void startMonitoring(){
        localMessage="";
        if(getString(R.string.club_origin).endsWith(".invalid")){localMessage="Χρειάζεται διεύθυνση της εφαρμογής του συλλόγου.";return;}
        if(Build.VERSION.SDK_INT>=33&&checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},10);return;
        }
        if(!getSystemService(NotificationManager.class).areNotificationsEnabled()) {
            startActivity(new Intent(android.provider.Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(android.provider.Settings.EXTRA_APP_PACKAGE,getPackageName()));return;
        }
        try {
            byte[] key=WatchKey.load(this,true);fingerprint=WatchKey.fingerprint(key);Arrays.fill(key,(byte)0);
            startForegroundService(new Intent(this,MatchService.class).setAction(MatchService.MONITOR));
        }catch(Exception e){localMessage="Το ασφαλές κλειδί του ρολογιού δεν είναι διαθέσιμο.";}
    }
    @Override public void onRequestPermissionsResult(int request,String[] permissions,int[] grants){
        super.onRequestPermissionsResult(request,permissions,grants);
        if(request==10&&grants.length>0&&grants[0]==PackageManager.PERMISSION_GRANTED)startMonitoring();
    }
    private void render(){
        boolean active=MatchService.active;MatchService.Snapshot snapshot=MatchService.latest;
        JSONObject state=active?snapshot.state:null;
        connect.setVisibility(active?View.GONE:View.VISIBLE);
        training.setVisibility(active?View.GONE:View.VISIBLE);
        stop.setVisibility(active?View.VISIBLE:View.GONE);
        confirm.setVisibility(state!=null&&snapshot.canConfirm()?View.VISIBLE:View.GONE);confirm.setEnabled(snapshot.canConfirm());
        if(state==null) {
            clock.setText("Χρονόμετρο αγώνα");change.setText("");
            info.setText(!localMessage.isEmpty()?localMessage:snapshot.message.isEmpty()?"Συνδέστε το ρολόι με τον αγώνα από το κινητό του προπονητή.":snapshot.message);
            if(active&&!WatchKey.preferences(this).getBoolean("paired",false)) {
                if(fingerprint.isEmpty())try {byte[] key=WatchKey.load(this,false);if(key!=null){fingerprint=WatchKey.fingerprint(key);Arrays.fill(key,(byte)0);}}catch(Exception ignored){}
                code.setText(fingerprint.toUpperCase(Locale.ROOT).replaceAll("(.{4})(?!$)"," $1 ").trim().replaceAll(" +"," "));
            }else code.setText("");
            return;
        }
        code.setText("");
        if("ready".equals(state.optString("status"))) {
            clock.setText("00:00");change.setText("");
            info.setText("Το ρολόι συνδέθηκε. Αναμονή για τη σέντρα από το κινητό.");
            return;
        }
        int elapsed=state.optInt("elapsed_seconds");
        boolean running="running".equals(state.optString("status"));
        if(running)elapsed+=(int)((SystemClock.elapsedRealtime()-snapshot.received)/1000);
        elapsed=Math.min(elapsed,state.optInt("duration_seconds"));
        clock.setText(String.format(Locale.ROOT,"%02d:%02d",elapsed/60,elapsed%60));
        if(state.isNull("next_step")){change.setText("Δεν απομένουν προγραμματισμένες αλλαγές.");}
        else {
            int remaining=Math.max(0,state.optInt("next_due_seconds")-elapsed);
            String next=remaining==0?"Επόμενη αλλαγή":String.format(Locale.ROOT,"Αλλαγή σε %02d:%02d",remaining/60,remaining%60);
            String enter=MatchApi.names(state.optJSONArray("enter")),leave=MatchApi.names(state.optJSONArray("leave"));
            change.setText(next+(enter.isEmpty()?"":"\nΜπαίνουν: "+enter)+(leave.isEmpty()?"":"\nΒγαίνουν: "+leave));
        }
        info.setText(running?snapshot.message:"Παύση αγώνα");
    }
    @Override protected void onResume(){super.onResume();handler.post(tick);}
    @Override protected void onPause(){handler.removeCallbacks(tick);super.onPause();}
}
