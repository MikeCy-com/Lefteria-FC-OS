import SwiftUI

struct MemberHeader: View {
    @ObservedObject var model: MemberSession
    let tint: Color
    let menu: () -> Void
    let back: () -> Void
    let choose: (MemberNavigation.Route) -> Void

    private var caption: String {
        if Client.school { return model.external ? "Συνδρομή" : "Σχολή ποδοσφαίρου" }
        return MemberSession.clubRoles[model.role] ?? ""
    }

    private func tool(_ label: String, _ symbol: String, _ action: @escaping () -> Void) -> some View {
        Button(action:action) {
            Image(systemName:symbol).font(.system(size:20,weight:.medium)).frame(width:44,height:48)
                .contentShape(Rectangle())
        }.foregroundStyle(.white).accessibilityLabel(label)
            .accessibilityShowsLargeContentViewer { Label(label,systemImage:symbol) }
    }

    private enum Identity { case full, role, below }

    private func bar(_ identity: Identity) -> some View {
        let name = Client.school ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS"
        let bell: MemberNavigation.Route = Client.school ? .updates : .alerts
        return HStack(spacing:4) {
            if model.section != .home { tool("Πίσω","chevron.backward",back) }
            else if Client.school { tool("Μενού εφαρμογής","line.3.horizontal",menu) }
            HStack(spacing:8) {
                #if PLAYER_X
                Image("PlayerXWordmark").resizable().scaledToFit().frame(width:78,height:52)
                #else
                Image("crest-512").resizable().scaledToFit().frame(width:38,height:48)
                #endif
                if identity != .below {
                    VStack(alignment:.leading,spacing:2) {
                        if !Client.school && identity == .full {
                            (Text("ΛΕΥΤΕΡΙΑ FC ") + Text("OS").foregroundColor(tint))
                                .font(.custom("FiraSansExtraCondensed-Bold",size:21,relativeTo:.headline))
                        }
                        Text(identity == .full ? caption : caption.replacingOccurrences(of:" ",with:"\n"))
                            .font(Client.school ? .footnote.weight(.semibold) : .custom("FiraSans-Regular",size:14,relativeTo:.footnote))
                            .foregroundStyle(Client.school ? tint : Color.white.opacity(0.82))
                    }.fixedSize()
                }
            }.accessibilityElement(children:.ignore).accessibilityLabel(name+" · "+caption)
            Spacer(minLength:0)
            if let current = model.section {
                if model.navigation.menu.contains(bell) && current != bell {
                    let unread = model.homeUnread
                    tool(unread > 0 ? bell.title+" · "+String(unread)+" αδιάβαστες" : bell.title,bell.symbol) {
                        choose(bell)
                    }.overlay(alignment:.topTrailing) {
                        if !Client.school && unread > 0 {
                            Circle().fill(tint).frame(width:8,height:8).padding(8)
                                .accessibilityHidden(true).allowsHitTesting(false)
                        } else if unread > 0 {
                            Text(unread > 99 ? "99+" : String(unread)).font(.caption2.bold())
                                .padding(.horizontal,4).frame(minWidth:18,minHeight:18)
                                .foregroundStyle(.black).background(tint,in:Capsule())
                                .accessibilityHidden(true).allowsHitTesting(false)
                        }
                    }
                }
                if current == .home && model.navigation.tabs.contains(.awards) {
                    tool(MemberNavigation.Route.account.title,"person.crop.circle") { choose(.account) }
                }
                if !Client.school && current != .account && !model.navigation.tabs.contains(.account) {
                    let initials = model.name.split(whereSeparator:{ $0.isWhitespace }).prefix(2).compactMap { $0.first }
                    Button { choose(.account) } label: {
                        ZStack {
                            Circle().fill(Color(white:0.065)).overlay(Circle().stroke(.white.opacity(0.32)))
                            if initials.isEmpty { Image(systemName:"person") }
                            else { Text(String(initials).uppercased()).font(.custom("FiraSans-SemiBold",size:14)).minimumScaleFactor(0.6).lineLimit(1) }
                        }.frame(width:44,height:44)
                    }.buttonStyle(.plain).accessibilityLabel(MemberNavigation.Route.account.title)
                }
                if Client.school && current != .home { tool("Μενού εφαρμογής","line.3.horizontal",menu) }
            }
        }
    }

