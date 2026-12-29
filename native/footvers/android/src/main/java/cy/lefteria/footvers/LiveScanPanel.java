package cy.lefteria.footvers;

import android.content.res.AssetManager;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.Rect;
import android.opengl.GLSurfaceView;
import android.os.Process;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;

import static android.os.SystemClock.elapsedRealtimeNanos;
import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.LiveScanAccess.GRID;

/** Camera, local model and an independent 50 m cell on the bundled district. */
final class LiveScanPanel {
    private final CommunityActivity page;
    private final Runnable stop;
    private final FrameLayout preview;
    private final LiveScanModelView model;
    private final District district;
    private final TextView position, progress, tracking;

    LiveScanPanel(CommunityActivity page, LiveScanAccess access, Runnable stop) {
        this.page = page;
        this.stop = stop;
        model = new LiveScanModelView(page, access);
        district = new District(page, access);
        preview = new FrameLayout(page);
        preview.setBackgroundColor(0xff17191c);
        position = page.label("", 14, GOLD);
        position.setGravity(Gravity.CENTER_HORIZONTAL);
        tracking = page.label("Έλεγχος υποστήριξης AR…", 15, WHITE);
        tracking.setGravity(Gravity.CENTER_HORIZONTAL);
        tracking.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        progress = page.label("", 14, WHITE);
        progress.setBackgroundColor(0xd9080808);
        progress.setPadding(page.dp(10), page.dp(6), page.dp(10), page.dp(6));
    }

    void show() {
        page.fields.removeAllViews();
        page.scroll.scrollTo(0, 0);
        page.title.setText("Ζωντανή σάρωση 3D");
        Button finish = page.action("Διακοπή και εκκαθάριση", stop);
        finish.setFilterTouchesWhenObscured(true);
        finish.setTextColor(0xffffb1a2);
        page.fields.addView(finish, -1, -2);
        float height = page.scroll.getHeight() / page.getResources().getDisplayMetrics().density;
        int view = page.dp(Math.min(400, Math.max(184, (int) (height * .43f))));
        page.fields.addView(preview, -1, view);
        preview.addView(progress, new FrameLayout.LayoutParams(-2, -2, Gravity.CENTER));
        page.fields.addView(position, -1, -2);
        LinearLayout models = new LinearLayout(page);
        models.addView(model, new LinearLayout.LayoutParams(0, -1, 1.6f));
        LinearLayout.LayoutParams map = new LinearLayout.LayoutParams(0, -1, 1);
        map.leftMargin = page.dp(6);
        models.addView(district, map);
        page.fields.addView(models, -1, page.dp(Math.max(116, Math.min(193, (int) (height * .22f)))));
        LinearLayout controls = new LinearLayout(page);
        button(controls, "↶", "Περιστροφή 3D αριστερά", () -> model.turn(-1));
        button(controls, "Επαναφορά", "Επαναφορά γωνίας 3D", model::reset);
        button(controls, "↷", "Περιστροφή 3D δεξιά", () -> model.turn(1));
        page.fields.addView(controls, -1, -2);
        page.fields.addView(tracking, -1, -2);
        page.paragraph("Σύρε το μοντέλο για να το δεις από άλλη γωνία. Το κελί δείχνει την περιοχή της κάμερας, χωρίς ακριβή τοποθέτηση του μοντέλου.");
        TextView source = page.label("© OpenStreetMap contributors · ODbL\nwww.openstreetmap.org/copyright", 13, GOLD);
        page.fields.addView(source, -1, -2);
        district.prepare();
    }

    private void button(LinearLayout row, String caption, String description, Runnable command) {
        Button item = page.action(caption, command);
        item.setContentDescription(description);
        row.addView(item, new LinearLayout.LayoutParams(0, -2, caption.length() > 2 ? 2 : 1));
    }

    void awaitLocation() {
        progress.setText("Εντοπισμός στο Τσίρειο…");
        tracking.setText("Η κάμερα ανοίγει αυτόματα με ακριβή θέση στην περιοχή του Τσιρείου.");
    }

