package cy.lefteria.member;

import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.text.*;
import android.text.style.*;
import android.view.*;
import android.view.inputmethod.EditorInfo;
import android.widget.*;
import java.util.*;
import java.util.function.Consumer;
import cy.lefteria.member.ClubLineup.Edit;
import static cy.lefteria.member.ClubLineup.*;
import static cy.lefteria.member.MemberActivity.*;

/** Match-local draft. Only the final confirmation passes a frozen edit to the authenticated session. */
final class ClubLineupUI {
    private final MemberActivity ui;
    private final ClubLineup data;
    private final String actor,title;
    private final Runnable back;
    private final Consumer<Edit> commit;
    private final Map<String,Pick> chosen=new LinkedHashMap<>();
    private String note,search="";
    private boolean only;
    private TextView origin;
    private static final int PANEL=0xff1a1a1a,LINE=0xff353535;

    static void open(MemberActivity ui,ClubLineup data,String actor,String title,boolean statistics,
                     Runnable back,Consumer<Edit> commit) {
        if (SCHOOL || actor==null || actor.isEmpty() || !data.sheet.role.equals(ui.role)) return;
        var screen=new ClubLineupUI(ui,data,actor,title,back,commit);
        if (statistics) screen.stats();
        else if (data.canSelect()) screen.selection();
        else screen.pitch();
    }

    static void rotationPitch(MemberActivity ui,ClubLineup data,List<String> field) {
        if (SCHOOL || !"coach".equals(ui.role) || !ui.role.equals(data.sheet.role) || !data.academy ||
                !data.sheet.confirmed || field==null || field.isEmpty() ||
                field.size()!=Math.min(data.sheet.format,data.sheet.present.size()) ||
                !data.sheet.present.containsAll(field) || new HashSet<>(field).size()!=field.size())
            throw new SecurityException();
        var pitch=new ClubLineupUI(ui,data,null,"",null,null);
        var players=new ArrayList<Pick>();
        for (String id:field) players.add(new Pick(id,true,null));
        pitch.players(pitch.field(),players,true);
    }