    var body: some View {
        ViewThatFits(in:.horizontal) {
            bar(.full)
            bar(.role)
            VStack(spacing:2) {
                bar(.below)
                Text(caption).font(.footnote.weight(.semibold)).foregroundStyle(tint)
                    .multilineTextAlignment(.center).fixedSize(horizontal:false,vertical:true)
                    .accessibilityHidden(true)
            }
        }.frame(maxWidth:680).padding(.horizontal,Client.school ? 6 : 20).padding(.vertical,6)
            .frame(maxWidth:.infinity)
            .background {
                if Client.school { Rectangle().fill(.ultraThinMaterial) }
                else { Color(white:8/255).ignoresSafeArea(edges:.top) }
            }
            .overlay(alignment:.bottom) { if Client.school { Divider() } }
            .disabled(model.busy || model.receiptData != nil)
    }
}

/// Measure the real labels at the current Dynamic Type size. An ideal-width probe
/// must return the sum of those widths so ViewThatFits can reject a row that clips.
private struct MemberTabLayout: Layout {
    let gap: CGFloat

    private func sizes(_ subviews: Subviews, width: CGFloat?) -> ([CGFloat], CGSize) {
        let ideal = subviews.map { $0.sizeThatFits(.unspecified) }
        let spacing = CGFloat(max(0,ideal.count-1))*gap
        let available = width.flatMap { $0.isFinite ? $0 : nil } ?? 0
        let widths = MemberNavigation.dockWidths(ideal.map(\.width),available:available-spacing)
        return (widths,CGSize(width:widths.reduce(0,+)+spacing,height:ideal.map(\.height).max() ?? 0))
    }

    func sizeThatFits(proposal: ProposedViewSize,subviews: Subviews,cache: inout ()) -> CGSize {
        sizes(subviews,width:proposal.width).1
    }

    func placeSubviews(in bounds: CGRect,proposal: ProposedViewSize,subviews: Subviews,cache: inout ()) {
        let widths = sizes(subviews,width:bounds.width).0
        var x = bounds.minX
        for (item,width) in zip(subviews,widths) {
            item.place(at:CGPoint(x:x,y:bounds.midY),anchor:.leading,
                       proposal:ProposedViewSize(width:width,height:bounds.height))
            x += width + gap
        }
    }
}

private struct MemberTabFrame: PreferenceKey {
    static var defaultValue: CGRect { .zero }
    static func reduce(value: inout CGRect,nextValue: () -> CGRect) { value = nextValue() }
}

struct MemberDock: View {
    let navigation: MemberNavigation
    let current: MemberNavigation.Route
    let tint: Color
    let choose: (MemberNavigation.Route) -> Void
    @Environment(\.verticalSizeClass) private var vertical
    @Environment(\.horizontalSizeClass) private var horizontal
    @Environment(\.dynamicTypeSize) private var type
    @Namespace private var viewport
    @FocusState private var focusedTab: MemberNavigation.Route?

    private var active: MemberNavigation.Route? { navigation.selectedTab(current) }

