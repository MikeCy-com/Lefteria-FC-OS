package cy.lefteria.rotation;

import android.app.*;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Build;
import android.os.IBinder;
import android.os.SystemClock;
import java.util.Arrays;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import org.json.JSONObject;

public final class TrainingService extends Service {
    private static final int LIVE=501, DUE=502;
    private static final String MONITOR_CHANNEL="training-monitor", ALERT_CHANNEL="training-boundary";
    private final ScheduledExecutorService queue=Executors.newSingleThreadScheduledExecutor();
    static volatile TrainingState latest;
    static volatile boolean active;
    static volatile String message="";
    private long started;
    private String lastFingerprint;
    private volatile boolean closed;

    @Override public void onCreate(){
        super.onCreate(); active=true; started=SystemClock.elapsedRealtime();
        NotificationManager manager=getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel(MONITOR_CHANNEL,"Χρονόμετρο προπόνησης",NotificationManager.IMPORTANCE_LOW));
        NotificationChannel boundaries=new NotificationChannel(ALERT_CHANNEL,"Αλλαγές άσκησης και διαλείμματα",NotificationManager.IMPORTANCE_HIGH);
        boundaries.enableVibration(true);
        manager.createNotificationChannel(boundaries);
        startForeground(LIVE,note("Παρακολούθηση προπόνησης",false,null,null).build());
        queue.scheduleWithFixedDelay(()->sync(null),0,5,TimeUnit.SECONDS);
    }
    @Override public int onStartCommand(Intent intent,int flags,int id){
        if(intent!=null && intent.hasExtra("version"))queue.execute(()->sync(intent));
        return START_NOT_STICKY;
    }
    @Override public IBinder onBind(Intent intent){return null;}
    static Intent action(Context ctx, String action, TrainingState state, String fingerprint){
        return new Intent(ctx,TrainingService.class).setAction(action)
            .setData(android.net.Uri.parse("lefteria-watch://training/"+fingerprint+"/"+state.version+"/"+action))
            .putExtra("version",state.version).putExtra("fingerprint",fingerprint);
    }
    private void sync(Intent action){
        if(closed)return;
        byte[] secret=null;
        try{
            secret=WatchKey.load(this,false,true);
            if(secret==null){stopSelf();return;}
            String fingerprint=WatchKey.trainingFingerprint(secret);
            TrainingState prior=fingerprint.equals(lastFingerprint)?latest:null;
            JSONObject body=new JSONObject().put("action",action==null?"read":action.getAction());
            if(action!=null){
                if(!fingerprint.equals(action.getStringExtra("fingerprint")) || getSystemService(KeyguardManager.class).isDeviceLocked() ||
                    prior==null || !prior.fresh() || prior.version!=action.getIntExtra("version",-1)) return;
                body.put("version",prior.version);
            }
            TrainingState state=new TrainingState(MatchApi.request(this,secret,true,body));
            if(closed)return;
            lastFingerprint=fingerprint;
            latest=state;message="";
            var prefs=WatchKey.trainingPreferences(this);
            prefs.edit().putBoolean("paired",true).apply();
            NotificationManager manager=getSystemService(NotificationManager.class);
            if("finished".equals(state.status)){
                prefs.edit().clear().apply();latest=null;message="Η προπόνηση ολοκληρώθηκε.";
                manager.notify(DUE,note(message,true,null,null).build());stopSelf();return;
            }
            int announced = prefs.getInt("announced", 0);
            boolean announcedStep = announced > 0 && announced <= state.version
                && prefs.getInt("announcedStep", -1) == state.step
                && fingerprint.equals(prefs.getString("announcedPair", null));
            boolean withdrawn = announcedStep && prefs.getInt("withdrawn", 0) == announced;
            if ("break".equals(state.status)) {
                boolean sameBreak = announcedStep && announced == state.version;
                if (!sameBreak || withdrawn) {
                    String text = state.nextTitle != null ? "Διάλειμμα. Επόμενη άσκηση: " + state.nextTitle
                        : "Η τελευταία άσκηση ολοκληρώθηκε.";
                    postReminder(manager, prefs, note(text, true, state, fingerprint), state, fingerprint, sameBreak);
                }
            } else if ("recovery".equals(state.kind) && "running".equals(state.status)) {
                // A saved step cannot rewind after its break. A notice for this
                // running recovery stays the same cue across pause/resume versions.
                if (!announcedStep || withdrawn) {
                    Notification.Builder recovery = note("Ώρα για αποκατάσταση: " + state.title, true, null, null);
                    postReminder(manager, prefs, recovery, state, fingerprint, withdrawn);
                }
            } else if ("recovery".equals(state.kind) && "paused".equals(state.status) && announcedStep) {
                withdrawReminder();
            } else {
                showDrillTransition(manager,prefs,prior,state,fingerprint,action!=null);
            }
        } catch(MatchApi.HttpError error){
            if(closed)return;
            latest=null;withdrawReminder();
            var prefs=WatchKey.trainingPreferences(this);
            if(error.status==401||error.status==403){
                if(prefs.getBoolean("paired",false)||SystemClock.elapsedRealtime()-started>300000){
                    message="Η σύνδεση προπόνησης έληξε.";prefs.edit().clear().apply();stopSelf();
                }else message="Αναμονή σύνδεσης από τον προπονητή.";
            }else message=error.status==409?"Το χρονόμετρο άλλαξε. Γίνεται συγχρονισμός.":"Η προπόνηση δεν είναι διαθέσιμη.";
        }catch(Exception error){
            if(!closed){latest=null;message="Χωρίς σύνδεση. Αναμονή για συγχρονισμό.";withdrawReminder();}
        }finally{
            if(secret!=null)Arrays.fill(secret,(byte)0);
            if(SystemClock.elapsedRealtime()-started>4*60*60_000L)stopSelf();
        }
    }
    private void postReminder(NotificationManager manager, SharedPreferences prefs, Notification.Builder notice,
                              TrainingState state, String fingerprint, boolean silent) {
        if (silent) notice.setGroup("training-restored").setGroupAlertBehavior(Notification.GROUP_ALERT_SUMMARY);
        manager.notify(DUE, notice.build());
        prefs.edit().putInt("announced", state.version).putInt("announcedStep", state.step)
            .putString("announcedPair", fingerprint).remove("withdrawn").apply();
    }
    private void showDrillTransition(NotificationManager manager, SharedPreferences prefs, TrainingState previous,
                                    TrainingState current, String fingerprint, boolean watchCommand) {
        if (!"running".equals(current.status)) {
            manager.cancel(DUE);
            return;
        }
        boolean restored = prefs.getInt("withdrawn", 0) == current.version
            && prefs.getInt("announcedStep", -1) == current.step && fingerprint.equals(prefs.getString("announcedPair", null));
        // Keep the existing notice (or the coach's dismissal) during regular reads.
        boolean silent = restored;
        if (!restored) {
            if (previous != null && "running".equals(previous.status) && previous.step == current.step
                    && previous.version <= current.version) return;
            if (previous == null || watchCommand || !previous.fresh() || current.step <= previous.step || current.version <= previous.version) {
                manager.cancel(DUE);
                return;
            }
            // Remove the old break action without vibrating again for a drill already named.
            silent = "break".equals(previous.status) && current.step == previous.step + 1
                && previous.version == prefs.getInt("announced", 0);
            if (silent && !reminderVisible(manager)) return;
        }
        Notification.Builder drill = note("Ξεκίνησε η άσκηση: " + current.title, true, null, null);
        postReminder(manager, prefs, drill, current, fingerprint, silent);
    }
    private static boolean reminderVisible(NotificationManager manager) {
        for (var posted : manager.getActiveNotifications()) {
            if (posted.getId() == DUE) return true;
        }
        return false;
    }
    private void withdrawReminder(){
        NotificationManager manager=getSystemService(NotificationManager.class);
        var prefs=WatchKey.trainingPreferences(this);
        int announced=prefs.getInt("announced",0);
        // Remember only alerts we actually withdrew. A coach who already dismissed
        // the alert should not see it return after an outage or service restart.
        if(announced>0 && prefs.getInt("withdrawn",0)!=announced && reminderVisible(manager)){
            prefs.edit().putInt("withdrawn",announced).apply();
        }
        manager.cancel(DUE);
    }
    private Notification.Builder note(String text,boolean alert,TrainingState state,String fingerprint){
        PendingIntent open=PendingIntent.getActivity(this,51,new Intent(this,TrainingActivity.class),PendingIntent.FLAG_IMMUTABLE);
        Notification.Builder n=new Notification.Builder(this,alert?ALERT_CHANNEL:MONITOR_CHANNEL).setSmallIcon(R.drawable.clock)
            .setContentTitle("Λευτεριά · Προπόνηση").setContentText(text).setContentIntent(open)
            .setVisibility(Notification.VISIBILITY_PRIVATE).setLocalOnly(true).setOngoing(!alert).setAutoCancel(alert);
        if (alert) {
            String publicText = "Άνοιξε την προπόνηση για την ενημέρωση.";
            Notification redacted = new Notification.Builder(this, ALERT_CHANNEL)
                .setSmallIcon(R.drawable.clock).setContentTitle("Λευτεριά · Προπόνηση").setContentText(publicText)
                .setVisibility(Notification.VISIBILITY_PUBLIC).setLocalOnly(true).build();
            n.setStyle(new Notification.BigTextStyle().bigText(text)).setPublicVersion(redacted);
        }
        if(state!=null && "break".equals(state.status)){
            PendingIntent next=PendingIntent.getForegroundService(this,52,action(this,"next",state,fingerprint),PendingIntent.FLAG_IMMUTABLE);
            Notification.Action.Builder choice=new Notification.Action.Builder(null,state.nextTitle==null?"Ολοκλήρωση":"Επόμενη άσκηση",next);
            if(Build.VERSION.SDK_INT>=31)choice.setAuthenticationRequired(true);
            n.addAction(choice.build());
        }
        return n;
    }
    @Override public void onTimeout(int id,int type){stopSelf(id);}
    @Override public void onDestroy(){
        closed=true;active=false;latest=null;queue.shutdownNow();
        if(!"Η προπόνηση ολοκληρώθηκε.".equals(message))withdrawReminder();
        stopForeground(STOP_FOREGROUND_REMOVE);super.onDestroy();
    }
}
