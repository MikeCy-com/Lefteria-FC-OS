package cy.lefteria.rotation;

import android.app.*;
import android.content.Context;
import android.content.Intent;
import android.os.Build;
import android.os.IBinder;
import android.os.SystemClock;
import java.util.Arrays;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import org.json.JSONObject;

public final class MatchService extends Service {
    static final String MONITOR="monitor", CONFIRM="confirm";
    static final int LIVE=401,DUE=402;
    static final class Snapshot {
        final JSONObject state;
        final String message, fingerprint;
        final long received;
        Snapshot(JSONObject state,String message,String fingerprint) {
            this.state=state;this.message=message;this.fingerprint=fingerprint;this.received=SystemClock.elapsedRealtime();
        }
        boolean canConfirm() {
            return state!=null && "running".equals(state.optString("status")) && !state.isNull("next_step") &&
                state.optInt("elapsed_seconds")<state.optInt("duration_seconds") &&
                state.optInt("elapsed_seconds",-1)>=state.optInt("next_due_seconds",Integer.MAX_VALUE) &&
                SystemClock.elapsedRealtime()-received<15000;
        }
    }
    static volatile Snapshot latest=new Snapshot(null,"","");
    static volatile boolean active;
    private final ScheduledExecutorService queue=Executors.newSingleThreadScheduledExecutor();
    private String alerted="";
    private long started;
    private volatile boolean closed;

    @Override public void onCreate() {
        super.onCreate();active=true;started=SystemClock.elapsedRealtime();
        NotificationManager manager=getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel("match-monitor","Χρονόμετρο αγώνα",NotificationManager.IMPORTANCE_LOW));
        manager.createNotificationChannel(new NotificationChannel("match-due","Ειδοποιήσεις αλλαγών",NotificationManager.IMPORTANCE_HIGH));
        startForeground(LIVE,note(false,null));
        queue.scheduleWithFixedDelay(()->sync(null),0,5,TimeUnit.SECONDS);
    }
    @Override public int onStartCommand(Intent intent,int flags,int startId) {
        if(intent!=null && CONFIRM.equals(intent.getAction()))queue.execute(()->sync(intent));
        return START_NOT_STICKY;
    }
    @Override public IBinder onBind(Intent intent){return null;}

    private void sync(Intent action) {
        if(closed)return;
        byte[] secret=null;
        try {
            secret=WatchKey.load(this,false);
            if(secret==null) {stopSelf();return;}
            String fingerprint=WatchKey.fingerprint(secret);
            boolean confirm=action!=null;
            if(confirm&&(!fingerprint.equals(action.getStringExtra("fingerprint"))||
                getSystemService(KeyguardManager.class).isDeviceLocked()))return;
            JSONObject state=MatchApi.send(this,secret,confirm?"confirm":"read",
                confirm?action.getIntExtra("version",-1):0,confirm?action.getIntExtra("step",-1):0);
            if(closed)return;
            WatchKey.preferences(this).edit().putBoolean("paired",true).apply();
            Snapshot current=new Snapshot(state,confirm?"Η αλλαγή καταχωρίστηκε.":"",fingerprint);
            latest=current;
            NotificationManager manager=getSystemService(NotificationManager.class);
            if(current.canConfirm()) {
                String key=fingerprint+":"+state.getInt("version")+":"+state.getInt("next_step");
                if(!key.equals(alerted)) {manager.notify(DUE,note(true,current));alerted=key;}
            } else {
                manager.cancel(DUE);alerted="";
            }
            if("finished".equals(state.getString("status"))) {
                latest=new Snapshot(null,"Ο αγώνας ολοκληρώθηκε.","");WatchKey.clear(this);stopSelf();
            }
        } catch(MatchApi.HttpError e) {
            if(closed)return;
            if(e.status==401||e.status==403) {
                if(WatchKey.preferences(this).getBoolean("paired",false)) {
                    WatchKey.clear(this);latest=new Snapshot(null,"Η σύνδεση αγώνα έληξε.","");stopSelf();
                } else if(SystemClock.elapsedRealtime()-started>5*60_000) {
                    latest=new Snapshot(null,"Η σύζευξη έληξε. Δοκιμάστε ξανά.","");WatchKey.clear(this);stopSelf();
                } else latest=new Snapshot(null,"Περιμένει σύνδεση από το κινητό.","");
            } else latest=new Snapshot(null,e.status==409?"Το πλάνο άλλαξε. Γίνεται συγχρονισμός.":"Ο διακομιστής δεν είναι διαθέσιμος.","");
            getSystemService(NotificationManager.class).cancel(DUE);alerted="";
        } catch(Exception e) {
            if(!closed) {
                latest=new Snapshot(null,"Η σύνδεση διακόπηκε. Αναμονή για συγχρονισμό.","");
                getSystemService(NotificationManager.class).cancel(DUE);alerted="";
                if(SystemClock.elapsedRealtime()-started>4*60*60_000L)stopSelf();
            }
        } finally { if(secret!=null)Arrays.fill(secret,(byte)0); }
    }

    static Intent confirmIntent(Context ctx, Snapshot s) {
        return new Intent(ctx,MatchService.class).setAction(CONFIRM)
            .setData(android.net.Uri.parse("lefteria-watch://confirm/"+s.fingerprint+"/"+s.state.optInt("version")+"/"+s.state.optInt("next_step")))
            .putExtra("version",s.state.optInt("version")).putExtra("step",s.state.optInt("next_step"))
            .putExtra("fingerprint",s.fingerprint);
    }
    private Notification note(boolean due,Snapshot state) {
        PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,MatchActivity.class),
            PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        Notification.Builder builder=new Notification.Builder(this,due?"match-due":"match-monitor")
            .setSmallIcon(R.drawable.clock).setContentTitle("Λευτεριά · Αγώνας")
            .setContentText(due?"Ώρα για την επόμενη αλλαγή.":"Παρακολούθηση αγώνα")
            .setContentIntent(open).setLocalOnly(true).setVisibility(Notification.VISIBILITY_PRIVATE)
            .setOngoing(!due).setShowWhen(due).setAutoCancel(false);
        if(due&&state!=null) {
            PendingIntent click=PendingIntent.getForegroundService(this,2,confirmIntent(this,state),
                PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
            Notification.Action.Builder action=new Notification.Action.Builder(null,"Έγινε",click);
            if(Build.VERSION.SDK_INT>=31)action.setAuthenticationRequired(true);
            builder.addAction(action.build());
        }
        return builder.build();
    }
    @Override public void onTimeout(int startId,int type){stopSelf(startId);}
    @Override public void onDestroy() {
        closed=true;active=false;queue.shutdownNow();
        if(latest.state!=null)latest=new Snapshot(null,"Η παρακολούθηση σταμάτησε.","");
        getSystemService(NotificationManager.class).cancel(DUE);
        stopForeground(STOP_FOREGROUND_REMOVE);super.onDestroy();
    }
}