    private func row(inline: Bool, tight: Bool = false, style: MemberNavigation.DockStyle = .full) -> some View {
        let layout = inline ? AnyLayout(HStackLayout(spacing:6)) : AnyLayout(VStackLayout(spacing:4))
        return MemberTabLayout(gap:tight ? 0 : 2) {
            ForEach(navigation.tabs,id:\.self) { route in
                let selected = route == active
                let caption = route.dockLabel(style)
                Button { choose(route) } label: {
                    layout {
                        Image(systemName:route.symbol).font(.system(size:21,weight:.medium))
                            .frame(height:24).fixedSize()
                        Text(caption)
                            .font(Client.school ? .caption.bold() : .custom(selected ? "FiraSans-SemiBold" : "FiraSans-Regular",size:12,relativeTo:.caption))
                            .lineLimit(1).fixedSize()
                    }
                    .padding(.vertical,inline ? 4 : 7).padding(.horizontal,tight ? 3 : 4)
                    .frame(minWidth:44,maxWidth:.infinity,minHeight:inline ? 48 : 58)
                    .foregroundStyle(selected ? tint : Color(white:0.76))
                    .background(Client.school && selected ? tint.opacity(0.12) : .clear,in:RoundedRectangle(cornerRadius:14))
                    .overlay {
                        if selected && Client.school { RoundedRectangle(cornerRadius:14).strokeBorder(tint,lineWidth:2) }
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain).id(route)
                .focused($focusedTab,equals:route)
                .accessibilityLabel(route.title)
                .accessibilityInputLabels(caption == route.title ? [Text(route.title)] : [Text(caption),Text(route.title)])
                .accessibilityShowsLargeContentViewer { Label(route.title,systemImage:route.symbol) }
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
    }

    private struct Reveal: Equatable {
        let tabs: [MemberNavigation.Route]
        let active: MemberNavigation.Route?
        let width,content: CGFloat
        let type: DynamicTypeSize
    }

    private var overflow: some View {
        ScrollViewReader { reader in
            ScrollView(.horizontal,showsIndicators:false) {
                row(inline:false,tight:true).background {
                    GeometryReader { inner in
                        Color.clear.preference(key:MemberTabFrame.self,value:inner.frame(in:.named(viewport)))
                    }
                }
            }
            .coordinateSpace(name:viewport)
            .onChange(of:focusedTab) { _,tab in
                if let tab, navigation.tabs.contains(tab) { reader.scrollTo(tab,anchor:.center) }
            }
            .overlayPreferenceValue(MemberTabFrame.self) { frame in
                GeometryReader { outer in
                    let width = outer.size.width
                    let progress = MemberNavigation.scrollFraction(offset:-frame.minX,visible:width,total:frame.width)
                    let length = min(width,max(24,width*width/max(1,frame.width)))
                    let target = Reveal(tabs:navigation.tabs,active:active,width:width,content:frame.width,type:type)
                    Capsule().fill(tint).frame(width:length,height:3)
                        .offset(x:(width-length)*progress,y:outer.size.height+1)
                        .opacity(frame.width > width ? 1 : 0)
                        .onChange(of:target,initial:true) { _,state in
                            // Scrolling only changes the origin. Do not steal focus on each drag or refresh.
                            guard state.content > state.width, state.width > 0 else { return }
                            if let tab = focusedTab, state.tabs.contains(tab) { reader.scrollTo(tab,anchor:.center) }
                            else if let tab = state.active { reader.scrollTo(tab,anchor:.center) }
                            else if let first = state.tabs.first { reader.scrollTo(first,anchor:.leading) }
                        }
                }.accessibilityHidden(true).allowsHitTesting(false)
            }
        }
    }

    var body: some View {
        ViewThatFits(in:.horizontal) {
            if vertical == .compact || horizontal == .regular { row(inline:true) }
            row(inline:false)
            row(inline:false,tight:true)
            // Measure each real row with the user's font. Keep the original labels
            // in the scrollable fallback when even the shortest row cannot fit.
            row(inline:false,tight:true,style:.tasks)
            row(inline:false,tight:true,style:.compact)
            row(inline:false,tight:true,style:.shortest)
            overflow
        }
        .fixedSize(horizontal:false,vertical:true)
        .frame(maxWidth:680).padding(5)
        .background {
            if !Client.school {
                RoundedRectangle(cornerRadius:28).fill(Color(white:0.095))
                    .overlay(RoundedRectangle(cornerRadius:28).stroke(Color.white.opacity(0.14)))
            }
        }
        .padding(.horizontal,Client.school ? 0 : 12).padding(.vertical,Client.school ? 0 : 5)
        .frame(maxWidth:.infinity)
        .background {
            if Client.school { Rectangle().fill(.ultraThinMaterial) }
            else { Color(white:8/255).ignoresSafeArea(edges:.bottom) }
        }
        .overlay(alignment:.top) { if Client.school { Divider() } }
    }
}

struct MemberDirectory: View {
    let navigation: MemberNavigation
    let current: MemberNavigation.Route
    let tint: Color
    let close: () -> Void
    let choose: (MemberNavigation.Route) -> Void
    let launch: (MemberNavigation.Quick) -> Void
    @Environment(\.dynamicTypeSize) private var type
    @State private var query = ""

    private func pitch(_ position: MemberNavigation.Position) -> some View {
        let marker: CGFloat
        switch position {
        case .goalkeeper: marker = 9
        case .defender: marker = 21
        case .midfielder: marker = 36
        case .forward: marker = 55
        }
        return ZStack {
            Path { lines in
                lines.addRoundedRect(in:CGRect(x:1,y:1,width:70,height:38),cornerSize:CGSize(width:4,height:4))
                lines.move(to:CGPoint(x:36,y:1))
                lines.addLine(to:CGPoint(x:36,y:39))
                lines.addEllipse(in:CGRect(x:29,y:13,width:14,height:14))
                lines.addRect(CGRect(x:1,y:10,width:11,height:20))
                lines.addRect(CGRect(x:60,y:10,width:11,height:20))
            }.stroke(.white.opacity(0.6),lineWidth:1)
            Circle().fill(tint).frame(width:9,height:9)
                .overlay(Circle().stroke(.black,lineWidth:1.5)).position(x:marker,y:20)
        }.frame(width:72,height:40).accessibilityHidden(true)
    }

    private func tile(_ task: MemberNavigation.Quick) -> some View {
        Button { launch(task) } label: {
            VStack(spacing:6) {
                if case .position(let position) = task { pitch(position) }
                else { Image(systemName:task.symbol).font(.title3).foregroundStyle(tint) }
                Text(task.title).font(.subheadline.weight(.semibold))
                    .multilineTextAlignment(.center).fixedSize(horizontal:false,vertical:true)
            }.frame(maxWidth:.infinity,minHeight:56)
                .padding(9)
                .background(tint.opacity(0.10),in:RoundedRectangle(cornerRadius:14))
                .overlay(RoundedRectangle(cornerRadius:14).stroke(tint.opacity(0.3)))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(task.title+" · "+task.route.title)
    }

    var body: some View {
        let tasks = navigation.shortcuts.filter { $0.matches(query) }
        let matches = navigation.visibleMenu.filter { $0.matches(query) }
        let count = tasks.count + matches.count
        NavigationStack {
            List {
                if count == 0 {
                    ContentUnavailableView("Δεν βρέθηκε επιλογή",systemImage:"magnifyingglass",
                                           description:Text("Δοκίμασε άλλη λέξη."))
                    Button("Καθαρισμός αναζήτησης") { query = "" }.frame(minHeight:44)
                } else if !query.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty {
                    Text("Αποτελέσματα · \(count)").font(.subheadline).foregroundStyle(.secondary)
                }
                if !tasks.isEmpty {
                    Section {
                        let columns = type.isAccessibilitySize || tasks.count == 1 ? 1 : 2
                        LazyVGrid(columns:Array(repeating:GridItem(.flexible(),spacing:8),count:columns),spacing:8) {
                            ForEach(tasks,id:\.self) { task in tile(task) }
                        }.listRowInsets(EdgeInsets()).listRowBackground(Color.clear)
                    } header: {
                        Text(Client.school ? "Εξάσκηση ανά θέση" : "Γρήγορη πρόσβαση")
                            .textCase(nil).foregroundStyle(tint)
                    }
                }
                if !matches.isEmpty {
                    Section {
                        ForEach(matches,id:\.self) { route in
                            Button { choose(route) } label: {
                                HStack(spacing:14) {
                                    Image(systemName:route.symbol).frame(width:26).foregroundStyle(tint)
                                    Text(route.title).foregroundStyle(route == current ? tint : Color.white)
                                    Spacer()
                                    if route == current { Image(systemName:"checkmark").foregroundStyle(tint) }
                                }.frame(minHeight:46).contentShape(Rectangle())
                            }.accessibilityAddTraits(route == current ? .isSelected : [])
                        }
                    } header: { Text("Ενότητες").textCase(nil).foregroundStyle(tint) }
                }
            }
            .searchable(text:$query,placement:.navigationBarDrawer(displayMode:.always),prompt:"Αναζήτηση στο μενού")
            .onChange(of:query) { _,value in if value.count > 80 { query = String(value.prefix(80)) } }
            .navigationTitle(Client.school ? "Η σχολή μου" : "Μενού συλλόγου")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement:.confirmationAction) {
                    Button(action:close) { Image(systemName:"xmark.circle.fill").frame(width:44,height:44) }
                        .accessibilityLabel("Κλείσιμο μενού")
                }
            }
        }
        .tint(tint).preferredColorScheme(.dark)
        .presentationDetents([.fraction(0.8),.large]).presentationDragIndicator(.visible)
    }
}

/// Decorative field markings behind the real daily summary or learning action.
struct MemberFeature<Content: View>: View {
    let overline: String
    let title: String
    let tint: Color
    @ViewBuilder let content: () -> Content

    var body: some View {
        VStack(alignment:.leading,spacing:10) {
            Text(overline).font(.subheadline.bold()).foregroundStyle(tint)
            Text(title).font(.title2.bold()).accessibilityAddTraits(.isHeader)
            content()
        }
        .padding(18).frame(maxWidth:.infinity,alignment:.leading)
        .background(alignment:.topTrailing) {
            ZStack(alignment:.topTrailing) {
                LinearGradient(colors:[tint.opacity(0.15),tint.opacity(0.035)],
                               startPoint:.topLeading,endPoint:.bottomTrailing)
                Canvas { context,size in
                    var lines = Path()
                    lines.addRect(CGRect(x:0,y:0,width:144,height:210))
                    lines.move(to:CGPoint(x:0,y:105))
                    lines.addLine(to:CGPoint(x:144,y:105))
                    lines.addEllipse(in:CGRect(x:51,y:84,width:42,height:42))
                    lines.addRect(CGRect(x:30,y:175,width:84,height:35))
                    context.stroke(lines,with:.color(tint.opacity(0.13)),lineWidth:2)
                }
                .frame(width:144,height:210).rotationEffect(.degrees(-20)).offset(x:52,y:-81)
                .accessibilityHidden(true)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius:22))
        .overlay { RoundedRectangle(cornerRadius:22).stroke(tint.opacity(0.25),lineWidth:1) }
    }
}
