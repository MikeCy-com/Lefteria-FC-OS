package cy.lefteria.member;

import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.*;
import android.text.TextUtils;
import android.view.*;
import android.widget.*;
import java.util.EnumMap;
import java.util.function.Consumer;
import cy.lefteria.member.MemberNavigation.Quick;
import static cy.lefteria.member.MemberActivity.*;
import cy.lefteria.member.MemberNavigation.Route;

/** Native header and tabs sit outside the scrolling content and inside the system insets. */
final class MemberChrome {
    private static final int PANEL=0xff171717, LINE=0xff2a2a2a;
    private final MemberActivity host;
    private final LinearLayout header, dock;
    final LinearLayout root;
    private ImageButton alerts;
    private TextView unread;
    MemberChrome(MemberActivity host, ScrollView body) {
        this.host=host;
        root=column();
        root.setBackgroundColor(INK);
        header=column();
        dock=column();
        root.addView(header,-1,-2);
        root.addView(body,new LinearLayout.LayoutParams(-1,0,1));
        root.addView(dock,-1,-2);
    }
    private int dp(int n) { return Math.round(n*host.getResources().getDisplayMetrics().density); }
    private LinearLayout column() {
        LinearLayout group=new LinearLayout(host);
        group.setOrientation(LinearLayout.VERTICAL);
        return group;
    }
    private LinearLayout row() {
        LinearLayout group=new LinearLayout(host);
        group.setGravity(Gravity.CENTER_VERTICAL);
        return group;
    }
    private Drawable glyph(int id,int color) {
        Drawable icon=host.getDrawable(id).mutate();
        icon.setTint(color);
        return icon;
    }
    private int icon(Route route) {
        return switch (route) {
            case HOME -> R.drawable.member_home;
            case TODAY -> R.drawable.member_today;
            case CALENDAR -> R.drawable.member_calendar;
            case NEWS -> R.drawable.member_news;
            case ALERTS, UPDATES -> R.drawable.member_alerts;
            case FINANCE -> R.drawable.member_finance;
            case REPORT -> R.drawable.member_report;
            case PARENTS, LESSON -> R.drawable.member_book;
            case PLAYER_X -> R.drawable.member_playerx;
            case JOURNEY -> R.drawable.member_journey;
            case PRACTICE -> R.drawable.member_practice;
            case CLASSES -> R.drawable.member_classes;
            case ACCOUNT -> R.drawable.member_account;
        };
    }
    private GradientDrawable shape(int fill,int radius) {
        GradientDrawable surface=new GradientDrawable();
        surface.setCornerRadius(dp(radius));
        surface.setColor(fill);
        return surface;
    }
    private Drawable pressed(Drawable base) {
        return new RippleDrawable(ColorStateList.valueOf(0x33ffffff),base,null);
    }
    private Drawable background(int color,int radius) { return pressed(shape(color,radius)); }
    void style(Button button,boolean primary) {
        button.setBackground(background(primary ? ACCENT : PANEL,14));
        button.setTypeface(Typeface.DEFAULT_BOLD);
    }
    void dayStyle(Button button,boolean selected,boolean today) {
        if (selected || !today) { style(button,selected); return; }
        GradientDrawable surface=shape(PANEL,14);
        surface.setStroke(dp(1),ACCENT);
        button.setBackground(pressed(surface));
        button.setTypeface(Typeface.DEFAULT_BOLD);
    }
    void style(EditText field) {
        GradientDrawable box=shape(PANEL,12);
        box.setStroke(dp(1),LINE);
        field.setBackground(box);
        field.setPadding(dp(14),dp(10),dp(14),dp(10));
        field.setTextColor(PAPER);
        field.setHintTextColor(MUTED);
        field.setMinHeight(dp(52));
    }
    private TextView text(String value,int size,int tint,boolean bold) {
        TextView label=new TextView(host);
        label.setText(value);
        label.setTextSize(size);
        label.setTextColor(tint);
        if (bold) label.setTypeface(Typeface.DEFAULT_BOLD);
        return label;
    }
    private ImageButton tool(int id,String label,Runnable action) {
        ImageButton button=new ImageButton(host);
        button.setImageDrawable(glyph(id,PAPER));
        button.setContentDescription(label);
        button.setTooltipText(label);
        button.setBackground(background(INK,22));
        button.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) action.run(); });
        return button;
    }
    private void line(LinearLayout parent) {
        View divider=new View(host);
        divider.setBackgroundColor(LINE);
        parent.addView(divider,-1,dp(1));
    }
    void badge(int count) {
        if (unread==null || alerts==null || count<1) return;
        unread.setText(count>99 ? "99+" : String.valueOf(count));
        unread.setVisibility(View.VISIBLE);
        alerts.setContentDescription("Ειδοποιήσεις · "+count+" αδιάβαστες");
    }
    private View bell(Route route,Consumer<Route> go) {
        FrameLayout box=new FrameLayout(host);
        alerts=tool(R.drawable.member_alerts,route.title,()->go.accept(route));
        box.addView(alerts,-1,-1);
        unread=text("",11,INK,true);
        unread.setBackground(shape(ACCENT,12));
        unread.setGravity(Gravity.CENTER);
        unread.setMinWidth(dp(18));
        unread.setMinHeight(dp(18));
        unread.setPadding(dp(4),0,dp(4),0);
        unread.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        unread.setVisibility(View.GONE);
        box.addView(unread,new FrameLayout.LayoutParams(-2,-2,Gravity.TOP|Gravity.END));
        return box;
    }
    void keyboard(boolean visible) { dock.setVisibility(visible ? View.GONE : View.VISIBLE); }
    void clear() {
        alerts=null;
        unread=null;
        header.removeAllViews();
        dock.removeAllViews();
    }
    void show(String caption,MemberNavigation nav,Route current,Runnable menu,Runnable back,Consumer<Route> go) {
        clear();
        boolean home=current==Route.HOME;
        LinearLayout bar=row();
        bar.setPadding(dp(6),dp(6),dp(6),dp(6));
        bar.setMinimumHeight(dp(64));
        bar.addView(home ? tool(R.drawable.member_menu,"Μενού εφαρμογής",menu) :
                tool(R.drawable.member_back,"Πίσω",back),dp(48),dp(48));
        ImageView mark=new ImageView(host);
        mark.setImageResource(SCHOOL ? R.drawable.member_header : R.drawable.crest);
        mark.setScaleType(ImageView.ScaleType.FIT_CENTER);
        mark.setContentDescription(SCHOOL ? "PlayerX" : null);
        bar.addView(mark,dp(SCHOOL ? 82 : 38),dp(48));
        LinearLayout brand=column();
        brand.setPadding(dp(8),0,dp(4),0);
        TextView title=text(SCHOOL ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS",16,PAPER,true);
        title.setSingleLine();
        title.setEllipsize(TextUtils.TruncateAt.END);
        brand.addView(title);
        TextView detail=text(caption,13,ACCENT,true);
        detail.setSingleLine();
        detail.setEllipsize(TextUtils.TruncateAt.END);
        brand.addView(detail);
        bar.addView(brand,new LinearLayout.LayoutParams(0,-2,1));
        Route bell=SCHOOL ? Route.UPDATES : Route.ALERTS;
        if (current!=null && nav.menu.contains(bell) && current!=bell) {
            bar.addView(bell(bell,go),dp(48),dp(48));
        }
        if (current!=null && !home)
            bar.addView(tool(R.drawable.member_menu,"Μενού εφαρμογής",menu),dp(48),dp(48));
        header.addView(bar,-1,-2);
        line(header);
        if (current==null) return;
        line(dock);
        // Preserve the text at large font sizes and on small windows. Overflow scrolls horizontally.
        HorizontalScrollView rail=new HorizontalScrollView(host);
        rail.setFillViewport(true);
        rail.setHorizontalScrollBarEnabled(false);
        LinearLayout tabs=row();
        tabs.setPadding(dp(4),dp(4),dp(4),dp(4));
        for (Route route:nav.tabs) {
            boolean active=route==current || current==Route.TODAY && route==Route.CALENDAR && !nav.tabs.contains(current);
            int color=active ? ACCENT : MUTED;
            Button tab=new Button(host);
            tab.setAllCaps(false);
            tab.setText(route.label);
            tab.setTextColor(color);
            tab.setTextSize(12);
            tab.setGravity(Gravity.CENTER);
            tab.setSingleLine(true);
            tab.setMinWidth(dp(48));
            tab.setMinimumWidth(dp(48));
            tab.setTooltipText(route.title);
            tab.setEllipsize(TextUtils.TruncateAt.END);
            tab.setTypeface(active ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
            tab.setCompoundDrawablesRelativeWithIntrinsicBounds(null,glyph(icon(route),color),null,null);
            tab.setCompoundDrawablePadding(dp(4));
            tab.setSelected(active);
            tab.setContentDescription(route.title);
            tab.setBackground(background(active ? (SCHOOL ? 0xff10270e : 0xff2b2110) : INK,14));
            tab.setPadding(dp(5),dp(7),dp(5),dp(7));
            tab.setMinHeight(dp(58));
            tab.setOnClickListener(v -> { if (v.isAttachedToWindow()) go.accept(route); });
            tabs.addView(tab,new LinearLayout.LayoutParams(-2,-2,1));
            if (active) rail.post(()->rail.scrollTo(tab.getLeft()+(tab.getWidth()-rail.getWidth())/2,0));
        }
        rail.addView(tabs,-2,-2);
        dock.addView(rail,-1,-2);
    }
    /** A quick action and the matching menu entry dispatch to the same route. */
    Button shortcut(Route route,String label,Runnable action) {
        Button item=new Button(host);
        item.setAllCaps(false);
        item.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
        item.setText(label);
        item.setTextSize(16);
        item.setTextColor(PAPER);
        item.setMinHeight(dp(58));
        style(item,false);
        item.setPadding(dp(16),dp(12),dp(14),dp(12));
        item.setCompoundDrawablesRelativeWithIntrinsicBounds(glyph(icon(route),ACCENT),null,
                glyph(R.drawable.member_arrow,MUTED),null);
        item.setCompoundDrawablePadding(dp(14));
        item.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) action.run(); });
        return item;
    }
    private TextView directoryHeading(LinearLayout rows,String title) {
        TextView heading=text(title,15,ACCENT,true);
        heading.setPadding(dp(4),dp(16),dp(4),dp(2));
        heading.setAccessibilityHeading(true);
        rows.addView(heading,-1,-2);
        return heading;
    }

    // Same left-to-right orientation on all four position tiles.
    private Drawable taskIcon(Quick task) {
        if (task.target==null) return glyph(switch (task) {
            case RECEIPTS -> R.drawable.member_news;
            case PENDING -> R.drawable.member_today;
            default -> icon(task.route);
        },ACCENT);
        float x=switch (task) {
            case GOALKEEPER -> 9;
            case DEFENDER -> 21;
            case MIDFIELDER -> 36;
            case FORWARD -> 55;
            default -> throw new IllegalArgumentException();
        };
        Bitmap bitmap=Bitmap.createBitmap(dp(72),dp(40),Bitmap.Config.ARGB_8888);
        Canvas pitch=new Canvas(bitmap);
        pitch.scale(bitmap.getWidth()/72f,bitmap.getHeight()/40f);
        Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(1);
        paint.setColor(0x99ffffff);
        pitch.drawRoundRect(1,1,71,39,4,4,paint);
        pitch.drawLine(36,1,36,39,paint);
        pitch.drawCircle(36,20,7,paint);
        pitch.drawRect(1,10,12,30,paint);
        pitch.drawRect(60,10,71,30,paint);
        paint.setStyle(Paint.Style.FILL);
        paint.setColor(INK);
        pitch.drawCircle(x,20,6,paint);
        paint.setColor(ACCENT);
        pitch.drawCircle(x,20,4.5f,paint);
        return new BitmapDrawable(host.getResources(),bitmap);
    }

    private Button taskButton(Quick task,Consumer<Quick> launch) {
        Button b=new Button(host);
        b.setAllCaps(false);
        b.setText(task.title);
        b.setTextSize(16);
        b.setTextColor(PAPER);
        b.setTypeface(Typeface.DEFAULT_BOLD);
        b.setMinHeight(dp(task.target==null ? 68 : 84));
        b.setGravity(Gravity.CENTER);
        GradientDrawable tile=shape(SCHOOL ? 0xff10270e : 0xff2b2110,14);
        tile.setStroke(dp(1),Color.argb(80,Color.red(ACCENT),Color.green(ACCENT),Color.blue(ACCENT)));
        b.setBackground(pressed(tile));
        b.setCompoundDrawablesRelativeWithIntrinsicBounds(null,taskIcon(task),null,null);
        b.setCompoundDrawablePadding(dp(5));
        b.setContentDescription(task.title+" · "+task.route.title);
        b.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) launch.accept(task); });
        return b;
    }

    LinearLayout directory(MemberNavigation nav,Route current,Runnable close,Consumer<Route> choose,
                           Consumer<Quick> launch) {
        LinearLayout content=column();
        content.setBackgroundColor(INK);
        content.setPadding(dp(16),dp(12),dp(16),dp(12));
        LinearLayout top=row();
        TextView caption=text(SCHOOL ? "Η σχολή μου" : "Μενού συλλόγου",21,PAPER,true);
        caption.setAccessibilityHeading(true);
        top.addView(caption,new LinearLayout.LayoutParams(0,-2,1));
        top.addView(tool(R.drawable.member_close,"Κλείσιμο μενού",close),dp(48),dp(48));
        content.addView(top,-1,-2);
        LinearLayout lookup=row();
        EditText search=new EditText(host);
        style(search);
        search.setHint("Αναζήτηση στο μενού");
        search.setSingleLine();
        search.setInputType(android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        search.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(80)});
        search.setSaveEnabled(false);
        search.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        search.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING |
                android.view.inputmethod.EditorInfo.IME_FLAG_NO_EXTRACT_UI |
                android.view.inputmethod.EditorInfo.IME_ACTION_DONE);
        lookup.addView(search,new LinearLayout.LayoutParams(0,-2,1));
        ImageButton clear=tool(R.drawable.member_close,"Καθαρισμός αναζήτησης",()->search.setText(""));
        lookup.addView(clear,dp(48),dp(48));
        content.addView(lookup,-1,-2);
        TextView results=text("",15,MUTED,false);
        results.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        results.setPadding(dp(4),dp(10),dp(4),0);
        content.addView(results,-1,-2);
        LinearLayout rows=column();
        ScrollView list=new ScrollView(host);
        list.addView(rows);
        content.addView(list,new LinearLayout.LayoutParams(-1,-2,1));
        // Keep buttons, graphics and accessibility focus stable while typing.
        TextView quickTitle=directoryHeading(rows,SCHOOL ? "Εξάσκηση ανά θέση" : "Γρήγορη πρόσβαση");
        LinearLayout grid=column();
        rows.addView(grid,-1,-2);
        EnumMap<Quick,Button> tasks=new EnumMap<>(Quick.class);
        for (Quick task:nav.shortcuts) tasks.put(task,taskButton(task,launch));
        for (int i=0;i<nav.shortcuts.size();i+=2) {
            Button first=tasks.get(nav.shortcuts.get(i));
            if (i+1<nav.shortcuts.size()) host.group(grid,first,tasks.get(nav.shortcuts.get(i+1)));
            else host.group(grid,first);
        }
        TextView sections=directoryHeading(rows,"Ενότητες");
        EnumMap<Route,Button> routes=new EnumMap<>(Route.class);
        for (Route destination:nav.menu) {
            Button item=shortcut(destination,destination.title,()->choose.accept(destination));
            item.setSelected(current==destination);
            if (item.isSelected()) item.setTextColor(ACCENT);
            LinearLayout.LayoutParams params=new LinearLayout.LayoutParams(-1,-2);
            params.topMargin=dp(6);
            rows.addView(item,params);
            routes.put(destination,item);
        }
        Runnable refresh=()->{
            String query=search.getText().toString();
            clear.setVisibility(query.isEmpty() ? View.GONE : View.VISIBLE);
            int count=0;
            for (Quick task:nav.shortcuts) {
                boolean match=task.matches(query);
                tasks.get(task).setVisibility(match ? View.VISIBLE : View.GONE);
                if (match) count++;
            }
            quickTitle.setVisibility(count>0 ? View.VISIBLE : View.GONE);
            for (int i=0;i<grid.getChildCount();i++) {
                ViewGroup pair=(ViewGroup)grid.getChildAt(i);
                boolean show=false;
                for (int j=0;j<pair.getChildCount();j++) show|=pair.getChildAt(j).getVisibility()==View.VISIBLE;
                pair.setVisibility(show ? View.VISIBLE : View.GONE);
            }
            int quickCount=count;
            for (Route route:nav.menu) {
                boolean match=route.matches(query);
                routes.get(route).setVisibility(match ? View.VISIBLE : View.GONE);
                if (match) count++;
            }
            sections.setVisibility(count>quickCount ? View.VISIBLE : View.GONE);
            results.setText(count==0 ? "Δεν βρέθηκε επιλογή. Δοκίμασε άλλη λέξη." : "Αποτελέσματα · "+count);
            results.setVisibility(query.trim().isEmpty() ? View.GONE : View.VISIBLE);
            list.scrollTo(0,0);
        };
        MemberActivity.watch(search,refresh);
        refresh.run();
        return content;
    }
    LinearLayout card(LinearLayout parent) {
        LinearLayout card=column();
        GradientDrawable surface=shape(0xff101010,18);
        surface.setStroke(dp(1),LINE);
        card.setBackground(surface);
        card.setPadding(dp(14),dp(10),dp(14),dp(14));
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
        p.topMargin=dp(14);
        parent.addView(card,p);
        return card;
    }

    void month(LinearLayout parent,String label,Runnable previous,Runnable next) {
        LinearLayout bar=row();
        bar.addView(tool(R.drawable.member_back,"Προηγούμενος μήνας",previous),dp(48),dp(48));
        TextView heading=text(label,18,ACCENT,true);
        heading.setGravity(Gravity.CENTER);
        heading.setAccessibilityHeading(true);
        bar.addView(heading,new LinearLayout.LayoutParams(0,-2,1));
        ImageButton forward=tool(R.drawable.member_back,"Επόμενος μήνας",next);
        forward.setRotation(180);
        bar.addView(forward,dp(48),dp(48));
        parent.addView(bar,-1,-2);
    }

    /** The pitch lines are decorative. The summary and its action remain native controls. */
    LinearLayout feature(LinearLayout parent,String overline,String title) {
        LinearLayout panel=new LinearLayout(host) {
            final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
            @Override protected void onDraw(Canvas canvas) {
                super.onDraw(canvas);
                paint.setColor(ACCENT);
                paint.setAlpha(32);
                paint.setStyle(Paint.Style.STROKE);
                paint.setStrokeWidth(dp(2));
                int x=getWidth()-dp(20), y=dp(24);
                canvas.save();
                canvas.rotate(-20,x,y);
                canvas.drawRect(x-dp(72),y-dp(105),x+dp(72),y+dp(105),paint);
                canvas.drawLine(x-dp(72),y,x+dp(72),y,paint);
                canvas.drawCircle(x,y,dp(21),paint);
                canvas.drawRect(x-dp(42),y+dp(70),x+dp(42),y+dp(105),paint);
                canvas.restore();
            }
        };
        GradientDrawable surface=new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                SCHOOL ? new int[]{0xff17331b,0xff0e1711} : new int[]{0xff302815,0xff171612});
        surface.setCornerRadius(dp(22));
        surface.setStroke(dp(1),SCHOOL ? 0xff28542b : 0xff594523);
        panel.setBackground(surface);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setClipToOutline(true);
        panel.setWillNotDraw(false);
        panel.setPadding(dp(18),dp(20),dp(18),dp(18));
        TextView kicker=text(overline,14,ACCENT,true);
        panel.addView(kicker);
        TextView heading=text(title,23,PAPER,true);
        heading.setPadding(0,dp(8),0,dp(6));
        heading.setAccessibilityHeading(true);
        panel.addView(heading);
        parent.addView(panel,-1,-2);
        return panel;
    }
}
