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
            Image(systemName:symbol).font(.title3.weight(.medium)).frame(width:44,height:48)
                .contentShape(Rectangle())
        }.foregroundStyle(.white).accessibilityLabel(label)
    }

    var body: some View {
        let bell: MemberNavigation.Route = Client.school ? .updates : .alerts
        HStack(spacing:4) {
            if model.section == .home { tool("Μενού εφαρμογής","line.3.horizontal",menu) }
            else { tool("Πίσω","chevron.backward",back) }
            #if PLAYER_X
            Image("PlayerXWordmark").resizable().scaledToFit().frame(width:78,height:52).accessibilityHidden(true)
            #else
            Image("crest-512").resizable().scaledToFit().frame(width:38,height:48).accessibilityHidden(true)
            #endif
            VStack(alignment:.leading,spacing:2) {
                Text(Client.school ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS").font(.headline)
                Text(caption).font(.footnote.weight(.semibold)).foregroundStyle(tint)
            }.lineLimit(1).minimumScaleFactor(0.75).padding(.leading,4)
                .frame(maxWidth:.infinity,alignment:.leading).accessibilityElement(children:.combine)
            if let current = model.section {
                if model.navigation.menu.contains(bell) && current != bell {
                    let unread = model.homeUnread
                    tool(unread > 0 ? bell.title+" · "+String(unread)+" αδιάβαστες" : bell.title,bell.symbol) {
                        choose(bell)
                    }.overlay(alignment:.topTrailing) {
                        if unread > 0 {
                            Text(unread > 99 ? "99+" : String(unread)).font(.caption2.bold())
                                .padding(.horizontal,4).frame(minWidth:18,minHeight:18)
                                .foregroundStyle(.black).background(tint,in:Capsule())
                                .accessibilityHidden(true).allowsHitTesting(false)
                        }
                    }
                }
                if current != .home { tool("Μενού εφαρμογής","line.3.horizontal",menu) }
            }
        }.frame(maxWidth:680).padding(.horizontal,6).padding(.vertical,6)
            .frame(maxWidth:.infinity).background(.ultraThinMaterial)
            .overlay(alignment:.bottom) { Divider() }
            .disabled(model.busy || model.receiptData != nil)
    }
}

struct MemberDock: View {
    let navigation: MemberNavigation
    let current: MemberNavigation.Route
    let tint: Color
    let choose: (MemberNavigation.Route) -> Void

    private var activeTab: MemberNavigation.Route {
        current == .today && !navigation.tabs.contains(.today) ? .calendar : current
    }

    private var tabs: some View {
        HStack(alignment:.top,spacing:2) {
            ForEach(navigation.tabs,id:\.self) { route in
                let selected = route == activeTab
                Button { choose(route) } label: {
                    VStack(spacing:5) {
                        Image(systemName:route.symbol).font(.system(size:21,weight:selected ? .semibold : .regular))
                            .frame(height:24)
                        Text(route.label).font(.caption.weight(selected ? .bold : .medium))
                            .lineLimit(1).fixedSize(horizontal:true,vertical:false)
                    }.padding(.vertical,7).padding(.horizontal,4).frame(minWidth:48,maxWidth:.infinity,minHeight:58)
                        .foregroundStyle(selected ? tint : Color(white:0.76))
                        .background(selected ? tint.opacity(0.12) : .clear,in:RoundedRectangle(cornerRadius:14))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain).id(route)
                .accessibilityLabel(route.title)
                .accessibilityShowsLargeContentViewer { Label(route.title,systemImage:route.symbol) }
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
    }

    var body: some View {
        ViewThatFits(in:.horizontal) {
            tabs
            ScrollViewReader { reader in
                ScrollView(.horizontal,showsIndicators:false) { tabs }
                    .onChange(of:activeTab,initial:true) { _,tab in
                        if navigation.tabs.contains(tab) { reader.scrollTo(tab,anchor:.center) }
                        else { reader.scrollTo(MemberNavigation.Route.home,anchor:.leading) }
                    }
            }
        }.frame(maxWidth:680).padding(5).frame(maxWidth:.infinity)
            .background(.ultraThinMaterial).overlay(alignment:.top) { Divider() }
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
        let matches = navigation.menu.filter { $0.matches(query) }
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
