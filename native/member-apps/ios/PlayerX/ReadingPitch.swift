import SwiftUI

/// Inspecting the board is local to this step. No lesson or answer binding is needed.
struct PitchExplorer: View {
    let lesson: ReadingLesson
    let guide: Int?
    @State private var inspected: Int?
    private let green = Color(red:63/255,green:252/255,blue:16/255)

    var body: some View {
        let selected = inspected ?? guide ?? lesson.ball
        VStack(alignment:.leading,spacing:10) {
            ReadingPitch(lesson:lesson,focus:guide,inspected:selected,onInspect:{ inspected = $0 })
            Text("Άγγιξε παίκτη, μπάλα ή χώρο"+(guide.map { " · Οδηγός στο \($0)" } ?? "."))
                .font(.subheadline)
            ScrollViewReader { reader in
                ScrollView(.horizontal,showsIndicators:false) {
                    HStack(spacing:6) {
                        ForEach(lesson.markers,id:\.number) { point in
                            let active = point.number == selected
                            Button { inspected = point.number } label: {
                                Text(String(point.number)).font(.headline.monospacedDigit())
                                    .padding(6).frame(minWidth:48,minHeight:52)
                                    .foregroundStyle(active ? Color.black : Color.white)
                                    .background(active ? green : Color(white:0.11),in:RoundedRectangle(cornerRadius:14))
                            }.buttonStyle(.plain)
                                .accessibilityLabel(point.description(ball:lesson.ball)+" · "+point.cue)
                                .accessibilityAddTraits(active ? .isSelected : [])
                                .id(point.number)
                        }
                    }
                }
                .onChange(of:selected,initial:true) { _,value in reader.scrollTo(value,anchor:.center) }
            }
            if let point = lesson.markers.first(where:{ $0.number == selected }) {
                VStack(alignment:.leading,spacing:6) {
                    Text(point.description(ball:lesson.ball)).font(.headline)
                    Text(point.cue)
                }.frame(maxWidth:.infinity,alignment:.leading).padding(14)
                    .background(Color(white:0.08),in:RoundedRectangle(cornerRadius:16))
                    .accessibilityElement(children:.combine)
            }
        }
    }
}

/// Feedback passes no inspection handler and keeps the server's target fixed.
struct ReadingPitch: View {
    let lesson: ReadingLesson
    let focus: Int?
    var inspected: Int? = nil
    var onInspect: ((Int) -> Void)? = nil

    var body: some View {
        Text("Επίθεση προς τα δεξιά →  ·  Μπάλα στο \(lesson.ball)").font(.subheadline)
        Canvas { context, size in
            let w = size.width, h = size.height
            let layout = ReadingLesson.PitchLayout(size:size)
            let radius = layout.radius, inset = layout.inset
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
                let center = layout.center(point)
                let ring: Color? = point.number == focus ? .yellow :
                    point.number == inspected ? Color(red:63/255,green:252/255,blue:16/255) : nil
                Self.draw(point,in:&context,x:center.x,y:center.y,r:radius,ring:ring,
                          ball:point.number == lesson.ball ? layout.ballCenter(point) : nil)
            }
        }
        .aspectRatio(1.5,contentMode:.fit)
        .overlay {
            if let onInspect {
                GeometryReader { proxy in
                    Color.clear.contentShape(Rectangle()).onTapGesture(coordinateSpace:.local) { location in
                        let layout = ReadingLesson.PitchLayout(size:proxy.size)
                        if let point = layout.hit(location,in:lesson) { onInspect(point.number) }
                    }
                }
            }
        }
        .accessibilityHidden(true)
    }

    private static func draw(_ point: ReadingLesson.Marker, in context: inout GraphicsContext,
                             x: CGFloat, y: CGFloat, r: CGFloat, ring: Color?, ball: CGPoint?) {
        let bounds = CGRect(x:x-r,y:y-r,width:2*r,height:2*r)
        if let ring {
            let circle = Path(ellipseIn:bounds.insetBy(dx:-0.42*r,dy:-0.42*r))
            context.stroke(circle,with:.color(ring),lineWidth:r*0.19)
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
        if let ball {
            let dot = CGRect(x:ball.x-0.45*r,y:ball.y-0.45*r,width:0.9*r,height:0.9*r)
            context.fill(Path(ellipseIn:dot),with:.color(.black))
            context.fill(Path(ellipseIn:dot.insetBy(dx:0.16*r,dy:0.16*r)),with:.color(.white))
        }
    }
}
