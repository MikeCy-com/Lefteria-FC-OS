import SwiftUI

/// The diagram supplements the numbered description and never captures gestures.
struct ReadingPitch: View {
    let lesson: ReadingLesson
    let focus: Int?

    var body: some View {
        Text("Επίθεση προς τα δεξιά →  ·  Μπάλα στο \(lesson.ball)").font(.subheadline)
        Canvas { context, size in
            let w = size.width, h = size.height
            let radius = min(w/27, 17), inset = 1.6*radius
            let fw = w-2*inset, fh = h-2*inset
            for i in 0..<8 {
                let stripe = CGRect(x: CGFloat(i)*w/8, y: 0, width:w/8, height:h)
                let tint = i.isMultiple(of:2) ? Color(red:0.047,green:0.25,blue:0.184)
                                             : Color(red:0.063,green:0.286,blue:0.212)
                context.fill(Path(stripe),with:.color(tint))
            }
            var lines = Path()
            lines.addRect(CGRect(x:inset,y:inset,width:fw,height:fh))
            lines.move(to:CGPoint(x:w/2,y:inset))
            lines.addLine(to:CGPoint(x:w/2,y:h-inset))
            lines.addEllipse(in:CGRect(x:w/2-0.14*fh,y:h/2-0.14*fh,width:0.28*fh,height:0.28*fh))
            for right in [false,true] {
                let x = right ? w-inset : inset
                let direction: CGFloat = right ? -1 : 1
                lines.addRect(CGRect(x:x,y:h/2-0.28*fh,width:direction*0.16*fw,height:0.56*fh).standardized)
                lines.addRect(CGRect(x:x,y:h/2-0.13*fh,width:direction*0.055*fw,height:0.26*fh).standardized)
                lines.addRect(CGRect(x:x,y:h/2-0.08*fh,width:-direction*inset*0.45,height:0.16*fh).standardized)
            }
            context.stroke(lines,with:.color(.white.opacity(0.61)),lineWidth:radius*0.085)
            for point in lesson.markers {
                let x = inset+fw*CGFloat(point.x)/100, y = inset+fh*CGFloat(point.y)/100
                Self.draw(point, in:&context, x:x, y:y, r:radius, active:point.number == focus,
                          ball:point.number == lesson.ball)
            }
        }
        .aspectRatio(1.5,contentMode:.fit)
        .accessibilityHidden(true)
    }

    private static func draw(_ point: ReadingLesson.Marker, in context: inout GraphicsContext,
                             x: CGFloat, y: CGFloat, r: CGFloat, active: Bool, ball: Bool) {
        let bounds = CGRect(x:x-r,y:y-r,width:2*r,height:2*r)
        if active {
            let ring = Path(ellipseIn:bounds.insetBy(dx:-0.42*r,dy:-0.42*r))
            context.stroke(ring,with:.color(.yellow),lineWidth:r*0.19)
        }
        switch point.kind {
        case .player:
            context.fill(Path(ellipseIn:bounds),with:.color(Color(red:63/255,green:252/255,blue:16/255)))
        case .teammate:
            context.fill(Path(ellipseIn:bounds),with:.color(.white))
        case .opponent:
            let path = Path(roundedRect:bounds,cornerRadius:0.25*r)
            context.fill(path,with:.color(Color(red:1,green:0.58,blue:0.49)))
        case .space:
            var path = Path()
            let a = 1.29*r
            path.move(to:CGPoint(x:x,y:y-a))
            path.addLine(to:CGPoint(x:x+a,y:y))
            path.addLine(to:CGPoint(x:x,y:y+a))
            path.addLine(to:CGPoint(x:x-a,y:y))
            path.closeSubpath()
            context.fill(path,with:.color(Color(red:0.52,green:0.87,blue:1)))
        }
        let label = Text(verbatim:String(point.number)).font(.system(size:1.13*r,weight:.bold)).foregroundColor(.black)
        context.draw(label,at:CGPoint(x:x,y:y))
        if ball {
            let dot = CGRect(x:x+0.35*r,y:y+0.35*r,width:0.9*r,height:0.9*r)
            context.fill(Path(ellipseIn:dot),with:.color(.black))
            context.fill(Path(ellipseIn:dot.insetBy(dx:0.16*r,dy:0.16*r)),with:.color(.white))
        }
    }
}
