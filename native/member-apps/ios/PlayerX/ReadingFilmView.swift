import AVFoundation
import SwiftUI

@MainActor
struct ReadingFilmView: View {
    @ObservedObject var film: ReadingFilm
    let step: ReadingGuide.Step

    @ViewBuilder var body: some View {
        Text("Ανάλυση βίντεο").font(.title.bold()).accessibilityAddTraits(.isHeader)
        Text(step.lesson.title).font(.headline)
        if !film.message.isEmpty { Text(film.message) }
        if let marks = film.points {
            FilmSurface(player:film.player)
                .aspectRatio(16/10,contentMode:.fit)
                .background(.black)
                .accessibilityLabel("Βίντεο από τη συσκευή")
            Text(time(film.clock) + " / " + time(marks.duration)).monospacedDigit()
            Slider(value:Binding(get:{ film.clock },set:{ film.seek($0) }),in:0...marks.duration)
                .accessibilityLabel("Χρόνος βίντεο")
                .accessibilityValue(time(film.clock))
            Button(film.playing ? "Παύση" : "Αναπαραγωγή") { film.toggle() }
                .buttonStyle(MemberButton(primary:true))
            controls(marks)
        } else {
            Text("Διάλεξε τοπικό MP4 έως 100 MiB και 3 λεπτά. Χρησιμοποίησε μόνο πλάνο που έχεις άδεια να δεις. Το PlayerX δεν το ανεβάζει ούτε το αποθηκεύει.")
            Text(step.tip.videoPrompt).font(.headline)
        }
        Button(film.points == nil ? "Επιλογή βίντεο από τη συσκευή" : "Αλλαγή βίντεο") { film.choose() }
            .buttonStyle(MemberButton(primary:film.points == nil))
    }

    private func time(_ seconds: Double) -> String {
        let cs = Int(seconds * 100)
        return String(format:"%d:%02d.%02d",cs/6000,cs/100%60,cs%100)
    }

    @ViewBuilder private func controls(_ marks: FilmPoints) -> some View {
        let prompts = [step.tip.observe,step.tip.videoPrompt + " " + step.tip.question,step.tip.challenge]
        Text(ReadingFilm.stages[film.selected] + " · " + prompts[film.selected])
            .font(.headline).accessibilityAddTraits(.updatesFrequently)
        Button("Επανάληψη μέχρι την απόφαση") { film.replay() }
            .buttonStyle(MemberButton(primary:false))
        HStack {
            Button("Πίσω 0,25 δευτ.") { film.seek(film.clock-0.25) }
            Button("Μπροστά 0,25 δευτ.") { film.seek(film.clock+0.25) }
        }.buttonStyle(MemberButton(primary:false))
        Button(film.slow ? "Ταχύτητα 0,5× · Κανονική κίνηση" : "Ταχύτητα 1× · Αργή κίνηση") {
            film.speed()
        }.buttonStyle(MemberButton(primary:false))
        Text("Διάλεξε σημείο, μετακίνησε τον δείκτη και όρισε τον χρόνο του. Τα σημεία ισχύουν μόνο όσο βλέπεις το βίντεο.")
        ForEach(marks.stops.indices,id:\.self) { i in
            Button { film.visit(i) } label: {
                Text((film.selected == i ? "✓ " : "") + ReadingFilm.stages[i] + " · " + time(marks.stops[i]))
            }
            .buttonStyle(MemberButton(primary:false))
            .accessibilityAddTraits(film.selected == i ? .isSelected : [])
        }
        Button("Όρισε το επιλεγμένο σημείο εδώ") { film.mark() }
            .buttonStyle(MemberButton(primary:false))
    }
}

private struct FilmSurface: UIViewRepresentable {
    final class Host: UIView {
        override class var layerClass: AnyClass { AVPlayerLayer.self }
    }
    let player: AVPlayer

    func makeUIView(context: Context) -> Host {
        let view = Host()
        (view.layer as? AVPlayerLayer)?.videoGravity = .resizeAspect
        return view
    }
    func updateUIView(_ uiView: Host,context: Context) { (uiView.layer as? AVPlayerLayer)?.player = player }
    static func dismantleUIView(_ uiView: Host,coordinator: ()) { (uiView.layer as? AVPlayerLayer)?.player = nil }
}
