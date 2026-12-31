package cy.lefteria.member;

import android.content.Context;
import android.graphics.*;
import android.view.View;
import android.view.MotionEvent;
import android.view.ViewConfiguration;
import java.util.function.Consumer;

/** Optional tap exploration. The numbered controls expose every cue even for overlapping markers. */
final class ReadingPitch extends View {
    private final PitchPlan pitch;
    private final int highlight;
    private int inspected;
    private Consumer<PitchPlan.Mark> inspect;
    private PitchPlan.Mark pressed;
    private float downX,downY;
    private final int slop;
    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);

    ReadingPitch(Context context, PitchPlan pitch, int highlight) {
        super(context);
        this.pitch = pitch;
        this.highlight = highlight;
        slop = ViewConfiguration.get(context).getScaledTouchSlop();
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
    }
    void onInspect(Consumer<PitchPlan.Mark> action) { inspect=action; }
    void select(int number) {
        inspected=number;
        invalidate();
    }
    private PitchPlan.Layout geometry() {
        return new PitchPlan.Layout(getWidth(),getHeight(),getResources().getDisplayMetrics().density);
    }

    @Override public boolean onTouchEvent(MotionEvent event) {
        if (inspect==null) return false;
        float x=event.getX(), y=event.getY();
        if (event.getActionMasked()==MotionEvent.ACTION_DOWN) {
            downX=x; downY=y;
            pressed=geometry().hit(pitch,x,y);
            return pressed!=null;
        }
        // Never disallow parent interception. Drags belong to the lesson scroll view.
        if (event.getPointerCount()!=1 || Math.hypot(x-downX,y-downY)>slop ||
                event.getActionMasked()==MotionEvent.ACTION_CANCEL) pressed=null;
        if (event.getActionMasked()==MotionEvent.ACTION_UP) {
            if (pressed!=null && pressed==geometry().hit(pitch,x,y)) performClick();
            pressed=null;
        }
        return true;
    }

    @Override public boolean performClick() {
        super.performClick();
        if (pressed==null || inspect==null || !isAttachedToWindow()) return false;
        inspect.accept(pressed);
        return true;
    }

    @Override protected void onMeasure(int widthSpec, int heightSpec) {
        int width = MeasureSpec.getSize(widthSpec);
        setMeasuredDimension(width, Math.round(width * 2f/3));
    }

    @Override protected void onDraw(Canvas c) {
        float w=getWidth(), h=getHeight();
        PitchPlan.Layout layout=geometry();
        float r=layout.radius(), inset=layout.inset(), mid=w/2;
        float fw=w-2*inset, fh=h-2*inset;
        if (r<=0 || fw<=0 || fh<=0) return;
        c.save();
        Path clip=new Path();
        clip.addRoundRect(0,0,w,h,r,r,Path.Direction.CW);
        c.clipPath(clip);
        brush.setStyle(Paint.Style.FILL);
        for (int i=0;i<12;i++) {
            brush.setColor(i%2==0 ? 0xff10553c : 0xff166245);
            c.drawRect(i*w/12,0,(i+1)*w/12+1,h,brush);
        }
        brush.setShader(new RadialGradient(mid,.42f*h,w*.58f,0x151aff83,0x9c020f0c,Shader.TileMode.CLAMP));
        c.drawRect(0,0,w,h,brush);
        brush.setShader(null);
        brush.setStyle(Paint.Style.STROKE);
        brush.setStrokeWidth(r*.085f);
        brush.setColor(0x9fe5fff0);
        c.drawRect(inset,inset,w-inset,h-inset,brush);
        c.drawLine(mid,inset,mid,h-inset,brush);
        c.drawCircle(mid,h/2,.14f*fh,brush);
        for (int side=0;side<2;side++) {
            c.save();
            if (side==1) c.scale(-1,1,mid,h/2);
            c.drawRect(inset,h/2-.28f*fh,inset+.16f*fw,h/2+.28f*fh,brush);
            c.drawRect(inset,h/2-.13f*fh,inset+.055f*fw,h/2+.13f*fh,brush);
            c.drawRect(inset*.55f,h/2-.08f*fh,inset,h/2+.08f*fh,brush);
            float spot=inset+.105f*fw;
            c.drawCircle(spot,h/2,r*.08f,brush);
            c.drawArc(spot-fw*.085f,h/2-.133f*fh,spot+fw*.085f,h/2+.133f*fh,-49,98,false,brush);
            c.drawArc(inset-r*.55f,inset-r*.55f,inset+r*.55f,inset+r*.55f,0,90,false,brush);
            c.drawArc(inset-r*.55f,h-inset-r*.55f,inset+r*.55f,h-inset+r*.55f,-90,90,false,brush);
            c.restore();
        }
        c.drawCircle(mid,h/2,r*.095f,brush);
        // Trace the learner's current focus, never a predicted pass or an answer.
        int focus=inspected!=0 ? inspected : highlight;
        if (focus>0) {
            PitchPlan.Mark from=pitch.marker(pitch.ball), to=pitch.marker(focus);
            float x=layout.x(to), y=layout.y(to);
            brush.setStyle(Paint.Style.FILL);
            brush.setShader(new RadialGradient(x,y,2.7f*r,0x89fbe056,0x00fbe056,Shader.TileMode.CLAMP));
            c.drawCircle(x,y,2.7f*r,brush);
            brush.setShader(null);
            if (from!=to) {
                brush.setStyle(Paint.Style.STROKE);
                brush.setStrokeWidth(.12f*r);
                brush.setColor(0xa6fff6a8);
                brush.setPathEffect(new DashPathEffect(new float[]{r*.3f,r*.4f},0));
                c.drawLine(layout.x(from),layout.y(from),x,y,brush);
                brush.setPathEffect(null);
            }
        }
        for (PitchPlan.Mark marker:pitch.markers) {
            float x=layout.x(marker), y=layout.y(marker);
            brush.setStyle(Paint.Style.FILL);
            brush.setColor(0x65000a06);
            c.drawCircle(x,y+.13f*r,1.08f*r,brush);
            if (marker.number()==highlight || marker.number()==inspected) {
                brush.setStyle(Paint.Style.STROKE); brush.setStrokeWidth(.19f*r);
                brush.setColor(marker.number()==highlight ? 0xffffd247 : 0xff3ffc10);
                c.drawCircle(x,y,1.42f*r,brush);
            }
            brush.setStyle(Paint.Style.FILL);
            brush.setColor(switch (marker.kind()) {
                case "self" -> 0xff3ffc10;
                case "opponent" -> 0xffff947d;
                case "space" -> 0xff85defe;
                default -> 0xffffffff;
            });
            if ("opponent".equals(marker.kind())) c.drawRoundRect(x-r,y-r,x+r,y+r,.25f*r,.25f*r,brush);
            else if ("space".equals(marker.kind())) {
                c.save(); c.rotate(45,x,y);
                c.drawRoundRect(x-.92f*r,y-.92f*r,x+.92f*r,y+.92f*r,.23f*r,.23f*r,brush);
                c.restore();
            } else c.drawCircle(x,y,r,brush);
            brush.setColor(Color.BLACK);
            brush.setTypeface(Typeface.DEFAULT_BOLD);
            brush.setTextSize(1.13f*r);
            brush.setTextAlign(Paint.Align.CENTER);
            c.drawText(Integer.toString(marker.number()),x,y-(brush.ascent()+brush.descent())/2,brush);
            if (marker.number()==pitch.ball) {
                c.drawCircle(layout.ballX(marker),layout.ballY(marker),.45f*r,brush);
                brush.setColor(Color.WHITE);
                c.drawCircle(layout.ballX(marker),layout.ballY(marker),.29f*r,brush);
            }
        }
        c.restore();
    }
}
