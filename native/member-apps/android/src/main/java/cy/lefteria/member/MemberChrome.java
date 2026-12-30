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
    private TabBar tabBar;
    private TabLayout previousLayout;
    private int previousOffset;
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
            case JOURNEY -> R.drawable.member_book;
            case PROGRESS -> R.drawable.member_report;
            case AWARDS -> R.drawable.member_awards;
            case PRACTICE -> R.drawable.member_practice;
            case CLASSES -> R.drawable.member_classes;
            case ACCOUNT -> R.drawable.member_account;
            case CHILDREN, PLAYERS -> R.drawable.member_players;
            case TEAM, KIT -> R.drawable.member_shirt;
            case MESSAGES -> R.drawable.member_messages;
            case OVERSIGHT, POLLS -> R.drawable.member_overview;
            case MENU -> R.drawable.member_grid;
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
        button.setTypeface(host.clubFont("club_bold"));
    }
    void dayStyle(Button button,boolean selected,boolean today) {
        if (selected || !today) { style(button,selected); return; }
        GradientDrawable surface=shape(PANEL,14);
        surface.setStroke(dp(1),ACCENT);
        button.setBackground(pressed(surface));
        button.setTypeface(host.clubFont("club_bold"));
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
        if (bold || !SCHOOL) label.setTypeface(host.clubFont(bold ? "club_bold" : "club_body"));
        return label;
    }
    private static int labelWidth(String label,TextView view) {
        return (int)Math.ceil(android.text.Layout.getDesiredWidth(label,view.getPaint()));
    }
    private ImageButton tool(int id,String label,Runnable action) {
        ImageButton button=new ImageButton(host);
        button.setImageDrawable(glyph(id,PAPER));
        button.setContentDescription(label);
        button.setTooltipText(label);
        button.setBackground(background(INK,22));
        if (action!=null) button.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) action.run(); });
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
        if (tabBar!=null) {
            previousLayout=tabBar.placed;
            previousOffset=tabBar.getScrollX();
            tabBar=null;
        }
        dock.removeAllViews();
    }
    void show(String caption,MemberNavigation nav,Route current,Runnable menu,Runnable back,Consumer<Route> go) {
        clear();
        boolean home=current==Route.HOME;
        boolean club=current!=null && nav.tabs.contains(Route.MENU);
        LinearLayout bar=row();
        bar.setPadding(dp(club && home ? 20 : 6),dp(6),dp(club ? 14 : 6),dp(6));
        bar.setBaselineAligned(false);
        bar.setMinimumHeight(dp(64));
        if (!club || !home) bar.addView(home ? tool(R.drawable.member_menu,"Μενού εφαρμογής",menu) :
                tool(R.drawable.member_back,"Πίσω",back),dp(48),dp(48));
        ImageView mark=new ImageView(host);
        mark.setImageResource(SCHOOL ? R.drawable.member_header : R.drawable.crest);
        mark.setScaleType(ImageView.ScaleType.FIT_CENTER);
        mark.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        bar.addView(mark,dp(SCHOOL ? 82 : 38),dp(48));
        String name=SCHOOL ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS";
        mark.setContentDescription(name+" · "+caption);
        TextView title=text(name,club ? 20 : 16,PAPER,true);
        if (club) {
            title.setTypeface(host.clubFont("club_display"));
            android.text.SpannableString logo=new android.text.SpannableString(name);
            logo.setSpan(new android.text.style.ForegroundColorSpan(ACCENT),name.length()-2,name.length(),0);
            title.setText(logo);
        }
        title.setSingleLine();
        TextView detail=text(caption,13,club ? MUTED : ACCENT,!club);
        detail.setMaxLines(2);
        detail.setEllipsize(TextUtils.TruncateAt.END);
        TextView below=text(caption,13,ACCENT,true);
        below.setPadding(dp(8),0,dp(8),dp(6));
        below.setGravity(Gravity.CENTER);
        below.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        // Keep the actual mark and the role, even when a single word cannot fit beside the buttons.
        int nameWidth=labelWidth(name,title), captionWidth=labelWidth(caption,detail);
        int longest=0;
        for (String word:caption.split(" ")) longest=Math.max(longest,labelWidth(word,detail));
        int wordWidth=longest;
        LinearLayout brand=new LinearLayout(host) {
            @Override protected void onMeasure(int widthSpec,int heightSpec) {
                int width=MeasureSpec.getSize(widthSpec)-getPaddingLeft()-getPaddingRight();
                var mode=MemberNavigation.identity(width,nameWidth,captionWidth,wordWidth);
                title.setVisibility(!SCHOOL && mode==MemberNavigation.Identity.FULL ? VISIBLE : GONE);
                detail.setVisibility(mode==MemberNavigation.Identity.BELOW ? GONE : VISIBLE);
                below.setVisibility(mode==MemberNavigation.Identity.BELOW ? VISIBLE : GONE);
                super.onMeasure(widthSpec,heightSpec);
            }
        };
        brand.setOrientation(LinearLayout.VERTICAL);
        brand.setPadding(dp(8),0,dp(4),0);
        brand.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
        brand.addView(title);
        brand.addView(detail);
        bar.addView(brand,new LinearLayout.LayoutParams(0,-2,1));
        Route bell=SCHOOL ? Route.UPDATES : Route.ALERTS;
        if (current!=null && nav.allowed.contains(bell) && current!=bell) {
            bar.addView(bell(bell,go),dp(48),dp(48));
        }
        if (SCHOOL && home && nav.tabs.contains(Route.AWARDS))
            bar.addView(tool(R.drawable.member_account,Route.ACCOUNT.title,()->go.accept(Route.ACCOUNT)),dp(48),dp(48));
        if (club && current!=Route.ACCOUNT) {
            Button profile=new Button(host);
            profile.setText(host.accountInitials());
            profile.setTextColor(PAPER);
            profile.setTextSize(13);
            profile.setTypeface(host.clubFont("club_bold"));
            profile.setPadding(0,0,0,0);
            profile.setContentDescription(Route.ACCOUNT.title);
            GradientDrawable ring=shape(0xff111111,24);
            ring.setStroke(dp(1),0xff626262);
            profile.setBackground(new InsetDrawable(pressed(ring),dp(3)));
            profile.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) go.accept(Route.ACCOUNT); });
            bar.addView(profile,dp(48),dp(48));
        }
        if (!club && current!=null && !home)
            bar.addView(tool(R.drawable.member_menu,"Μενού εφαρμογής",menu),dp(48),dp(48));
        header.addView(bar,-1,-2);
        header.addView(below,-1,-2);
        if (!club) line(header);
        if (current==null) return;
        if (!club) line(dock);
        tabBar=new TabBar(nav,current,go);
        LinearLayout.LayoutParams placement=new LinearLayout.LayoutParams(-1,-2);
        if (club) {
            GradientDrawable surface=shape(PANEL,28);
            surface.setStroke(dp(1),0xff343434);
            tabBar.setBackground(surface);
            tabBar.setClipToOutline(true);
            placement.setMargins(dp(10),dp(5),dp(10),dp(8));
        }
        dock.addView(tabBar,placement);
    }

    private record TabLayout(java.util.List<Route> routes,Route selected,int viewport,int total,boolean inline) {}

    /** One focusable target per route. Measure again on split-screen and rotation, without navigating. */
    private final class TabBar extends HorizontalScrollView {
        private final LinearLayout row;
        private final java.util.List<Route> routes;
        private final Route selected;
        private final Button[] buttons;
        private final Drawable[] icons;
        private final int[] stacked,sideBySide,tight,shortened;
        private MemberNavigation.TabLabels labels;
        private MemberNavigation.Dock plan;
        private TabLayout placed;
        private int viewport;

        TabBar(MemberNavigation nav,Route current,Consumer<Route> go) {
            super(host);
            routes=nav.tabs;
            selected=nav.selectedTab(current);
            buttons=new Button[routes.size()];
            icons=new Drawable[routes.size()];
            stacked=new int[routes.size()];
            tight=new int[routes.size()];
            shortened=new int[routes.size()];
            sideBySide=new int[routes.size()];
            setHorizontalScrollBarEnabled(true);
            setScrollbarFadingEnabled(false);
            setScrollBarStyle(SCROLLBARS_INSIDE_OVERLAY);
            setScrollBarSize(dp(3));
            if (android.os.Build.VERSION.SDK_INT>=29) setHorizontalScrollbarThumbDrawable(shape(ACCENT,2));
            setOverScrollMode(OVER_SCROLL_IF_CONTENT_SCROLLS);
            row=row();
            row.setPadding(dp(4),dp(4),dp(4),dp(5));
            for (int i=0;i<routes.size();i++) {
                Route route=routes.get(i);
                boolean active=route==selected;
                int color=active ? ACCENT : MUTED;
                icons[i]=glyph(icon(route),color);
                Button tab=buttons[i]=new Button(host);
                tab.setAllCaps(false);
                tab.setText(route.label);
                tab.setTextColor(color);
                tab.setTextSize(routes.contains(Route.MENU) ? 11 : 12);
                tab.setTypeface(host.clubFont(!active && routes.contains(Route.MENU) ? "club_body" : "club_bold"));
                tab.setGravity(Gravity.CENTER);
                tab.setSingleLine(true);
                tab.setHorizontallyScrolling(false);
                tab.setMinWidth(dp(48));
                tab.setMinimumWidth(dp(48));
                tab.setTooltipText(route.title);
                tab.setSelected(active);
                tab.setContentDescription(route.title);
                GradientDrawable surface=shape(active ? (SCHOOL ? 0xff10270e : 0xff2b2110) : INK,14);
                if (routes.contains(Route.MENU)) surface=shape(Color.TRANSPARENT,20);
                else if (active) surface.setStroke(dp(2),ACCENT);
                tab.setBackground(pressed(surface));
                tab.setOnClickListener(v -> {
                    if (v.isAttachedToWindow() && v.isShown() && tabBar==this) go.accept(route);
                });
                row.addView(tab,new LinearLayout.LayoutParams(-2,-2));
            }
            addView(row,-2,-2);
        }

        @Override protected void onMeasure(int widthSpec,int heightSpec) {
            int width=MeasureSpec.getSize(widthSpec);
            for (int i=0;i<buttons.length;i++) {
                int text=labelWidth(routes.get(i).label,buttons[i]);
                int icon=icons[i].getIntrinsicWidth();
                stacked[i]=Math.max(text,icon)+2*dp(5);
                sideBySide[i]=text+icon+dp(6)+2*dp(5);
                tight[i]=Math.max(text,icon)+2*dp(3);
                int shorter=labelWidth(routes.get(i).compactLabel(),buttons[i]);
                shortened[i]=Math.max(shorter,icon)+2*dp(3);
            }
            var mode=MemberNavigation.tabLabels(width,dp(48),stacked,tight,shortened);
            int[] cells=switch (mode) {
                case FULL -> stacked;
                case TIGHT -> tight;
                case SHORT -> shortened;
            };
            int gutter=MemberNavigation.dockGutter(width,dp(48),dp(4),cells);
            if (row.getPaddingLeft()!=gutter) row.setPadding(gutter,dp(4),gutter,dp(5));
            viewport=Math.max(0,width-2*gutter);
            boolean compact=getResources().getConfiguration().screenHeightDp<480 || width>=dp(600);
            MemberNavigation.Dock next=MemberNavigation.dock(viewport,dp(48),cells,sideBySide,compact);
            boolean inline=next.inline();
            for (int i=0;i<buttons.length;i++) {
                Button tab=buttons[i];
                if (plan==null || plan.inline()!=inline || labels!=mode) {
                    Route route=routes.get(i);
                    String text=mode==MemberNavigation.TabLabels.SHORT ? route.compactLabel() : route.label;
                    if (!text.contentEquals(tab.getText())) tab.setText(text);
                    int inset=dp(mode==MemberNavigation.TabLabels.FULL ? 4 : 2);
                    tab.setCompoundDrawablesRelativeWithIntrinsicBounds(inline ? icons[i] : null,inline ? null : icons[i],null,null);
                    tab.setCompoundDrawablePadding(dp(inline ? 6 : 4));
                    tab.setPadding(inset,dp(inline ? 4 : 7),inset,dp(inline ? 4 : 7));
                    tab.setMinHeight(dp(inline ? 48 : 58));
                }
                if (tab.getLayoutParams().width!=next.widths()[i]) {
                    tab.getLayoutParams().width=next.widths()[i];
                    tab.forceLayout();
                    row.forceLayout();
                }
            }
            boolean overflow=next.total()>viewport;
            if (isHorizontalScrollBarEnabled()!=overflow) setHorizontalScrollBarEnabled(overflow);
            labels=mode;
            plan=next;
            super.onMeasure(widthSpec,heightSpec);
        }

        @Override protected void onLayout(boolean changed,int left,int top,int right,int bottom) {
            super.onLayout(changed,left,top,right,bottom);
            TabLayout layout=new TabLayout(routes,selected,viewport,plan.total(),plan.inline());
            if (layout.equals(placed)) return;
            int focused=isInTouchMode() ? -1 : row.indexOfChild(row.getFocusedChild());
            int x=plan.offset(focused>=0 ? focused : routes.indexOf(selected),viewport);
            if (getLayoutDirection()==LAYOUT_DIRECTION_RTL) x=Math.max(0,plan.total()-viewport-x);
            // Refreshing a page must not undo the user's manual horizontal scroll.
            if (focused<0 && placed==null && layout.equals(previousLayout)) x=previousOffset;
            placed=layout;
            scrollTo(x,0);
        }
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
    /** Measure actual labels and font scale before choosing a two-column or stacked layout. */
    void tiles(LinearLayout parent,Button... items) {
        for (int start=0;start<items.length;start+=2) {
            LinearLayout pair=new LinearLayout(host) {
                @Override protected void onMeasure(int ws,int hs) {
                    int half=(MeasureSpec.getSize(ws)-dp(10))/2;
                    boolean split=getChildCount()==2 && half>=dp(134);
                    for (int i=0;i<getChildCount() && split;i++) {
                        Button button=(Button)getChildAt(i);
                        int space=half-button.getCompoundPaddingLeft()-button.getCompoundPaddingRight();
                        // Short phrases may wrap, but never split a word merely to keep two columns.
                        for (String word:button.getText().toString().split("\\s+"))
                            if (button.getPaint().measureText(word)>space) split=false;
                    }
                    setOrientation(split ? HORIZONTAL : VERTICAL);
                    for (int i=0;i<getChildCount();i++) {
                        LayoutParams p=(LayoutParams)getChildAt(i).getLayoutParams();
                        p.width=split ? 0 : -1;
                        p.weight=split ? 1 : 0;
                        p.height=split ? -1 : -2;
                        p.setMarginStart(i>0 && split ? dp(10) : 0);
                        p.resolveLayoutDirection(getLayoutDirection());
                        p.topMargin=i>0 && !split ? dp(8) : 0;
                    }
                    super.onMeasure(ws,hs);
                }
            };
            for (int i=start;i<Math.min(start+2,items.length);i++) {
                Button item=items[i];
                if (item.getParent()==parent) parent.removeView(item);
                pair.addView(item,new LinearLayout.LayoutParams(-1,-2));
            }
            LinearLayout.LayoutParams layout=new LinearLayout.LayoutParams(-1,-2);
            layout.topMargin=dp(8);
            parent.addView(pair,layout);
        }
    }

    /** Reserve the same checkmark width for every scope so choosing one never moves its neighbours. */
    void filters(LinearLayout parent,Button... choices) {
        LinearLayout row=new LinearLayout(host) {
            @Override protected void onMeasure(int ws,int hs) {
                int total=0;
                for (Button b:choices) {
                    int width=(int)Math.ceil(b.getPaint().measureText("✓ "+b.getText().toString().replace("✓ ","")));
                    total+=Math.max(dp(48),width+dp(24))+dp(6);
                }
                boolean split=MeasureSpec.getSize(ws)>=total;
                setOrientation(split ? HORIZONTAL : VERTICAL);
                for (int i=0;i<choices.length;i++) {
                    Button b=choices[i];
                    LayoutParams p=(LayoutParams)b.getLayoutParams();
                    int width=(int)Math.ceil(b.getPaint().measureText("✓ "+b.getText().toString().replace("✓ ","")));
                    p.width=split ? Math.max(dp(48),width+dp(24)) : -1;
                    p.weight=split ? 1 : 0;
                    p.setMarginStart(split && i>0 ? dp(6) : 0);
                    p.resolveLayoutDirection(getLayoutDirection());
                    p.topMargin=!split && i>0 ? dp(6) : 0;
                }
                super.onMeasure(ws,hs);
            }
        };
        for (Button b:choices) {
            parent.removeView(b);
            b.setTextSize(15);
            b.setPadding(dp(6),dp(8),dp(6),dp(8));
            row.addView(b,new LinearLayout.LayoutParams(-1,-2));
        }
        parent.addView(row,-1,-2);
    }

    private Button tile(String label,Drawable icon,Runnable action) {
        Button b=new Button(host);
        b.setAllCaps(false);
        b.setText(label);
        b.setTextSize(15);
        b.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        b.setTextColor(PAPER);
        b.setMinHeight(dp(68));
        b.setPadding(dp(13),dp(10),dp(11),dp(10));
        b.setCompoundDrawablesRelativeWithIntrinsicBounds(icon,null,null,null);
        b.setCompoundDrawablePadding(dp(10));
        b.setTypeface(host.clubFont("club_bold"));
        GradientDrawable surface=shape(PANEL,16);
        surface.setStroke(dp(1),LINE);
        b.setBackground(pressed(surface));
        b.setOnClickListener(v->{ if (v.isAttachedToWindow() && v.isShown()) action.run(); });
        return b;
    }

    Button tile(Route route,String label,Runnable action) {
        return tile(label,glyph(icon(route),ACCENT),action);
    }

    Button child(String name,String club,boolean active,Runnable choose) {
        String title=name+"\n"+club;
        android.text.SpannableString caption=new android.text.SpannableString(title);
        caption.setSpan(new android.text.style.RelativeSizeSpan(.86f),name.length()+1,title.length(),0);
        caption.setSpan(new android.text.style.ForegroundColorSpan(active ? ACCENT : MUTED),name.length()+1,title.length(),0);
        Button button=tile(title,new Badge(name,active),choose);
        button.setText(caption);
        button.setSelected(active);
        button.setContentDescription(name+" · "+club+" · "+(active ? "Άνοιγμα προγράμματος" : "Επιλογή παιδιού"));
        if (active) {
            GradientDrawable surface=shape(0xff251f12,16);
            surface.setStroke(dp(2),ACCENT);
            button.setBackground(pressed(surface));
        }
        return button;
    }

    /** Initials stay local. The selection mark is legible even with no colour perception. */
    private final class Badge extends Drawable {
        final String mark;
        final boolean selected;
        final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG);
        Badge(String name,boolean active) {
            selected=active;
            String value=name.trim();
            mark=active ? "✓" : value.substring(0,value.offsetByCodePoints(0,1));
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setTypeface(Typeface.DEFAULT_BOLD);
            paint.setTextSize(dp(16));
        }
        public int getIntrinsicWidth() { return dp(34); }
        public int getIntrinsicHeight() { return dp(34); }
        public void draw(Canvas canvas) {
            Rect r=getBounds();
            paint.setColor(selected ? ACCENT : 0xff353535);
            canvas.drawCircle(r.exactCenterX(),r.exactCenterY(),r.width()/2f,paint);
            paint.setColor(selected ? INK : PAPER);
            canvas.drawText(mark,r.exactCenterX(),r.exactCenterY()-(paint.ascent()+paint.descent())/2,paint);
        }
        public void setAlpha(int alpha) { paint.setAlpha(alpha); }
        public void setColorFilter(ColorFilter filter) { paint.setColorFilter(filter); }
        public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }

    Button position(Quick task,Runnable select) {
        // Field coordinates show the line the learner will practise on, facing right.
        float x=switch(task) {
            case GOALKEEPER -> .10f;
            case DEFENDER -> .30f;
            case MIDFIELDER -> .50f;
            case FORWARD -> .82f;
            default -> throw new IllegalArgumentException();
        };
        Drawable pitch=new Drawable() {
            final Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);
            public int getIntrinsicWidth() { return dp(48); }
            public int getIntrinsicHeight() { return dp(32); }
            public void draw(Canvas canvas) {
                Rect r=getBounds();
                float mid=r.exactCenterX(), y=r.exactCenterY();
                p.setStyle(Paint.Style.FILL);
                p.setColor(0xff102f1c);
                canvas.drawRoundRect(r.left,r.top,r.right,r.bottom,dp(3),dp(3),p);
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(dp(1));
                p.setColor(0xff779a84);
                canvas.drawRoundRect(r.left,r.top,r.right,r.bottom,dp(3),dp(3),p);
                canvas.drawLine(mid,r.top,mid,r.bottom,p);
                canvas.drawCircle(mid,y,dp(6),p);
                p.setStyle(Paint.Style.FILL);
                p.setColor(ACCENT);
                canvas.drawCircle(r.left+r.width()*x,y,dp(4),p);
            }
            public void setAlpha(int alpha) { p.setAlpha(alpha); }
            public void setColorFilter(ColorFilter filter) { p.setColorFilter(filter); }
            public int getOpacity() { return PixelFormat.TRANSLUCENT; }
        };
        Button button=tile(task.title,null,select);
        button.setCompoundDrawablesRelativeWithIntrinsicBounds(null,pitch,null,null);
        button.setGravity(Gravity.CENTER);
        button.setMinHeight(dp(92));
        button.setContentDescription("Εξάσκηση · "+task.title);
        return button;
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
        b.setTypeface(host.clubFont("club_bold"));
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
        ImageButton back=tool(R.drawable.member_back,"Προηγούμενος μήνας",previous);
        if (previous==null) back.setVisibility(View.INVISIBLE);
        bar.addView(back,dp(48),dp(48));
        TextView heading=text(label,18,ACCENT,true);
        heading.setGravity(Gravity.CENTER);
        heading.setAccessibilityHeading(true);
        bar.addView(heading,new LinearLayout.LayoutParams(0,-2,1));
        ImageButton forward=tool(R.drawable.member_back,"Επόμενος μήνας",next);
        if (next==null) forward.setVisibility(View.INVISIBLE);
        forward.setRotation(180);
        bar.addView(forward,dp(48),dp(48));
        parent.addView(bar,-1,-2);
    }

    /** Group local time and its label so switching children never leaves a detached time. */
    void times(LinearLayout panel,String arrival,String start) {
        LinearLayout times=row();
        times.setPadding(dp(6),dp(10),dp(6),dp(10));
        times.setBackground(shape(INK,14));
        if (!arrival.isEmpty()) time(times,"Άφιξη",arrival);
        time(times,"Έναρξη",start);
        LinearLayout.LayoutParams placement=new LinearLayout.LayoutParams(-1,-2);
        placement.topMargin=dp(10);
        panel.addView(times,placement);
    }

    private void time(LinearLayout times,String name,String value) {
        if (value.matches("[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]+)?")) value=value.substring(0,5);
        LinearLayout group=column();
        group.setGravity(Gravity.CENTER_HORIZONTAL);
        group.setScreenReaderFocusable(true);
        group.addView(text(name,14,MUTED,false));
        group.addView(text(value,21,ACCENT,true));
        times.addView(group,new LinearLayout.LayoutParams(0,-2,1));
    }

    void answerStyle(CompoundButton answer,boolean selected) {
        GradientDrawable surface=shape(selected ? 0xff10270e : PANEL,14);
        surface.setStroke(dp(1),selected ? ACCENT : LINE);
        answer.setButtonTintList(ColorStateList.valueOf(selected ? ACCENT : MUTED));
        answer.setBackground(pressed(surface));
    }

    void phase(LinearLayout parent,int position,int total,String description) {
        LinearLayout bar=row();
        bar.setPadding(0,dp(8),0,dp(6));
        for (int i=0;i<total;i++) {
            View mark=new View(host);
            mark.setBackground(shape(i<position ? ACCENT : LINE,3));
            LinearLayout.LayoutParams size=new LinearLayout.LayoutParams(0,dp(5),1);
            if (i>0) size.setMarginStart(dp(5));
            bar.addView(mark,size);
        }
        parent.addView(bar,-1,-2);
        TextView heading=text(description,15,ACCENT,true);
        heading.setContentDescription(description+" · Βήμα "+position+" από "+total);
        heading.setAccessibilityHeading(true);
        parent.addView(heading,-1,-2);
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

    // Photos are decoration. Only scoped page fields label a player or activity.
    void clubHero(LinearLayout parent,String role,String profile,Runnable change,
                  String date,String title,Runnable detail) {
        FrameLayout hero=new FrameLayout(host);
        ImageView photograph=new ImageView(host);
        photograph.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        photograph.setScaleType(ImageView.ScaleType.CENTER_CROP);
        photograph.setImageResource(host.clubImage("club_home_"+("parent".equals(role) ? "family" : role)));
        hero.addView(photograph,-1,-1);
        for (GradientDrawable fade:new GradientDrawable[]{
            new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT,new int[]{0xdb080808,0x77080808,0x08080808}),
            new GradientDrawable(GradientDrawable.Orientation.BOTTOM_TOP,new int[]{INK,0x36080808,0x00080808})}) {
            View shade=new View(host);
            shade.setBackground(fade);
            hero.addView(shade,-1,-1);
        }
        LinearLayout body=column();
        body.setPadding(dp(20),dp(10),dp(20),dp(8));
        body.setMinimumHeight(dp("management".equals(role) ? 198 : 224));
        if (change!=null) {
            Button pick=new Button(host);
            pick.setAllCaps(false);
            pick.setText(profile+"   ⌄");
            pick.setTextSize(14);
            pick.setTypeface(host.clubFont("club_bold"));
            pick.setTextColor(PAPER);
            pick.setPadding(dp(14),0,dp(14),0);
            pick.setContentDescription("Επιλογή παιδιού · "+profile);
            pick.setCompoundDrawablesRelativeWithIntrinsicBounds(glyph(R.drawable.member_account,PAPER),null,null,null);
            pick.setCompoundDrawablePadding(dp(6));
            GradientDrawable border=shape(0xc0111111,24);
            border.setStroke(dp(1),0xff606060);
            pick.setBackground(pressed(border));
            pick.setMinHeight(dp(48));
            pick.setOnClickListener(v->{ if (v.isAttachedToWindow() && v.isShown()) change.run(); });
            body.addView(pick,-2,-2);
        }
        body.addView(new Space(host),new LinearLayout.LayoutParams(-1,dp(26),1));
        LinearLayout destination=column();
        destination.setGravity(Gravity.BOTTOM);
        TextView kicker=text(date.toUpperCase(java.util.Locale.forLanguageTag("el-GR")),13,ACCENT,true);
        kicker.setLetterSpacing(0.06f);
        destination.addView(kicker);
        TextView heading=text(title,"coach".equals(role) ? 35 : 40,PAPER,true);
        heading.setTypeface(host.clubFont("club_display"));
        heading.setIncludeFontPadding(false);
        heading.setPadding(0,dp(6),0,dp(2));
        heading.setShadowLayer(dp(4),0,dp(1),INK);
        heading.setAccessibilityHeading(true);
        destination.addView(heading);
        if (detail!=null) {
            destination.setMinimumHeight(dp(48));
            destination.setContentDescription(date+" · "+title+" · Άνοιγμα δραστηριότητας");
            destination.setFocusable(true);
            destination.setOnClickListener(v->{ if (v.isAttachedToWindow() && v.isShown()) detail.run(); });
            destination.setForeground(pressed(shape(Color.TRANSPARENT,12)));
        }
        body.addView(destination,-1,-2);
        hero.addView(body,-1,-2);
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
        p.setMargins(-dp(20),-dp(18),-dp(20),0);
        parent.addView(hero,p);
    }

    void timeline(LinearLayout parent,String time,String title,String place,boolean first,Runnable open) {
        LinearLayout row=row();
        row.setMinimumHeight(dp(64));
        row.setPadding(0,dp(9),0,dp(9));
        TextView clock=text(time.isEmpty() ? "—" : time,23,first ? ACCENT : PAPER,true);
        clock.setTypeface(host.clubFont("club_display"));
        clock.setPadding(0,0,dp(12),0);
        row.addView(clock);
        LinearLayout body=column();
        body.addView(text(title,16,PAPER,true));
        body.addView(text(place,14,MUTED,false));
        row.addView(body,new LinearLayout.LayoutParams(0,-2,1));
        ImageView arrow=new ImageView(host);
        arrow.setImageDrawable(glyph(R.drawable.member_arrow,MUTED));
        row.addView(arrow,dp(18),dp(18));
        row.setBackground(background(INK,10));
        row.setContentDescription(time+" · "+title+" · "+place+" · Δηλώσεις συμμετοχής");
        row.setFocusable(true);
        row.setOnClickListener(v->{ if (v.isAttachedToWindow() && v.isShown()) open.run(); });
        parent.addView(row,-1,-2);
        line(parent);
    }

    void replyCounts(LinearLayout parent,int yes,int no,int pending) {
        metrics(parent,new String[]{"Ναι","Όχι","Εκκρεμεί"},new int[]{yes,no,pending});
    }

    void metrics(LinearLayout parent,String[] names,int[] counts) {
        LinearLayout bar=row();
        bar.setPadding(0,dp(8),0,dp(5));
        for (int i=0;i<names.length;i++) {
            if (i>0) {
                View divider=new View(host);
                divider.setBackgroundColor(LINE);
                bar.addView(divider,dp(1),dp(40));
            }
            LinearLayout cell=column();
            cell.setGravity(Gravity.CENTER_HORIZONTAL);
            cell.setScreenReaderFocusable(true);
            TextView value=text(String.valueOf(counts[i]),27,i==0 ? ACCENT : PAPER,true);
            value.setTypeface(host.clubFont("club_display"));
            cell.addView(value);
            cell.addView(text(names[i],13,MUTED,false));
            bar.addView(cell,new LinearLayout.LayoutParams(0,-2,1));
        }
        parent.addView(bar,-1,-2);
    }

    private TextView clockValue(String raw,int tint) {
        String value=raw.matches("[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]+)?") ? raw.substring(0,5) : raw;
        TextView clock=text(value,36,tint,true);
        clock.setTypeface(host.clubFont("club_display"));
        clock.setIncludeFontPadding(false);
        return clock;
    }

    void clubTimes(LinearLayout parent,String arrival,String start) {
        LinearLayout times=row();
        if (!arrival.isEmpty()) {
            LinearLayout early=column();
            early.setScreenReaderFocusable(true);
            early.addView(text("Άφιξη",14,MUTED,false));
            early.addView(clockValue(arrival,PAPER));
            times.addView(early,new LinearLayout.LayoutParams(0,-2,1));
            View path=new View(host) {
                final Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
                @Override protected void onDraw(Canvas canvas) {
                    int y=getHeight()/2,x=getWidth()-dp(5);
                    pen.setStrokeWidth(dp(2));
                    pen.setColor(0xff888888);
                    for (int i=dp(3);i<x-dp(6);i+=dp(8)) canvas.drawLine(i,y,i+dp(4),y,pen);
                    pen.setColor(ACCENT);
                    canvas.drawLine(x-dp(5),y-dp(5),x,y,pen);
                    canvas.drawLine(x-dp(5),y+dp(5),x,y,pen);
                }
            };
            LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,dp(16),1);
            p.topMargin=dp(18);
            times.addView(path,p);
        }
        LinearLayout kickOff=column();
        kickOff.setScreenReaderFocusable(true);
        kickOff.setGravity(arrival.isEmpty() ? Gravity.START : Gravity.END);
        kickOff.addView(text("Έναρξη",14,MUTED,false));
        kickOff.addView(clockValue(start,ACCENT));
        times.addView(kickOff,new LinearLayout.LayoutParams(0,-2,1));
        times.setPadding(0,dp(4),0,dp(10));
        parent.addView(times,-1,-2);
        line(parent);
    }

    void fact(LinearLayout parent,boolean kit,String label,Runnable open) {
        Button item=shortcut(kit ? Route.KIT : Route.TODAY,label,open);
        item.setBackground(background(INK,8));
        item.setTextSize(15);
        item.setPadding(0,dp(8),0,dp(8));
        item.setMinHeight(dp(48));
        item.setCompoundDrawablesRelativeWithIntrinsicBounds(
                glyph(kit ? R.drawable.member_shirt : R.drawable.member_place,ACCENT),null,
                glyph(R.drawable.member_arrow,MUTED),null);
        parent.addView(item,-1,-2);
        line(parent);
    }

    Button quick(Route icon,String name,boolean primary,Runnable action) {
        Button tile=new Button(host);
        tile.setAllCaps(false);
        tile.setText(name);
        tile.setTextSize(13);
        tile.setTextColor(primary ? INK : PAPER);
        tile.setGravity(Gravity.CENTER);
        tile.setMinWidth(0);
        tile.setMinimumWidth(0);
        tile.setMinHeight(dp(66));
        tile.setCompoundDrawablesRelativeWithIntrinsicBounds(null,glyph(icon(icon),primary ? INK : ACCENT),null,null);
        tile.setCompoundDrawablePadding(dp(5));
        tile.setOnClickListener(v -> { if (v.isAttachedToWindow() && v.isShown()) action.run(); });
        style(tile,primary);
        return tile;
    }
}