    private ClubLineupUI(MemberActivity ui,ClubLineup data,String actor,String title,Runnable back,Consumer<Edit> commit) {
        this.ui=ui;
        this.data=data;
        this.actor=actor;
        this.title=title+" · "+ClubAgenda.label(data.sheet.owner)+" · "+ClubAgenda.dateLabel(data.sheet.date);
        this.back=back;
        this.commit=commit;
        note=data.rotationNote;
        for (Pick pick:data.squad) chosen.put(pick.id(),pick);
    }
    private void screen(String heading,Runnable exit) {
        ui.section("",MemberNavigation.Route.CALENDAR);
        ui.returnTo(exit);
        origin=ui.label(title,15,MUTED,true);
        ClubDirectory.heading(ui,heading);
    }
    private boolean active(View anchor) {
        return data.sheet.role.equals(ui.role) && anchor.isAttachedToWindow() && anchor.isShown()
                && origin.isAttachedToWindow() && origin.isShown();
    }
    private GradientDrawable box(int color,int radius) {
        var shape=new GradientDrawable();
        shape.setColor(color);
        shape.setCornerRadius(ui.dp(radius));
        return shape;
    }
    private void divider(LinearLayout parent) {
        View line=new View(ui);
        line.setBackgroundColor(LINE);
        parent.addView(line,-1,ui.dp(1));
    }
    private LinearLayout row(LinearLayout parent) {
        LinearLayout row=new LinearLayout(ui);
        row.setGravity(Gravity.CENTER_VERTICAL);
        parent.addView(row,-1,-2);
        return row;
    }
    private LinearLayout content() {
        LinearLayout body=ClubDirectory.column(ui);
        ui.illustration(body);
        return body;
    }
    private void flex(View view) { view.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1)); }
    private boolean narrow() {
        var c=ui.getResources().getConfiguration();
        return c.screenWidthDp<365 || c.fontScale>1.1f;
    }
    private void privateInput(EditText field) {
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.setSaveEnabled(false);
        field.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING|EditorInfo.IME_ACTION_DONE);
        field.setTextColor(PAPER);
        field.setHintTextColor(MUTED);
        field.setTypeface(ui.clubFont("club_body"));
        field.setTextSize(16);
        field.setMinHeight(ui.dp(48));
    }

    // Number and name always come from this match roster. No invented keeper or fixed Academy positions.
    private Drawable shirt(Player player,boolean starter,int size) {
        return shirt(ui,player.number(),starter,size);
    }
    static Drawable shirt(MemberActivity ui,int value,boolean starter,int size) {
        Drawable shirt=new Drawable() {
            final Drawable crest=ui.getDrawable(R.drawable.crest);
            final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
            final Path body=new Path();
            @Override public void draw(Canvas c) {
                Rect b=getBounds();
                c.save();
                c.translate(b.left,b.top);
                c.scale(b.width()/40f,b.height()/40f);
                body.reset();
                body.moveTo(13,5); body.lineTo(4,9); body.lineTo(0,18); body.lineTo(8,21);
                body.lineTo(10,17); body.lineTo(10,35); body.quadTo(20,37,30,35);
                body.lineTo(30,17); body.lineTo(32,21); body.lineTo(40,18); body.lineTo(36,9);
                body.lineTo(27,5); body.quadTo(20,14,13,5); body.close();
                paint.setStyle(Paint.Style.FILL);
                paint.setColor(starter ? 0xffffe829 : 0xffdddddd);
                c.drawPath(body,paint);
                paint.setColor(INK);
                paint.setStyle(Paint.Style.STROKE);
                paint.setStrokeWidth(1.4f);
                c.drawLine(1,16,9,19,paint);
                c.drawLine(31,19,39,16,paint);
                body.reset();
                body.moveTo(11,6); body.quadTo(20,18,29,6);
                c.drawPath(body,paint);
                if (crest!=null) {
                    crest.setBounds(23,11,29,17);
                    crest.draw(c);
                }
                if (value>0) {
                    paint.setStyle(Paint.Style.FILL);
                    paint.setTypeface(ui.clubFont("club_bold"));
                    paint.setTextAlign(Paint.Align.CENTER);
                    String number=Integer.toString(value);
                    paint.setTextSize(15);
                    paint.setTextSize(Math.min(15,15*18/paint.measureText(number)));
                    c.drawText(number,20,25-(paint.ascent()+paint.descent())/2,paint);
                }
                c.restore();
            }
            @Override public void setAlpha(int alpha) {}
            @Override public void setColorFilter(ColorFilter filter) {}
            @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
        };
        shirt.setBounds(0,0,ui.dp(size),ui.dp(size));
        return shirt;
    }

    private void selection() {
        screen("Επιλογή αποστολής",back);
        EditText query=ui.input("Παίκτης ή αριθμός",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        privateInput(query);
        query.setSingleLine(true);
        query.setText(search);
        Switch filter=new Switch(ui);
        filter.setChecked(only);
        filter.setTextSize(17);
        filter.setTextColor(PAPER);
        filter.setTypeface(ui.clubFont("club_bold"));
        filter.setMinHeight(ui.dp(56));
        filter.setSaveEnabled(false);
        filter.setThumbTintList(ColorStateList.valueOf(PAPER));
        filter.setTrackTintList(new ColorStateList(new int[][]{{android.R.attr.state_checked},{}},new int[]{ACCENT,LINE}));
        ui.illustration(filter);
        LinearLayout list=content();
        class Options implements Runnable {
            int limit=30;
            public void run() {
                filter.setText("Μόνο αποστολή · "+chosen.size());
                list.removeAllViews();
                int count=0;
                String[] terms=ClubAnnouncements.folded(search).split("\\s+");
                for (Player player:data.roster.values()) {
                    Pick pick=chosen.get(player.id());
                    if (only && pick==null) continue;
                    String label=ClubAnnouncements.folded(player.label());
                    boolean match=true;
                    for (String term:terms) if (!label.contains(term)) match=false;
                    if (!match) continue;
                    if (++count>limit) {
                        ui.action(list,"Περισσότεροι παίκτες",()->{ limit+=30; run(); },false);
                        return;
                    }
                    boolean locked=data.ambiguous.contains(player.id());
                    LinearLayout line=row(list);
                    Runnable toggle=()->{
                        if (locked) return;
                        if (pick!=null) chosen.remove(player.id());
                        else {
                            if (chosen.size()>=60) { ui.hint("Η αποστολή χωρά έως 60 παίκτες."); return; }
                            boolean starter=chosen.values().stream().filter(Pick::starter).count()<data.capacity();
                            chosen.put(player.id(),new Pick(player.id(),starter,player.position()));
                        }
                        run();
                    };
                    String detail=locked ? "Δεν διακρίνεται από συνώνυμο παίκτη" : pick==null ? "Εκτός αποστολής" : role(pick);
                    Button name=ui.action(line,player.name(),pick==null ? toggle : ()->change(pick,this),false);
                    flex(name);
                    var text=new SpannableString(player.name()+"\n"+detail);
                    text.setSpan(new ForegroundColorSpan(MUTED),player.name().length()+1,text.length(),0);
                    text.setSpan(new RelativeSizeSpan(.85f),player.name().length()+1,text.length(),0);
                    name.setText(text);
                    name.setBackgroundColor(INK);
                    name.setGravity(Gravity.CENTER_VERTICAL|Gravity.START);
                    name.setPadding(0,ui.dp(8),0,ui.dp(8));
                    name.setCompoundDrawablesRelative(shirt(player,pick!=null && pick.starter(),32),null,null,null);
                    name.setCompoundDrawablePadding(ui.dp(10));
                    name.setContentDescription(player.label()+" · "+detail);
                    name.setEnabled(!locked);
                    var box=new CheckBox(ui);
                    box.setSaveEnabled(false);
                    box.setButtonTintList(ColorStateList.valueOf(ACCENT));
                    box.setChecked(pick!=null);
                    box.setEnabled(!locked);
                    box.setContentDescription("Στην αποστολή · "+player.label());
                    box.setOnClickListener(v->{
                        if (active(v)) toggle.run();
                        box.setChecked(chosen.containsKey(player.id()));
                    });
                    line.addView(box,ui.dp(48),ui.dp(52));
                    divider(list);
                }
                if (count==0) ui.label(list,"Δεν βρέθηκαν παίκτες.",16,MUTED,false);
            }
        }
        var options=new Options();
        filter.setOnCheckedChangeListener((v,checked)->{ only=checked; options.limit=30; options.run(); });
        watch(query,()->{ search=query.getText().toString(); options.limit=30; options.run(); });
        options.run();
        ui.primary("Προβολή στο γήπεδο",this::pitch);
    }
    private String role(Pick pick) {
        return (pick.starter() ? "Αρχική ομάδα" : "Αλλαγή")+(pick.position()==null ? "" : " · "+pick.position());
    }
    private void change(Pick pick,Runnable redraw) {
        if (!data.canSelect() || ui.dialogOpen()) return;
        Player player=data.roster.get(pick.id());
        var options=new ArrayList<String>();
        options.add(pick.starter()?"Στις αλλαγές":"Στην αρχική ομάδα");
        options.add("Εκτός αποστολής");
        if (!data.academy) options.add("Θέση στο γήπεδο");
        TextView anchor=origin;
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(player.label())
                .setItems(options.toArray(new String[0]),(dialog,index)->{
                    if (!active(anchor) || !((AlertDialog)dialog).isShowing() || pick!=chosen.get(pick.id())) return;
                    ui.dismissClubDialog();
                    if (index==2) { position(pick,redraw); return; }
                    if (index==0) {
                        if (!pick.starter() && chosen.values().stream().filter(Pick::starter).count()>=11) {
                            ui.hint("Μετάφερε πρώτα έναν βασικό στις αλλαγές.");
                            return;
                        }
                        chosen.put(pick.id(),new Pick(pick.id(),!pick.starter(),pick.position()));
                    } else chosen.remove(pick.id());
                    redraw.run();
                }).setNegativeButton("Ακύρωση",null));
    }
    private void position(Pick pick,Runnable redraw) {
        EditText field=new EditText(ui);
        field.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        privateInput(field);
        field.setHint("Θέση στο γήπεδο");
        field.setText(pick.position());
        field.setBackground(box(PANEL,12));
        field.setPadding(ui.dp(14),ui.dp(12),ui.dp(14),ui.dp(12));
        TextView anchor=origin;
        AlertDialog dialog=ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(data.roster.get(pick.id()).label())
                .setView(field).setPositiveButton("Έτοιμο",null).setNegativeButton("Ακύρωση",null));
        if (dialog!=null) dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(button->{
            if (!dialog.isShowing() || !active(anchor) || pick!=chosen.get(pick.id())) return;
            String raw=field.getText().toString(),value=raw.trim();
            if (value.length()>40 || raw.chars().anyMatch(Character::isISOControl)) {
                field.setError("Γράψε τη θέση σε μία γραμμή, έως 40 χαρακτήρες.");
                return;
            }
            chosen.put(pick.id(),new Pick(pick.id(),pick.starter(),value.isEmpty()?null:value));
            ui.dismissClubDialog();
            redraw.run();
        });
    }

    private LinearLayout field() {
        LinearLayout pitch=new LinearLayout(ui) {
            final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
            @Override protected void onDraw(Canvas canvas) {
                super.onDraw(canvas);
                float w=getWidth(),h=getHeight(),gap=ui.dp(10);
                paint.setStyle(Paint.Style.FILL);
                paint.setColor(0x06000000);
                for (int i=1;i<9;i+=2) canvas.drawRect(0,i*h/9,w,(i+1)*h/9,paint);
                paint.setStyle(Paint.Style.STROKE);
                paint.setColor(0xff68685e);
                paint.setStrokeWidth(ui.dp(1));
                canvas.drawRect(gap,gap,w-gap,h-gap,paint);
                canvas.drawLine(gap,h/2,w-gap,h/2,paint);
                canvas.drawCircle(w/2,h/2,Math.min(w,h)*.14f,paint);
                for (int i=0;i<2;i++) {
                    canvas.save();
                    if (i==1) canvas.rotate(180,w/2,h/2);
                    canvas.drawRect(w*.23f,gap,w*.77f,gap+h*.17f,paint);
                    canvas.drawRect(w*.40f,gap,w*.60f,gap+h*.07f,paint);
                    canvas.restore();
                }
            }
        };
        pitch.setBackground(box(0xff20201c,18));
        pitch.setWillNotDraw(false);
        pitch.setClipToOutline(true);
        pitch.setOrientation(LinearLayout.VERTICAL);
        pitch.setPadding(ui.dp(10),ui.dp(13),ui.dp(10),ui.dp(13));
        ui.illustration(pitch);
        return pitch;
    }
    private void players(LinearLayout parent,List<Pick> picks,boolean starters) {
        int cols=narrow()?2:3;
        int index=0;
        while (index<picks.size()) {
            int left=picks.size()-index;
            int size=starters && left>1 ? Math.min(cols,left-1) : Math.min(cols,left);
            if (starters && picks.size()==5 && left>=4) size=1;
            LinearLayout strip=row(parent);
            for (int j=0;j<size;j++) {
                Pick pick=picks.get(index++);
                Player player=data.roster.get(pick.id());
                String label=player.name()+(pick.position()==null ? "" : "\n"+pick.position());
                Button marker=ui.action(strip,label,()->change(pick,this::pitch),false);
                flex(marker);
                marker.setTextSize(13);
                marker.setBackgroundColor(Color.TRANSPARENT);
                marker.setContentDescription(player.label()+" · "+role(pick));
                marker.setCompoundDrawablesRelative(null,shirt(player,starters,starters?40:32),null,null);
                marker.setPadding(ui.dp(3),ui.dp(7),ui.dp(3),ui.dp(7));
                marker.setMaxLines(pick.position()==null ? 2 : 4);
                marker.setEllipsize(TextUtils.TruncateAt.END);
                marker.setShadowLayer(4,0,1,INK);
                if (!data.canSelect()) { marker.setOnClickListener(null); marker.setClickable(false); }
            }
        }
    }
    private void pitch() {
        boolean edit=data.canSelect();
        screen("Αρχική ομάδα",edit ? this::selection : back);
        if (data.sheet.format>0) ui.accent(data.sheet.format+" × "+data.sheet.format+" · "+data.sheet.duration+" λεπτά");
        var starters=new ArrayList<Pick>();
        var bench=new ArrayList<Pick>();
        for (Pick pick:chosen.values()) (pick.starter()?starters:bench).add(pick);
        if (starters.isEmpty()) ui.text("Δεν έχουν επιλεγεί βασικοί.");
        else players(field(),starters,true);
        ui.title("Αλλαγές · "+bench.size());
        if (!bench.isEmpty()) players(content(),bench,false);
        if (!edit) {
            if (!note.isEmpty()) ui.text("Εναλλαγές · "+note);
            if (data.squad.stream().anyMatch(p->data.ambiguous.contains(p.id())))
                ui.text("Οι αριθμοί δεν διακρίνουν τους παίκτες με ίδιο όνομα. Η αποστολή είναι μόνο για ανάγνωση.");
            return;
        }
        Button change=ui.button("Επιλογή παικτών",this::selection);
        if (data.academy && data.sheet.format>0 && !chosen.isEmpty()) {
            Button fair=ui.button("Δίκαιη κατανομή",()->{
                var ranked=data.balanced(new ArrayList<>(chosen.values()));
                chosen.clear();
                for (Pick pick:ranked) chosen.put(pick.id(),pick);
                pitch();
                ui.hint("Η πρόταση βασίζεται στη σειρά εναλλαγής της ομάδας. Έλεγξέ τη πριν την επιβεβαίωση.");
            });
            ui.group(change,fair);
        }
        if (data.academy) {
            boolean required=data.needsNote(new ArrayList<>(chosen.values()));
            if (required) ui.text("Παίκτες παραμένουν ξανά βασικοί και άλλοι στις αλλαγές. Εξήγησε την επιλογή.");
            EditText field=ui.input(required?"Αιτιολογία εναλλαγών":"Σημείωση εναλλαγών (προαιρετική)",
                    InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS|InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
            privateInput(field);
            field.setText(note);
            watch(field,()->note=field.getText().toString());
        } else ui.text("Πάτησε στη φανέλα για να ορίσεις τη θέση κάθε βασικού.");
        if (!chosen.isEmpty()) ui.primary("✓  Επιβεβαίωση αποστολής",()->save(true));
        if (!chosen.isEmpty() || !data.squad.isEmpty()) ui.button("Αποθήκευση προχείρου",()->save(false));
    }
    private void save(boolean confirm) {
        var picks=new ArrayList<>(chosen.values());
        Edit edit;
        try { edit=data.select(actor,picks,note,confirm); }
        catch (SecurityException invalid) {
            if (!confirm || data.academy && data.needsNote(picks) && note.trim().isEmpty())
                ui.hint("Έλεγξε τη σημείωση εναλλαγών. Χρησιμοποίησε μία γραμμή έως 500 χαρακτήρες.");
            else if (!data.academy) ui.hint("Επίλεξε 11 βασικούς και όρισε τη θέση καθενός.");
            else ui.hint(data.sheet.format==0 ? "Επίλεξε από 1 έως 11 βασικούς." :
                        "Επίλεξε "+Math.min(data.capacity(),Math.max(1,picks.size()))+" βασικούς για αυτή την αποστολή.");
            return;
        }
        StringBuilder details=new StringBuilder();
        if (!confirm && "selected".equals(data.sheet.state)) details.append("Η επιβεβαιωμένη αποστολή θα γίνει πρόχειρο.\n");
        if (picks.isEmpty()) details.append("Το πρόχειρο θα είναι κενό.");
        for (Pick pick:picks) details.append(data.roster.get(pick.id()).label()).append(" · ").append(role(pick)).append('\n');
        if (!edit.note.isEmpty()) details.append("\nΕναλλαγές · ").append(edit.note);
        confirm(edit,confirm?"Επιβεβαίωση αποστολής":"Αποθήκευση προχείρου",details.toString());
    }

    private static final String[] METRICS={"Λεπτά","Γκολ","Ασίστ"};
    private void cell(LinearLayout line,View view) {
        LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(narrow()?0:ui.dp(58),-2,narrow()?1:0);
        params.setMarginStart(ui.dp(3));
        view.setLayoutParams(params);
    }
    private void headings(LinearLayout line) {
        for (String title:METRICS) {
            TextView label=ui.label(line,title,13,MUTED,false);
            label.setGravity(Gravity.CENTER);
            cell(line,label);
        }
    }
    private record Entry(String id,EditText[] fields) {
        Stat read() {
            int[] values=new int[3];
            for (int i=0;i<fields.length;i++) {
                String raw=fields[i].getText().toString();
                if (!raw.matches("[0-9]{1,3}")) {
                    fields[i].setError("Γράψε αριθμό, ακόμη κι αν είναι μηδέν.");
                    fields[i].requestFocus();
                    throw new SecurityException();
                }
                values[i]=Integer.parseInt(raw);
            }
            return new Stat(id,values[0],values[1],values[2]);
        }
    }
    private void stats() {
        boolean coach="coach".equals(data.sheet.role);
        screen(coach?"Στατιστικά αποστολής":"Έλεγχος στατιστικών",back);
        ui.accent(switch (data.sheet.state) {
            case "submitted" -> "Προς έγκριση";
            case "approved" -> "Εγκρίθηκαν";
            case "rejected" -> "Για διόρθωση";
            default -> "Στοιχεία αγώνα";
        });
        if (!data.reviewReason.isEmpty()) ui.text("Αιτιολογία · "+data.reviewReason);
        if (!data.canSubmit() && data.statistics.isEmpty()) {
            ui.text("Δεν έχουν υποβληθεί στατιστικά για την αποστολή.");
            return;
        }
        if (data.squad.stream().anyMatch(p->data.ambiguous.contains(p.id())))
            ui.text("Οι αριθμοί δεν διακρίνουν τους παίκτες με ίδιο όνομα. Τα στοιχεία είναι μόνο για ανάγνωση.");
        LinearLayout table=content();
        if (!narrow()) {
            LinearLayout header=row(table);
            flex(ui.label(header,"Παίκτης",13,MUTED,false));
            headings(header);
            divider(table);
        }
        var previous=new HashMap<String,Stat>();
        for (Stat stat:data.statistics) previous.put(stat.id(),stat);
        var entries=new ArrayList<Entry>();
        for (Pick pick:data.squad) {
            Player player=data.roster.get(pick.id());
            boolean absent=data.maxMinutes(pick.id())==0;
            boolean editable=data.canSubmit() && !absent;
            LinearLayout line=row(table);
            TextView name=ui.label(line,player.name()+(absent?" · Απών":""),16,absent?MUTED:PAPER,true);
            name.setContentDescription(player.label()+" · "+role(pick)+(absent?" · Απών":""));
            name.setMinHeight(ui.dp(48));
            name.setGravity(Gravity.CENTER_VERTICAL);
            name.setCompoundDrawablesRelative(shirt(player,pick.starter(),25),null,null,null);
            name.setCompoundDrawablePadding(ui.dp(6));
            flex(name);
            if (narrow()) {
                headings(row(table));
                line=row(table);
            }
            Stat stat=previous.get(pick.id());
            String[] values=stat==null ? new String[]{absent?"0":"","0","0"} :
                    new String[]{""+stat.minutes(),""+stat.goals(),""+stat.assists()};
            EditText[] fields=new EditText[3];
            for (int i=0;i<3;i++) {
                if (editable) {
                    EditText field=new EditText(ui);
                    field.setInputType(InputType.TYPE_CLASS_NUMBER);
                    privateInput(field);
                    field.setSelectAllOnFocus(true);
                    field.setText(values[i]);
                    field.setHint("–");
                    field.setContentDescription(player.label()+" · "+METRICS[i]);
                    field.setGravity(Gravity.CENTER);
                    field.setPadding(0,0,0,0);
                    field.setBackground(box(PANEL,9));
                    line.addView(field);
                    cell(line,field);
                    fields[i]=field;
                } else {
                    TextView value=ui.label(line,values[i],16,PAPER,true);
                    value.setGravity(Gravity.CENTER);
                    value.setContentDescription(player.label()+" · "+METRICS[i]+" "+values[i]);
                    cell(line,value);
                }
            }
            if (editable) entries.add(new Entry(pick.id(),fields));
            line.setPadding(0,ui.dp(4),0,ui.dp(4));
            divider(table);
        }
        if (data.canSubmit()) {
            ui.text("Έλεγξε τα λεπτά, τα γκολ και τις ασίστ κάθε παίκτη πριν από την υποβολή.");
            ui.primary("Υποβολή για έλεγχο",()->{
                var rows=new ArrayList<Stat>();
                int next=0;
                for (Pick pick:data.squad) {
                    int max=data.maxMinutes(pick.id());
                    if (max==0) { rows.add(new Stat(pick.id(),0,0,0)); continue; }
                    Entry entry=entries.get(next++);
                    Stat stat;
                    try { stat=entry.read(); }
                    catch (SecurityException invalid) { return; }
                    if (stat.minutes()>max || stat.goals()>50 || stat.assists()>50 ||
                            stat.minutes()==0 && stat.goals()+stat.assists()>0) {
                        EditText field=entry.fields[stat.goals()>50?1:stat.assists()>50?2:0];
                        field.setError("Έως "+max+" λεπτά και 50 γκολ ή ασίστ. Χωρίς συμμετοχή γράψε μόνο μηδενικά.");
                        field.requestFocus();
                        return;
                    }
                    rows.add(stat);
                }
                Edit edit=data.submit(actor,rows);
                confirm(edit,"Υποβολή για έλεγχο",summary(edit));
            });
        } else if (data.canReview()) {
            CheckBox checked=new CheckBox(ui);
            checked.setText("Έλεγξα την αποστολή και τα στατιστικά.");
            checked.setMinHeight(ui.dp(52));
            checked.setTextColor(PAPER);
            checked.setTextSize(16);
            checked.setTypeface(ui.clubFont("club_bold"));
            checked.setSaveEnabled(false);
            checked.setButtonTintList(ColorStateList.valueOf(ACCENT));
            ui.illustration(checked);
            Button reject=ui.button("Για διόρθωση",()->returnStats(checked.isChecked()));
            Button approve=ui.primary("✓  Έγκριση",()->{
                Edit edit=data.review(actor,checked.isChecked(),true,"");
                confirm(edit,"Έγκριση στατιστικών",summary(edit)+"\nΗ έγκριση είναι εσωτερική. Δεν γίνεται δημόσια ανάρτηση.");
            });
            ui.group(reject,approve);
            for (Button button:new Button[]{reject,approve}) { button.setEnabled(false); button.setAlpha(.5f); }
            checked.setOnCheckedChangeListener((box,on)->{
                for (Button button:new Button[]{reject,approve}) { button.setEnabled(on); button.setAlpha(on?1:.5f); }
            });
        }
    }
    private String summary(Edit edit) {
        StringBuilder text=new StringBuilder("Λεπτά · Γκολ · Ασίστ\n");
        for (Stat stat:edit.stats) text.append(data.roster.get(stat.id()).label()).append("    ")
                .append(stat.minutes()).append(" · ").append(stat.goals()).append(" · ").append(stat.assists()).append('\n');
        return text.toString();
    }
    private void returnStats(boolean checked) {
        if (!checked) return;
        screen("Επιστροφή για διόρθωση",this::stats);
        EditText field=ui.input("Αιτιολογία",InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS|
                InputType.TYPE_TEXT_FLAG_CAP_SENTENCES|InputType.TYPE_TEXT_FLAG_MULTI_LINE);
        privateInput(field);
        field.setMinHeight(ui.dp(108));
        field.setGravity(Gravity.TOP|Gravity.START);
        ui.primary("Επιστροφή στον προπονητή",()->{
            Edit edit;
            try { edit=data.review(actor,checked,false,field.getText().toString()); }
            catch (SecurityException invalid) {
                field.setError("Γράψε αιτιολογία σε μία γραμμή, έως 500 χαρακτήρες.");
                field.requestFocus();
                return;
            }
            confirm(edit,"Επιστροφή στον προπονητή",summary(edit)+"\nΑιτιολογία\n"+edit.reason);
        });
    }

    private void confirm(Edit edit,String action,String details) {
        if (ui.dialogOpen()) return;
        TextView anchor=origin;
        ui.showClubDialog(new AlertDialog.Builder(ui).setTitle(action).setMessage(title+"\n\n"+details)
                .setNegativeButton("Ακύρωση",null).setPositiveButton("Επιβεβαίωση",(dialog,index)->{
                    if (!ui.dialogOpen() || !((AlertDialog)dialog).isShowing() || !active(anchor)) return;
                    ui.dismissClubDialog();
                    commit.accept(edit);
                }));
    }
}