    void attach(GLSurfaceView surface) {
        progress.setLayoutParams(new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.START));
        progress.setText("Έναρξη βίντεο…");
        preview.addView(surface, 0, new FrameLayout.LayoutParams(-1, -1));
        tracking.setText("Εκκίνηση κάμερας…");
    }

    private static void set(TextView label, String text) {
        if (!text.contentEquals(label.getText())) label.setText(text);
    }

    void display(LiveScanAccess.Snapshot state) {
        set(position, switch (state.signal()) {
            case WAITING -> "Αναμονή νέου σήματος GPS…";
            case INACCURATE -> "Αναμονή ακρίβειας GPS έως 10 μ.";
            case OUTSIDE -> "Χρειάζεται σήμα μέσα στην περιοχή του Τσιρείου.";
            case READY -> "Κελί χάρτη " + (state.cell() + 1) + "/784  ·  GPS ±" + state.accuracy() + " μ.";
        });
        if (preview.getChildCount() > 1) {
            set(progress, !state.tracking() ? "Αναζήτηση σημείων…" : !state.paired() ? "Αναμονή GPS…"
                    : state.count() + " σημεία" + (state.depth() ? "  ·  Βάθος" : ""));
            set(tracking, !state.paired() || state.count() == 0
                    ? "Στάσου σε ασφαλές σημείο. Κίνησε αργά μόνο τη συσκευή στο πλάι, σε φωτεινή όψη με λεπτομέρειες."
                    : "Ζωντανό μοντέλο στη συσκευή · χωρίς εγγραφή");
        }
        district.display(state.cell());
        model.display(state.model());
    }

    void clear() {
        progress.setText("");
        position.setText("");
        tracking.setText("");
        district.display(-1);
        model.display(null);
    }

    /** The only cached bitmap is the public district, without a position or a scan. */
    private static final class District extends View {
        private static final int STEP = 12, SIDE = GRID * STEP, SPAN = 12;
        private static volatile Bitmap base;
        private final LiveScanAccess access;
        private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG);
        private final Rect src = new Rect(), dst = new Rect();
        private int cell = -1;

        District(CommunityActivity page, LiveScanAccess access) {
            super(page);
            this.access = access;
            setSaveEnabled(false);
            setBackgroundColor(0xff122027);
            setContentDescription("Κελί της κάμερας στον χάρτη του Τσιρείου");
        }

        void prepare() {
            if (base != null) return;
            AssetManager assets = getContext().getAssets();
            new Thread(() -> {
                Process.setThreadPriority(Process.THREAD_PRIORITY_BACKGROUND);
                try { load(assets); postInvalidate(); }
                catch (IOException | RuntimeException | OutOfMemoryError unavailable) { /* Grid remains usable. */ }
            }, "FootVersDistrictInset").start();
        }

        private static synchronized void load(AssetManager assets) throws IOException {
            if (base != null) return;
            ByteBuffer data;
            try (InputStream input = assets.open("limassol.fvw")) { data = LimassolGeometry.read(input); }
            Bitmap image = Bitmap.createBitmap(SIDE, SIDE, Bitmap.Config.ARGB_8888);
            Canvas canvas = new Canvas(image);
            canvas.translate(SIDE * .5f, SIDE * .5f);
            float scale = STEP / (float) LiveScanAccess.CELL;
            canvas.scale(scale, -scale);
            Paint paint = new Paint();
            Path path = new Path();
            int stride = LimassolGeometry.STRIDE;
            for (int i = 0; i < data.limit(); i += 3 * stride) {
                float ax = data.getFloat(i), ay = data.getFloat(i+4);
                float bx = data.getFloat(i+stride), by = data.getFloat(i+stride+4);
                float cx = data.getFloat(i+2*stride), cy = data.getFloat(i+2*stride+4);
                if (Math.abs((bx-ax)*(cy-ay) - (by-ay)*(cx-ax)) < 5) continue;
                paint.setColor(Color.rgb(data.get(i+12) & 255, data.get(i+13) & 255, data.get(i+14) & 255));
                path.rewind();
                path.moveTo(ax, ay);
                path.lineTo(bx, by);
                path.lineTo(cx, cy);
                path.close();
                canvas.drawPath(path, paint);
            }
            base = image;
        }

        void display(int tile) {
            if (tile != cell) { cell = tile; invalidate(); }
        }

        @Override protected void onDraw(Canvas canvas) {
            if (cell < 0 || !access.showing(cell, elapsedRealtimeNanos())) return;
            int column = cell % GRID, row = GRID - 1 - cell / GRID;
            int left = Math.max(0, Math.min(GRID - SPAN, column - SPAN/2));
            int top = Math.max(0, Math.min(GRID - SPAN, row - SPAN/2));
            int side = Math.min(getWidth(), getHeight());
            src.set(left*STEP, top*STEP, (left+SPAN)*STEP, (top+SPAN)*STEP);
            dst.set(0, 0, side, side);
            canvas.translate((getWidth() - side) / 2f, (getHeight() - side) / 2f);
            if (base != null) canvas.drawBitmap(base, src, dst, null);
            float unit = side / (float) SPAN;
            brush.setColor(0x3710151a);
            canvas.drawRect(0, 0, side, side, brush);
            brush.setColor(0x57ffffff);
            for (int i = 1; i < SPAN; i++) {
                canvas.drawLine(0, unit*i, side, unit*i, brush);
                canvas.drawLine(unit*i, 0, unit*i, side, brush);
            }
            float x = (column-left)*unit, y = (row-top)*unit;
            brush.setColor(0xff121211);
            canvas.drawRect(x, y, x + unit, y + unit, brush);
            brush.setColor(GOLD);
            canvas.drawRect(x + unit*.1f, y + unit*.1f, x + unit*.9f, y + unit*.9f, brush);
        }
    }
}
