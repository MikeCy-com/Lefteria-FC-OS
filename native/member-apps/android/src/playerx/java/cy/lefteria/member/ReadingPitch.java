package cy.lefteria.member;

import android.content.Context;
import android.graphics.*;
import android.view.View;

/** Non-interactive diagram. The same positions and cues are available in text. */
final class ReadingPitch extends View {
    private final PitchPlan pitch;
    private final int highlight;
    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);

    ReadingPitch(Context context, PitchPlan pitch, int highlight) {
        super(context);
        this.pitch = pitch;
        this.highlight = highlight;
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
    }
    @Override protected void onMeasure(int widthSpec, int heightSpec) {
        int width = MeasureSpec.getSize(widthSpec);
        setMeasuredDimension(width, Math.round(width * 2f/3));
    }

    @Override protected void onDraw(Canvas c) {
        float w=getWidth(), h=getHeight();
        float r=Math.min(w/27f,17*getResources().getDisplayMetrics().density);
        float inset=1.6f*r, mid=w/2;
        float fw=w-2*inset, fh=h-2*inset;
        brush.setStyle(Paint.Style.FILL);
        for (int i=0;i<8;i++) {
            brush.setColor(i%2==0 ? 0xff0c402f : 0xff104936);
            c.drawRect(i*w/8,0,(i+1)*w/8,h,brush);
        }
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
            c.restore();
        }
        for (PitchPlan.Mark marker:pitch.markers) {
            float x=inset+fw*marker.x()/100, y=inset+fh*marker.y()/100;
            if (marker.number()==highlight) {
                brush.setStyle(Paint.Style.STROKE); brush.setStrokeWidth(.19f*r);
                brush.setColor(0xffffd247);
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
                c.drawCircle(x+.8f*r,y+.8f*r,.45f*r,brush);
                brush.setColor(Color.WHITE);
                c.drawCircle(x+.8f*r,y+.8f*r,.29f*r,brush);
            }
        }
    }
}
