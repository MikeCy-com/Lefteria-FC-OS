package cy.lefteria.member;

import android.app.Activity;
import android.content.*;
import android.graphics.Color;
import android.media.*;
import android.net.Uri;
import android.os.*;
import android.system.Os;
import android.system.OsConstants;
import android.view.*;
import android.widget.*;
import java.util.*;
import java.util.concurrent.*;
import static cy.lefteria.member.MemberActivity.*;

/** A private PlayerX window. Media stays behind a temporary local document grant. */
public final class ReadingVideo extends Activity {
    private static final String[] STAGES={"Πριν","Απόφαση","Μετά"};
    private final Handler timer=new Handler(Looper.getMainLooper());
    private final ExecutorService worker=Executors.newSingleThreadExecutor();
    private LinearLayout column;
    private FrameLayout field;
    private SurfaceView image;
    private SeekBar bar;
    private TextView status,cue,clock;
    private Button toggle,speed;
    private final Button[] bookmarks=new Button[3];
    private AudioManager audio;
    private AudioFocusRequest focus;
    private MediaPlayer player;
    private FilmPoints points;
    private String[] prompts;
    private boolean picking,ready,ownsFocus,replay,replayAfterSeek,slow,ended,registered;
    private final Runnable deadline=() -> { if (!ready) fail(); };
    private volatile boolean closed;
    private String initial;
    private int selected;

    static void open(MemberActivity ui,ReadingGuide.Step step) {
        ReadingLesson l=step.lesson();
        ui.startActivity(new Intent(ui,ReadingVideo.class)
                .putExtra("position",step.position()).putExtra("topic",l.topic)
                .putExtra("version",l.version).putExtra("revision",l.revision).putExtra("attempts",l.attempts));
    }

