package cy.lefteria.rotation;

import android.Manifest;
import android.app.*;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.util.Arrays;
import java.util.Locale;

public final class TrainingActivity extends Activity {
    private final Handler handler=new Handler(Looper.getMainLooper());
    private final Runnable tick=new Runnable(){public void run(){render();handler.postDelayed(this,500);}};
    private TextView stateText,clock,detail,upcoming,code;
    private Button pair,primary,endDrill,skip,finish,stop;
    private String fingerprint="",error="";
    private int submitted=-1;

    @Override public void onCreate(Bundle saved){
        super.onCreate(saved);getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        LinearLayout layout=new LinearLayout(this);layout.setOrientation(LinearLayout.VERTICAL);layout.setGravity(Gravity.CENTER_HORIZONTAL);
        int p=(int)(getResources().getDisplayMetrics().density*16);layout.setPadding(p,p,p,p);
        ScrollView scroll=new ScrollView(this);scroll.addView(layout);setContentView(scroll);
        stateText=text(layout,18);clock=text(layout,27);detail=text(layout,17);upcoming=text(layout,14);code=text(layout,16);
        pair=button(layout,"Σύνδεση προπόνησης",this::startMonitor);
        primary=button(layout,"",()->{TrainingState s=TrainingService.latest;if(s!=null)send(s,s.primaryAction());});
        endDrill=button(layout,"Τέλος άσκησης · διάλειμμα",()->send(TrainingService.latest,"next"));
        skip=button(layout,"Παράλειψη άσκησης",()->confirm("Παράλειψη άσκησης;","skip"));
        finish=button(layout,"Λήξη προπόνησης",()->confirm("Λήξη προπόνησης;","finish"));
        stop=button(layout,"Αποσύνδεση ρολογιού",()->{
            stopService(new Intent(this,TrainingService.class));WatchKey.trainingPreferences(this).edit().clear().commit();
            TrainingService.message="";fingerprint="";error="";
        });
    }
    private TextView text(LinearLayout layout,int size){
        TextView v=new TextView(this);v.setTextSize(size);v.setGravity(Gravity.CENTER);layout.addView(v);return v;
    }
    private Button button(LinearLayout layout,String label,Runnable onClick){
        Button b=new Button(this);b.setText(label);b.setAllCaps(false);b.setOnClickListener(v->onClick.run());layout.addView(b);return b;
    }
    private void confirm(String label,String action){
        TrainingState s=TrainingService.latest;
        if(s!=null)new AlertDialog.Builder(this).setMessage(label).setNegativeButton("Ακύρωση",null)
            .setPositiveButton("Επιβεβαίωση",(d,b)->send(s,action)).show();
    }
    private void send(TrainingState s,String action){
        TrainingState latest=TrainingService.latest;
        if(s==null||latest==null||!latest.fresh()||s.version!=latest.version||action.isEmpty()||s.version==submitted||fingerprint.isEmpty())return;
        submitted=s.version;
        startForegroundService(TrainingService.action(this,action,s,fingerprint));
        handler.postDelayed(()->{if(submitted==s.version)submitted=-1;},5000);
    }
    private void startMonitor(){
        if(getString(R.string.club_origin).endsWith(".invalid")){error="Χρειάζεται διεύθυνση του συλλόγου.";return;}
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED){
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},52);return;
        }
        if(!getSystemService(NotificationManager.class).areNotificationsEnabled()){
            startActivity(new Intent(android.provider.Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                .putExtra(android.provider.Settings.EXTRA_APP_PACKAGE,getPackageName()));return;
        }
        error="";submitted=-1;
        try{
            byte[] secret=WatchKey.load(this,true,true);
            try{fingerprint=WatchKey.trainingFingerprint(secret);}finally{Arrays.fill(secret,(byte)0);}
            startForegroundService(new Intent(this,TrainingService.class));
        }catch(Exception e){error="Δεν ήταν δυνατή η ασφαλής σύζευξη.";}
    }
    @Override public void onRequestPermissionsResult(int id,String[] permissions,int[] grants){
        super.onRequestPermissionsResult(id,permissions,grants);
        if(id==52 && grants.length>0 && grants[0]==PackageManager.PERMISSION_GRANTED)startMonitor();
    }
    private void show(View view,boolean visible){view.setVisibility(visible?View.VISIBLE:View.GONE);}
    private void render(){
        boolean active=TrainingService.active;
        TrainingState s=active?TrainingService.latest:null;
        if(active && fingerprint.isEmpty()){
            try{byte[] secret=WatchKey.load(this,false,true);
                if(secret!=null)try{fingerprint=WatchKey.trainingFingerprint(secret);}finally{Arrays.fill(secret,(byte)0);}
            }catch(Exception e){error="Δεν ήταν δυνατή η ανάγνωση του κωδικού.";}
        }
        show(pair,!active);show(stop,active);boolean valid=s!=null&&s.fresh();
        show(primary,valid);show(endDrill,valid&&("running".equals(s.status)||"paused".equals(s.status)));
        show(skip,valid&&s.nextTitle!=null&&("running".equals(s.status)||"paused".equals(s.status)));
        show(finish,valid&&!"ready".equals(s.status));
        if(!valid){
            stateText.setText("Χρονόμετρο προπόνησης");clock.setText("");upcoming.setText("");
            detail.setText(!error.isEmpty()?error:!TrainingService.message.isEmpty()?TrainingService.message:
                active?"Αναμονή συγχρονισμού.":"Στην προπόνηση του ημερολογίου άνοιξε «Ρολόι προπονητή».");
            boolean unpaired=active&&!WatchKey.trainingPreferences(this).getBoolean("paired",false);
            code.setText(unpaired?fingerprint.toUpperCase(Locale.ROOT).replaceAll("(.{4})(?!$)","$1 "):"");return;
        }
        code.setText("");clock.setText("break".equals(s.status)?"":s.countdown());detail.setText((s.step+1)+"/"+s.count+" · "+s.title);
        upcoming.setText(s.nextTitle==null?"Τελευταία άσκηση":"Επόμενη: "+s.nextTitle);
        switch(s.status){
            case "ready":stateText.setText("Έτοιμο πλάνο");primary.setText("Έναρξη προπόνησης");break;
            case "break":stateText.setText("Διάλειμμα");primary.setText(s.nextTitle==null?"Ολοκλήρωση":"Έναρξη επόμενης");break;
            case "paused":stateText.setText("Σε παύση");primary.setText("Συνέχεια");break;
            default:stateText.setText("recovery".equals(s.kind)?"Αποκατάσταση":"Άσκηση");primary.setText("Παύση");
        }
        for(Button b:new Button[]{primary,endDrill,skip,finish})b.setEnabled(s.version!=submitted);
    }
    @Override protected void onResume(){super.onResume();handler.post(tick);}
    @Override protected void onPause(){handler.removeCallbacks(tick);super.onPause();}
}