    private int dp(int value) { return Math.round(value*getResources().getDisplayMetrics().density); }
    private TextView label(String value,int size,int tint) {
        TextView text=new TextView(this);
        text.setText(value); text.setTextColor(tint); text.setTextSize(size);
        text.setPadding(0,dp(9),0,dp(9)); column.addView(text,-1,-2); return text;
    }
    private Button action(String title,Runnable run) {
        Button b=new Button(this);
        b.setAllCaps(false); b.setText(title); b.setTextSize(16); b.setMinHeight(dp(50));
        b.setTextColor(PAPER); b.setBackgroundColor(0xff1c1c1c);
        b.setOnClickListener(v -> {
            if (closed || !v.isAttachedToWindow()) return;
            try { run.run(); } catch (RuntimeException error) { fail(); }
        });
        LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
        params.topMargin=dp(8); column.addView(b,params); return b;
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        if (state!=null || !SCHOOL) { finish(); return; }
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        setVolumeControlStream(AudioManager.STREAM_MUSIC);
        ScrollView scroll=new ScrollView(this);
        scroll.setBackgroundColor(Color.BLACK);
        scroll.setOnApplyWindowInsetsListener((v,i) -> {
            v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),
                    i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom()); return i;
        });
        column=new LinearLayout(this);
        column.setOrientation(LinearLayout.VERTICAL);
        scroll.addOnLayoutChangeListener((v,l,t,r,b,a,c,d,e) -> {
            int side=Math.max(dp(18),(r-l-dp(620))/2);
            column.setPadding(side,dp(18),side,dp(30));
        });
        scroll.addView(column); setContentView(scroll);
        action("Επιστροφή στη σχολή",this::finish);
        label("Ανάλυση βίντεο",24,PAPER).setAccessibilityHeading(true);
        status=label("Διάλεξε τοπικό MP4 έως 100 MiB και 3 λεπτά. Χρησιμοποίησε μόνο πλάνο που έχεις άδεια να δεις. Το PlayerX δεν το ανεβάζει ούτε το αποθηκεύει.",16,MUTED);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        Button choose=action("Επιλογή βίντεο από τη συσκευή",this::choose);
        choose.setTextColor(INK); choose.setBackgroundColor(ACCENT);
    }

    private void choose() {
        if (picking) return;
        try {
            initial=new SessionVault(this).restore();
            if (initial==null) { finish(); return; }
            picking=true;
            startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE).setType("video/mp4")
                    .putExtra(Intent.EXTRA_LOCAL_ONLY,true).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION),71);
        } catch (Exception unavailable) { picking=false; fail(); }
    }

    @Override protected void onActivityResult(int request,int result,Intent data) {
        super.onActivityResult(request,result,data);
        if (!picking || request!=71 || closed) return;
        picking=false;
        if (result!=RESULT_OK || data==null || data.getData()==null) { finish(); return; }
        Uri local=data.getData();
        if (!"content".equals(local.getScheme()) || !Arrays.asList("media","com.android.providers.media.documents",
                "com.android.providers.downloads.documents","com.android.externalstorage.documents")
                .contains(local.getAuthority())) { fail(); return; }
        column.removeViewAt(column.getChildCount()-1);
        status.setText("Έλεγχος πρόσβασης και βίντεο…");
        timer.postDelayed(deadline,25000);
        worker.execute(() -> {
            try {
                String token=new SessionVault(this).restore();
                if (closed || token==null || !token.equals(initial)) throw new IllegalStateException();
                ReadingGuide guide=new ReadingGuide(MemberApi.send("GET",ReadingGuide.PATH,null,token));
                Intent source=getIntent();
                ReadingGuide.Step step=guide.current(source.getStringExtra("position"),source.getStringExtra("topic"),
                        source.getLongExtra("revision",0),source.getIntExtra("version",0),source.getIntExtra("attempts",-1));
                if (closed) return;
                // Do not hand a URI, path, provider URL or playlist to the decoder.
                try (ParcelFileDescriptor file=getContentResolver().openFileDescriptor(local,"r")) {
                    if (file==null || !OsConstants.S_ISREG(Os.fstat(file.getFileDescriptor()).st_mode)) throw new IllegalArgumentException();
                    byte[] lead=new byte[12];
                    if (Os.pread(file.getFileDescriptor(),lead,0,lead.length,0)!=lead.length ||
                            !FilmPoints.mp4(file.getStatSize(),lead)) throw new IllegalArgumentException();
                    ParcelFileDescriptor handle=file.dup();
                    timer.post(() -> prepare(handle,step));
                }
            } catch (Exception denied) { timer.post(this::fail); }
        });
    }

    private void prepare(ParcelFileDescriptor file,ReadingGuide.Step step) {
        try (file) {
            if (closed || isFinishing()) return;
            initial=null;
            prompts=new String[]{step.observe(),step.videoPrompt()+" "+step.question(),step.challenge()};
            audio=getSystemService(AudioManager.class);
            focus=new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT)
                    .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
                            .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build())
                    .setOnAudioFocusChangeListener(change -> { if (change<0 && ownsFocus) pause(); }).build();
            player=new MediaPlayer();
            player.setAudioAttributes(focus.getAudioAttributes());
            player.setDataSource(file.getFileDescriptor());
            player.setOnErrorListener((mp,what,extra) -> { timer.post(this::fail); return true; });
            player.setOnCompletionListener(mp -> { if (ready) { ended=true; pause(); } });
            player.setOnSeekCompleteListener(mp -> {
                if (!ready || !replayAfterSeek) return;
                replayAfterSeek=false;
                try { play(true); } catch (RuntimeException unavailable) { fail(); }
            });
            player.setOnPreparedListener(mp -> {
                if (closed) return;
                try {
                    if (mp.getVideoWidth()<=0 || mp.getVideoHeight()<=0) throw new IllegalArgumentException();
                    points=new FilmPoints(mp.getDuration());
                    buildControls(step.lesson().title);
                } catch (RuntimeException invalid) { timer.post(this::fail); }
            });
            player.prepareAsync();
        } catch (Exception invalid) { fail(); }
    }

    private final BroadcastReceiver unplugged=new BroadcastReceiver() {
        @Override public void onReceive(Context context,Intent intent) { if (ready) pause(); }
    };
    private void buildControls(String title) {
        status.setText(title);
        field=new FrameLayout(this);
        column.addView(field,-1,dp(228));
        image=new SurfaceView(this);
        image.setSecure(true);
        image.getHolder().addCallback(new SurfaceHolder.Callback() {
            public void surfaceCreated(SurfaceHolder holder) {
                if (ready) { player.setDisplay(holder); jump(points.at(0)); }
            }
            public void surfaceChanged(SurfaceHolder holder,int format,int width,int height) {}
            public void surfaceDestroyed(SurfaceHolder holder) {
                if (ready) { pause(); player.setDisplay(null); }
            }
        });
        field.addView(image,new FrameLayout.LayoutParams(-1,-1,Gravity.CENTER));
        float aspect=player.getVideoWidth()/(float)player.getVideoHeight();
        field.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob) -> {
            int w=Math.min(r-l,Math.round((b-t)*aspect));
            if (w>0) image.setLayoutParams(new FrameLayout.LayoutParams(w,Math.round(w/aspect),Gravity.CENTER));
        });
        clock=label("",15,MUTED);
        bar=new SeekBar(this); bar.setMax(points.duration); bar.setSaveEnabled(false);
        bar.setContentDescription("Χρόνος βίντεο"); column.addView(bar,-1,dp(48));
        bar.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onStartTrackingTouch(SeekBar s) { pause(); }
            public void onProgressChanged(SeekBar s,int progress,boolean user) { if (user) jump(progress); }
            public void onStopTrackingTouch(SeekBar s) {}
        });
        toggle=action("Αναπαραγωγή",() -> { if (player.isPlaying()) pause(); else play(false); });
        toggle.setTextColor(INK); toggle.setBackgroundColor(ACCENT);
        cue=label("",17,PAPER); cue.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        action("Επανάληψη μέχρι την απόφαση",() -> {
            selected=0; describe(); jump(points.at(0)); replayAfterSeek=true;
        });
        action("Πίσω 0,25 δευτ.",() -> jump(bar.getProgress()-250));
        action("Μπροστά 0,25 δευτ.",() -> jump(bar.getProgress()+250));
        speed=action("Ταχύτητα 1× · Αργή κίνηση",() -> {
            pause(); slow=!slow; speed.setText(slow?"Ταχύτητα 0,5× · Κανονική κίνηση":"Ταχύτητα 1× · Αργή κίνηση");
        });
        label("Διάλεξε σημείο, μετακίνησε τον δείκτη και όρισε τον χρόνο του. Τα σημεία ισχύουν μόνο όσο βλέπεις το βίντεο.",16,MUTED);
        for (int i=0;i<3;i++) {
            int slot=i;
            bookmarks[i]=action("",() -> { selected=slot; jump(points.at(slot)); describe(); });
        }
        action("Όρισε το επιλεγμένο σημείο εδώ",() -> {
            pause();
            if (points.mark(selected,bar.getProgress())) describe();
            else cue.setText("Διατήρησε τη σειρά Πριν, Απόφαση, Μετά.");
        });
        action("Κλείσιμο βίντεο",this::finish);
        IntentFilter filter=new IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY);
        if (Build.VERSION.SDK_INT>=33) registerReceiver(unplugged,filter,Context.RECEIVER_NOT_EXPORTED);
        else registerReceiver(unplugged,filter);
        registered=true;
        ready=true;
        timer.removeCallbacks(deadline);
        describe();
    }

    private String time(int ms) {
        return String.format(Locale.ROOT,"%d:%02d.%02d",ms/60000,(ms/1000)%60,(ms%1000)/10);
    }
    private void describe() {
        for (int i=0;i<3;i++) bookmarks[i].setText((selected==i?"✓ ":"")+STAGES[i]+" · "+time(points.at(i)));
        cue.setText(STAGES[selected]+" · "+prompts[selected]);
    }
    private void move(int ms) {
        bar.setProgress(ms); clock.setText(time(ms)+" / "+time(points.duration));
    }
    private void jump(int ms) {
        if (!ready) return;
        pause(); ended=false;
        ms=Math.max(0,Math.min(ms,points.duration));
        player.seekTo(ms,MediaPlayer.SEEK_CLOSEST);
        move(ms);
    }
    private void play(boolean stopAtDecision) {
        if (!ready) return;
        if (ended || bar.getProgress()>=points.duration) jump(0);
        if (!ownsFocus) ownsFocus=audio.requestAudioFocus(focus)==AudioManager.AUDIOFOCUS_REQUEST_GRANTED;
        if (!ownsFocus) { status.setText("Ο ήχος δεν είναι διαθέσιμος. Δοκίμασε ξανά."); return; }
        replay=stopAtDecision;
        player.start(); player.setPlaybackParams(player.getPlaybackParams().setSpeed(slow?.5f:1f));
        toggle.setText("Παύση"); timer.postDelayed(tick,80);
    }
    private final Runnable tick=new Runnable() {
        public void run() {
            if (!ready) return;
            try {
                int ms=player.getCurrentPosition();
                if (replay && ms>=points.at(1)) { selected=1; jump(points.at(1)); describe(); }
                else { move(ms); timer.postDelayed(this,80); }
            } catch (RuntimeException unavailable) { fail(); }
        }
    };
    private void pause() {
        timer.removeCallbacks(tick);
        replayAfterSeek=false;
        try { if (ready && player.isPlaying()) player.pause(); }
        catch (IllegalStateException unavailable) { timer.post(this::fail); }
        if (ownsFocus) { ownsFocus=false; audio.abandonAudioFocusRequest(focus); }
        if (toggle!=null) toggle.setText("Αναπαραγωγή");
        replay=false;
    }

    private void fail() {
        if (closed || isFinishing()) return;
        release();
        column.removeAllViews();
        label("Το βίντεο ή η φάση δεν είναι διαθέσιμα. Έλεγξε την πρόσβασή σου και επίλεξε τοπικό MP4 έως 100 MiB και 3 λεπτά.",17,PAPER);
        Button exit=new Button(this); exit.setText("Επιστροφή στη σχολή"); exit.setMinHeight(dp(52));
        exit.setOnClickListener(v -> finish()); column.addView(exit,-1,-2);
    }
    private void release() {
        closed=true; ready=false; initial=null; prompts=null; points=null;
        timer.removeCallbacks(deadline);
        pause();
        if (registered) { unregisterReceiver(unplugged); registered=false; }
        if (player!=null) { player.release(); player=null; }
        worker.shutdownNow();
    }
    @Override protected void onPause() {
        if (!picking) { release(); finish(); }
        super.onPause();
    }
    @Override protected void onDestroy() { release(); super.onDestroy(); }
}
