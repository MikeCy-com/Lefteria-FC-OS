import Foundation
import Combine
import UIKit

@MainActor
final class MemberSession: ObservableObject {
    enum Screen: Equatable {
        case signIn, register, sms, identities, consent, home, checking, blocked
        case alerts, finance, report, goals, schoolNotices, account, classes
        case calendar, announcements, subscription, lesson, classroom, weekly, enrollment, unit, questions, score
        #if PLAYER_X
        case reading(ReadingPage)
        case progress, awards, learned, checkingUnit, checkingLesson
        #else
        case directory, kit, polls, clubGroups, coachRoster, coachNotes, clubAwards
        #endif
    }
    static let clubRoles = ["player":"Παίκτης", "parent":"Γονέας", "coach":"Προπονητής", "management":"Διοίκηση"]
    private let transport = MemberAPI()
    #if PLAYER_X
    let film = ReadingFilm()
    #endif
    private var token: String?
    private var subscriptionActive = false
    private var menuPage = 0
    private(set) var inboxOffset = 0
    private var handoff: Handoff?
    private var consent: Consent?
    private var queued: URL?
    private var revision = 0
    private var launched = false
    private var revisit = false
    private(set) var role = ""
    private(set) var name = ""
    private(set) var available: [String] = []
    private(set) var organization: ClubWorkspace?
    @Published private(set) var organizationFilter: String?
    @Published private(set) var pendingOnly = false
    @Published private(set) var activeReplies: ClubAgenda.ResponseTarget?
    @Published private(set) var staffReplies: ClubAgenda.Replies?
    @Published private(set) var agendaRevision = 0
    @Published private(set) var archive: ClubAnnouncements?
    @Published private(set) var noticeQuery = ""
    @Published private(set) var fullNotice: (id:String, body:String)?
    private var noticeGeneration = 0
    // Each club screen owns its transient data. Never retain a previous fee, roster
    // or acknowledgement after an account, workspace or lifecycle change.
    @Published private(set) var dayOnly = false
    @Published private(set) var pinnedDay: String?
    private(set) var calendarDays = [ClubDay.DayCount]()
    @Published private(set) var calendarQuery = ""
    @Published private(set) var calendarKind = ClubDay.Kind.all
    private struct ReportOrigin {
        let actor, month, query: String
        let offset: Int
        let pin: String?
        let today: Bool
        let kind: ClubDay.Kind
    }
    private var reportOrigin: ReportOrigin?
    var fromCalendar: Bool { reportOrigin != nil }
    private(set) var reportMonth = ""
    @Published private(set) var report: ClubDay.Report?
    @Published private(set) var match: ClubMatch?
    @Published private(set) var matchTarget: ClubAgenda.ResponseTarget?
    @Published private(set) var checked = Set<String>()
    @Published private(set) var matchSaved = false
    @Published private(set) var matchReview: ClubMatch.Review?
    @Published var squadQuery = ""
    @Published private(set) var postgame: (id:String,owner:String,lines:[String])?
    @Published private(set) var inbox: ClubDay.Inbox?
    @Published private(set) var alertDetail: (item:ClubAnnouncements.Notice,text:String)?
    @Published private(set) var schoolInbox: SchoolNotices?
    @Published private(set) var schoolReview: SchoolNotices.Review?
    @Published var unreadOnly = false
    @Published var schoolTopic: SchoolNotices.Topic = .all
    @Published var feeFilter: ClubFinance.Filter = .all
    @Published var inboxQuery = ""
    @Published private(set) var wallet: ClubFinance?
    private(set) var familyChoice: MemberNavigation.Child?
    @Published private(set) var feeChoiceUnavailable = false
    @Published private(set) var childFilter: String?
    #if PLAYER_X
    @Published private(set) var lastPosition: MemberNavigation.Position?
    @Published private(set) var practiceFilter = ReadingGuide.Filter.all
    private var practiceRetry: (position: String?, startNext: Bool, jump: PracticeTarget?)?
    private var reviewOrigin = false
    #endif
    private func forgetChoices() {
        familyChoice = nil
        #if PLAYER_X
        lastPosition = nil
        practiceFilter = .all
        #endif
    }
    @Published private(set) var receiptData: Data?
    @Published private(set) var goalTarget: ClubDay.GoalTarget?
    @Published private(set) var goals: [ClubDay.Goal]?
    @Published var activeGoalsOnly = false
    struct HomeAgenda {
        let day, selected: String
        let family: MemberNavigation.Family?
        let goalTarget: ClubDay.GoalTarget?
        let sequence: Int
        let pending: Int
        let next: Record?
        let expires: Date
        let items: [Record]
        let partial: Bool
        let owner: String
    }
    @Published private(set) var homePanel = false
    @Published private(set) var homeCounts: [ClubAgenda.Answer:Int]?
    enum AgendaLink { case today, pending, next }
    @Published private(set) var homeAgenda: HomeAgenda?
    @Published private(set) var homeReadFailed = false
    var homeSelectionFailed: Bool { homeReadFailed && familyChoice != nil }
    private(set) var calendarFocus: ClubDay.Focus?
    @Published private(set) var verifyingReply: String?
    @Published private(set) var dailySummary = ""
    @Published private(set) var homeUnread = 0
    private var badgeTask: Task<Void,Never>?
    private var summaryTask: Task<Void,Never>?
    private var summarySequence = 0

    var agendaReady: Bool {
        !Client.school && Self.clubRoles[role] != nil &&
            (role != "management" || organization?.requiresSelection == false)
    }
    var scheduleTitle: String { ClubAgenda.titles[role] ?? "Πρόγραμμα" }
    func filterOrganization(_ id: String?) {
        guard screen == .home, role == "management", let organization, organization.combined,
              id.map(organization.allows) ?? true else { return }
        organizationFilter = id
        menuPage += 1
        glance()
    }
    func visibleRows(_ key: String) -> [Record] {
        let rows = result.rows(key)
        guard let organizationFilter else { return rows }
        return rows.filter { $0["organization_id"] == organizationFilter }
    }
    private var identity = ""
    private(set) var schoolCode = ""
    private(set) var result = Record([:])
    private(set) var pageOffset = 0
    @Published private(set) var screen: Screen = .checking
    @Published private(set) var busy = false
    @Published var warning = ""
    @Published var phone = ""
    @Published var code = ""
    @Published var first = ""
    @Published var last = ""
    @Published var birthday = ""
    @Published private(set) var quiz: MemberForm.Quiz?
    var answers: [String:Int] {
        guard let quiz, !quiz.sent else { return [:] }
        return quiz.answers
    }
    private enum QuizSource: Equatable {
        case weekly(ClassroomOwner,String)
        case unit(String,String)
    }
    private var quizSource: QuizSource?
    var signedIn: Bool { token != nil }
    var external: Bool { Client.school && role == "fan" }
    #if !PLAYER_X
    var clubAppActions: Bool {
        !Client.school && !busy && queued == nil && consent == nil && (screen == .signIn || screen == .home)
    }
    #endif

    #if PLAYER_X
    @Published private(set) var learningPreview: Record?
    @Published private(set) var collection: PlayerProgress?
    @Published private(set) var history: [PlayerProgress.Sample]?
    @Published private(set) var trainingStats: (tried: Int, good: Int, count: Int)?
    @Published private(set) var awardsFinished = false
    @Published private(set) var assessment: PlayerProgress.Assessment?
    @Published private(set) var awardInbox: [PlayerProgress.Award]?
    @Published private(set) var inboxFinished = false
    @Published private(set) var historyFinished = false
    @Published private(set) var reviews: [String:Int] = [:]
    @Published private(set) var guideFinished = false
    @Published private(set) var schoolPopup: PlayerProgress.Popup?
    private var schoolJobs: [Task<Void,Never>] = []

    private func clearSchool() {
        schoolJobs.forEach { $0.cancel() }
        schoolJobs.removeAll()
        learningPreview = nil
        collection = nil
        history = nil
        trainingStats = nil
        reviews.removeAll()
        awardsFinished = false
        assessment = nil
        awardInbox = nil
        inboxFinished = false
        historyFinished = false
        guideFinished = false
        schoolPopup = nil
    }
    private var canStudy: Bool {
        hasHeader && queued == nil && navigation.menu.contains(.awards)
    }

    /// The glance and the optional cards cannot overwrite a different account, screen or request.
    private func preview(_ path: String, then: @escaping (Record?) -> Void) {
        guard canStudy, let token else { return }
        let owner = identity, currentRole = role, version = menuPage, request = revision
        schoolJobs.append(Task { [weak self] in
            guard let self, !Task.isCancelled else { return }
            @MainActor func current() -> Bool {
                !Task.isCancelled && self.canStudy && self.token == token && self.identity == owner &&
                self.role == currentRole && self.menuPage == version && self.revision == request
            }
            do {
                var response = try await self.transport.send(path,"GET",nil,token)
                guard current() else { return }
                if path == MemberAPI.hub+"training-enrollment", response["status"] == "enrolled" {
                    response = try await self.transport.schoolPreview(token)
                }
                if current() { then(response) }
            } catch {
                guard current() else { return }
                switch error as? ApiError {
                case .expired: self.clear()
                case .denied, .changed: self.show(.blocked)
                default: then(nil)
                }
            }
        })
    }
    private func homePreview() {
        guard section == .home, canStudy else { return }
        preview(MemberAPI.hub+"training-enrollment") { [weak self] in self?.learningPreview = $0 }
        loadCollection()
    }
    private func loadCollection(after completion: UUID? = nil) {
        preview(PlayerProgress.path) { [weak self] record in
            guard let self else { return }
            self.awardsFinished = true
            guard let record, let verified = PlayerProgress(record.values) else { return }
            self.collection = verified
            guard self.screen == .awards || completion != nil else { return }
            if verified.earned == 0 {
                self.awardInbox = []
                self.inboxFinished = true
                return
            }
            self.preview(PlayerProgress.queue) { [weak self] page in
                guard let self else { return }
                self.awardInbox = page.flatMap { verified.pending($0.values) }
                self.inboxFinished = true
                // Album entry, refresh and filter changes never present a deferred medal.
                if let completion, self.schoolPopup?.id == completion { self.presentWin() }
            }
        }
    }

    private func presentWin() {
        guard let collection, let waiting = awardInbox, let medal = waiting.first else { return }
        let count = waiting.count - 1
        var detail = "\(collection.earned) / 7 βραβεία στη συλλογή σου"
        if count > 0 {
            detail += count == 1 ? "\nΆλλο 1 νέο βραβείο σε περιμένει." : "\nΈχεις ακόμη \(count) νέα βραβεία."
        }
        schoolPopup = .init("Συγχαρητήρια!",detail,award:medal,personal:true)
    }

    func replayAward(_ id: String) {
        guard screen == .awards, canStudy, !busy, schoolPopup == nil,
              awardInbox?.first?.id == id else { return }
        presentWin()
    }
    func inspectAward(_ id: String) {
        guard screen == .awards, canStudy, !busy, schoolPopup == nil,
              let item = collection?.items.first(where:{ $0.id == id }) else { return }
        schoolPopup = .init(item.title,item.goal,award:item,inspecting:true)
    }

    func schoolLink(_ destination: MemberNavigation.Route) {
        guard canStudy, !busy, quiz == nil, navigation.menu.contains(destination),
              [.progress,.awards,.classes,.lesson,.journey,.practice].contains(destination) else { return }
        if external { subscription(continuing:destination); return }
        if destination == .awards || destination == .progress { openProgress(destination); return }
        if screen != .home { show(.home) }
        navigate(destination)
    }
    private func openProgress(_ destination: MemberNavigation.Route) {
        guard canStudy, !busy else { return }
        if destination == .awards { show(.awards); loadCollection(); return }
        show(.progress)
        preview(MemberAPI.playerx+"reading/guided") { [weak self] record in
            guard let self else { return }
            self.guideFinished = true
            guard let record, let guide = try? ReadingGuide(record.values) else { return }
            self.reviews = Dictionary(uniqueKeysWithValues:guide.tracks.map { ($0.position,$0.reviewCount) })
            let items = guide.lessons
            self.trainingStats = (items.filter { $0.lastCorrect != nil }.count,
                                  items.filter { $0.lastCorrect == true }.count, items.count)
        }
        preview(PlayerProgress.historyPath) { [weak self] record in
            self?.history = record.flatMap { PlayerProgress.history($0.values) }
            self?.historyFinished = true
        }
    }
    private func finished(_ title: String, _ detail: String, personal: Bool = false, retry: Bool = false) {
        guard canStudy, !busy else { return }
        let result = PlayerProgress.Popup(title,detail,personal:personal,retry:retry)
        schoolPopup = result
        if personal { loadCollection(after:result.id) }
    }
    func closePopup(_ id: UUID,confirm: Bool) {
        guard let value = schoolPopup, value.id == id, canStudy, !busy else { return }
        schoolPopup = nil
        guard confirm else { return }
        if value.inspecting, let item = value.award, screen == .awards {
            schoolLink(item.iq ? .progress : .journey)
            return
        }
        guard let award = value.award else {
            if value.personal { schoolLink(.awards) }
            return
        }
        guard value.personal, award.earned, awardInbox?.first?.id == award.id, let collection else { return }
        // Until another verified read, a lost response leaves no actionable local queue.
        awardInbox = nil
        let page = menuPage
        send(PlayerProgress.queue+"/acknowledge","POST",["code":award.id]) { [self] r in
            guard canStudy, page == menuPage else { return }
            guard collection.pending(r.values,acknowledged:award.id) != nil else {
                warning = "Άνοιξε ξανά τη συλλογή για έλεγχο."
                return
            }
            if assessment == nil && screen != .unit { schoolLink(.awards) }
        }
    }
    func setReminders(_ enabled: Bool) {
        guard screen == .unit, canStudy, !busy, PlayerProgress.boolean(result.values["quiz_reminders_enabled"]) == !enabled else { return }
        show(.checkingUnit)
        send(MemberAPI.hub+"training-delivery","POST",["operation":"set_reminders","reminders_enabled":enabled]) { [self] r in
            guard canStudy, screen == .checkingUnit,
                  PlayerProgress.boolean(r.values["quiz_reminders_enabled"]) == enabled else { throw ApiError.changed }
            show(.unit,r)
        }
    }
    #endif


    private func show(_ view: Screen, _ page: Record = Record([:])) {
        menuPage += 1
        #if !PLAYER_X
        directoryLanding = nil
        awardTarget = nil
        clubAwards = nil
        awardOffset = 0
        notesTarget = nil
        coachNotes = nil
        notesOffset = 0
        if screen == .polls || view == .polls { clearBallots() }
        #endif
        inboxOffset = 0
        if view == .checking || view == .blocked || view == .signIn { subscriptionActive = false }
        if view == .subscription { subscriptionActive = external && page["status"] == "active" }
        if view == .blocked || view == .signIn || (view == .subscription && !subscriptionActive) { forgetChoices() }
        #if PLAYER_X
        clearSchool()
        practiceRetry = nil
        reviewOrigin = false
        if case .reading(.video) = screen { film.close() }
        #endif
        if screen == .announcements {
            closeNotice()
            archive = nil
            if view != .announcements { noticeQuery = "" }
        }
        summarySequence += 1
        summaryTask?.cancel()
        summaryTask = nil
        badgeTask?.cancel()
        badgeTask = nil
        homeUnread = 0
        dailySummary = ""
        homeAgenda = nil
        homeCounts = nil
        homeReadFailed = false
        calendarFocus = nil
        verifyingReply = nil
        report = nil
        reportGame = nil
        reportGames = nil
        staffReview = nil
        gamesOffset = 0
        gamesNext = nil
        gamesMode = false
        reportMonth = ""
        reportOrigin = nil
        calendarQuery = ""
        calendarKind = .all
        #if !PLAYER_X
        clearVisit()
        #endif
        postgame = nil
        inbox = nil
        alertDetail = nil
        schoolReview = nil
        schoolInbox = nil
        if view != screen || (view != .alerts && view != .schoolNotices) {
            unreadOnly = false
            schoolTopic = .all
            inboxQuery = ""
        }
        wallet = nil
        feeFilter = .all
        childFilter = nil
        feeChoiceUnavailable = false
        receiptData = nil
        goalTarget = nil
        goals = nil
        activeGoalsOnly = false
        matchReview = nil
        squadQuery = ""
        match = nil
        matchTarget = nil
        #if !PLAYER_X
        lineup = nil
        rotation = nil
        reportReturn = nil
        matchContext = nil
        matchPanel = .overview
        #endif
        matchSaved = false
        checked = []
        activeReplies = nil
        staffReplies = nil
        dayOnly = false
        pinnedDay = nil
        pendingOnly = false
        if view == .calendar || view == .announcements { agendaRevision += 1 }
        result = page
        calendarDays = view == .calendar ? ClubDay.days(page["month"],items:visibleRows("items")) : []
        warning = ""
        homePanel = false
        screen = view
        quiz = nil
        quizSource = nil
        if view == .weekly || view == .questions { prepareQuiz() }
    }
    func start() {
        guard !launched else { return }
        launched = true
        token = Vault.read()
        if token == nil { show(.signIn) } else { refresh() }
    }
    func suspend() {
        guard token != nil else { return }
        #if PLAYER_X
        // The system picker temporarily owns the screen. No clip is open yet.
        // Its return path makes a fresh, session-scoped guidance request.
        if case .reading(.video) = screen, film.picking { return }
        #endif
        forgetChoices()
        revisit = true
        show(.checking)
    }
    func resume() {
        if revisit && !busy { revisit = false; refresh() }
    }
    private func send(_ path: String, _ method: String = "GET", _ body: Payload? = nil,
                      then: @escaping (Record) throws -> Void) {
        guard !busy else { return }
        busy = true
        revision += 1
        let sent = revision
        warning = ""
        Task {
            defer {
                if !busy && revisit && UIApplication.shared.applicationState == .active { resume() }
                if !busy, let url = queued { queued = nil; route(url) }
                if !busy && !revisit && screen == .home && agendaReady && homeAgenda == nil && dailySummary.isEmpty {
                    glance()
                }
            }
            do {
                let received = try await transport.send(path,method,body,token)
                guard revision == sent else { return }
                busy = false
                try then(received)
            } catch {
                guard sent == revision else { return }
                busy = false
                let reason = error as? ApiError ?? .transport
                #if !PLAYER_X
                if signedIn, reason != .expired,
                   (screen == .calendar && visit != nil || screen == .clubAwards || path.hasSuffix("/matchday/open")) {
                    if reason == .changed {
                        warning = "Τα στοιχεία άλλαξαν. Ανανέωσε πριν συνεχίσεις."
                    } else if path.hasSuffix("/training-clock"), reason == .denied || reason == .invalid {
                        warning = "Δεν υπάρχει διαθέσιμο δημοσιευμένο πλάνο για τη σημερινή προπόνηση."
                    } else if reason == .denied {
                        warning = "Η ενέργεια δεν είναι διαθέσιμη για τον ρόλο σου."
                    } else { warning = "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τα στοιχεία." }
                    return
                }
                if signedIn, screen == .calendar, let target = matchTarget, reason != .expired,
                   path == ClubMatch.path(target) || path == clockPath(target) {
                    // Every uncertain outcome retires the form. The only recovery is a fresh read.
                    clearMatchData()
                    matchPanel = .overview
                    if reason == .denied {
                        warning = "Δεν υπάρχει πρόσβαση σε αυτή την ενέργεια αγώνα."
                    } else if reason == .changed {
                        warning = "Η κατάσταση του αγώνα άλλαξε. Έλεγξε ξανά την αποστολή και τις αναφορές."
                    } else if reason == .invalid {
                        warning = "Έλεγξε τη σύνθεση, τις παρουσίες και τα στατιστικά πριν συνεχίσεις."
                    } else {
                        warning = "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τον αγώνα."
                    }
                    return
                }
                #endif
                if reason == .denied, signedIn, method == "GET", screen == .report, path == reportGame?.path {
                    // A completed match may still lack final attendance. Do not retry under another role.
                    staffReview = nil
                    warning = "Η αναφορά δεν είναι διαθέσιμη για αυτόν τον αγώνα ή τον ρόλο σου."
                    return
                }
                if signedIn, method == "POST", screen == .report, path == reportGame?.path,
                   role == "management", reason != .expired, reason != .denied {
                    staffReview = nil
                    warning = reason == .changed ?
                        "Τα στοιχεία άλλαξαν. Ανανέωσε τις αναφορές και έλεγξε ξανά το σκορ." :
                        "Δεν επιβεβαιώθηκε το αποτέλεσμα. Ανανέωσε τις αναφορές."
                    return
                }
                if reason == .expired { clear() }
                else if signedIn && path == "/api/mobile/management/workspace" {
                    organization = nil
                    organizationFilter = nil
                    home()
                }
                else if signedIn && (reason == .denied || reason == .changed || screen == .checking) { show(.blocked) }
                warning = reason.explanation
            }
        }
    }
    func form(_ register: Bool = false) {
        code = ""; first = ""; last = ""; birthday = ""; handoff = nil
        show(register ? .register : .signIn)
    }
    var signInHint: String? {
        MemberForm.missing(phone:phone, registration:screen == .register, first:first, last:last, birthday:birthday)
    }
    func sms() {
        if let signInHint { warning = signInHint; return }
        let registration = screen == .register
        var body: Payload = ["phone":phone]
        if registration { body["first_name"] = first; body["last_name"] = last; body["birthday"] = birthday }
        handoff = nil
        send(MemberAPI.mobile + (registration ? "register-fan" : "request-otp"),"POST",body) { [self] r in
            guard !r["phone"].isEmpty else { throw ApiError.invalid }
            first = ""; last = ""; birthday = ""; phone = r["phone"]; code = ""
            show(.sms)
        }
    }
    func verify(_ selected: String? = nil) {
        guard MemberForm.codeReady(code) else {
            warning = "Συμπλήρωσε τον εξαψήφιο κωδικό."; return
        }
        var body: Payload = ["phone":phone,"code":code]
        if let selected { body["role"] = selected }
        let path = (Client.school ? MemberAPI.playerx + "auth/" : MemberAPI.mobile) + "verify-otp"
        send(path,"POST",body) { [self] r in
            if !Client.school && r.flag("multi_role") { show(.identities,r) }
            else { try accept(r,expected: Client.school ? "fan" : selected) }
        }
    }
    private func accept(_ response: Record, expected: String?) throws {
        let credential = response["token"], current = response["role"]
        guard !credential.isEmpty, expected == nil || expected == current,
              Client.school ? credential.hasPrefix("px1.") : Self.clubRoles[current] != nil
        else { throw ApiError.denied }
        try Vault.store(credential)
        code = ""; phone = ""; token = credential
        refresh()
    }
    func refresh() {
        forgetChoices()
        guard token != nil else { form(); return }
        show(.checking)
        send(Client.school ? MemberAPI.playerx + "auth/me" : MemberAPI.mobile + "me") { [self] r in
            let current = r["role"]
            guard Client.school ? ["fan","player"].contains(current) :
                    Self.clubRoles[current] != nil && r.flag("current_role_available") else {
                clear(); warning = "Ο λογαριασμός δεν είναι διαθέσιμος."; return
            }
            role = current; name = r["name"]
            identity = r[Client.school ? "identity_id" : "id"]
            guard !identity.isEmpty else { throw ApiError.denied }
            let displayCode = r["school_code"]
            schoolCode = Client.school && displayCode.range(of: #"^PX-[0-9A-F]{12}$"#,
                options: .regularExpression) != nil ? displayCode : ""
            available = r.options("available_roles").filter { Self.clubRoles[$0] != nil && $0 != current }
            organization = nil
            organizationFilter = nil
            if !Client.school && role == "management" {
                consent = nil
                send("/api/mobile/management/workspace") { [self] data in
                    organization = ClubWorkspace(data)
                    home()
                }
                return
            }
            if consent != nil && current == "player" { show(.consent) }
            else if consent != nil {
                home(); warning = "Η σύνδεση στο PlayerX απαιτεί ενεργό λογαριασμό παίκτη."
            } else { home() }
        }
    }
    func clear() {
        forgetChoices()
        revision += 1
        token = nil; Vault.clear()
        queued = nil; consent = nil; revisit = false; handoff = nil
        role = ""; name = ""; phone = ""; busy = false
        identity = ""; organization = nil; organizationFilter = nil; available = []
        schoolCode = ""
        form()
    }
    func logout() {
        forgetChoices()
        show(.checking)
        send(Client.school ? MemberAPI.playerx+"auth/logout" : MemberAPI.mobile+"training-session/logout","POST") { [self] _ in clear() }
    }
    private func open(_ raw: String) {
        guard Client.configured, let url = URL(string: raw) else { warning = ApiError.transport.explanation; return }
        UIApplication.shared.open(url,options: [.universalLinksOnly:true]) { [weak self] opened in
            if !opened { self?.warning = "Η άλλη εφαρμογή δεν είναι διαθέσιμη σε αυτή τη συσκευή." }
        }
    }
    func launchSchool() { open(Client.start) }
    func begin() {
        do { let next = try Handoff(); handoff = next; open(next.request) }
        catch { warning = ApiError.transport.explanation }
    }
    func route(_ url: URL) {
        start()
        guard Client.configured else { return }
        if busy { queued = url; return }
        do {
            if !Client.school {
                if url.absoluteString == Client.club + "/app/open" {
                    consent = nil
                    if token == nil { form() } else { refresh() }
                    return
                }
                consent = try Consent(url)
                if token == nil { form() } else { refresh() }
            } else if url.absoluteString == Client.start {
                if token == nil { form(); begin() } else { refresh() }
            } else {
                guard token == nil, let proof = handoff else { throw ApiError.denied }
                let body = try proof.exchange(url)
                handoff = nil
                send(MemberAPI.playerx+"auth/exchange","POST",body) { [self] r in try accept(r,expected:"player") }
            }
        } catch { warning = "Μη έγκυρη αίτηση. Ξεκίνησε ξανά από το PlayerX." }
    }
    func approve() {
        guard !Client.school, role == "player", let request = consent,
              let data = try? request.approve() else { home(); warning = "Η αίτηση έληξε."; return }
        consent = nil
        send(MemberAPI.mobile+"playerx/authorize","POST",data) { [self] r in
            let url = try request.destination(r)
            home(); open(url)
        }
    }
    func home() {
        consent = nil
        if external { subscription() }
        else {
            show(.home)
            #if PLAYER_X
            homePreview()
            #else
            glance()
            #endif
        }
    }

    enum PracticeTarget: Equatable {
        case track, next, position(MemberNavigation.Position)
        #if PLAYER_X
        case reviews(MemberNavigation.Position,Bool)
        case follow(MemberNavigation.Position,ReadingGuide.Follow)
        #endif
    }
    private func subscription(continuing destination: MemberNavigation.Route? = nil,
                              practice: PracticeTarget? = nil) {
        guard external, signedIn, !busy, !revisit else { return }
        let actor = identity
        show(.checking)
        send(MemberAPI.playerx+"subscription") { [self] r in
            guard actor == identity, external, signedIn, !revisit, screen == .checking else { return }
            show(.subscription,r)
            #if PLAYER_X
            if practice == nil && destination == nil && subscriptionActive { homePreview() }
            if let practice, subscriptionActive {
                openPractice(practice)
                return
            }
            #endif
            if let destination, subscriptionActive || destination == .updates { navigate(destination,verified:true) }
        }
    }

    var navigation: MemberNavigation {
        MemberNavigation(school:Client.school,role:role,agendaReady:agendaReady,
                         active:subscriptionActive,hasCode:!schoolCode.isEmpty)
    }
    var hasHeader: Bool {
        guard signedIn, !identity.isEmpty, !revisit, consent == nil else { return false }
        switch screen {
        case .signIn,.register,.sms,.identities,.consent,.checking,.blocked: return false
        default: return true
        }
    }
    /// Detail and confirmation views keep a contextual Back action, without tab shortcuts.
    var section: MemberNavigation.Route? {
        #if !PLAYER_X
        if visit != nil { return nil }
        #endif
        guard hasHeader, receiptData == nil, schoolReview == nil, matchTarget == nil,
              activeReplies == nil, alertDetail == nil, answers.isEmpty else { return nil }
        switch screen {
        case .home: return homePanel ? navigation.roleTab : .home
        case .subscription: return .home
        #if !PLAYER_X
        case .directory: return .messages
        case .polls: return .polls
        case .clubGroups: return .oversight
        case .coachRoster: return .players
        case .coachNotes,.clubAwards: return role == "parent" ? .children : .team
        #endif
        case .account: return .account
        case .calendar: return dayOnly ? .today : .calendar
        case .alerts: return .alerts
        case .finance: return .finance
        case .report: return role == "management" ? .oversight : .report
        case .announcements: return .news
        case .schoolNotices: return .updates
        case .enrollment,.unit: return .journey
        case .classes: return .classes
        case .lesson:
            if external { return .lesson }
            return role == "parent" ? .parents : nil
        #if PLAYER_X
        case .score where assessment != nil: return .journey
        case .progress: return .progress
        case .awards: return .awards
        case .reading(.waiting),.reading(.list): return .practice
        #endif
        default: return nil
        }
    }
    var canNavigate: Bool { section != nil && !busy && queued == nil }
    struct MenuSource: Identifiable {
        let id = UUID()
        fileprivate let page, request: Int
        let section: MemberNavigation.Route
    }
    func openMenu() -> MenuSource? {
        guard canNavigate, let section else { return nil }
        return MenuSource(page:menuPage,request:revision,section:section)
    }
    func acceptsMenu(_ source: MenuSource) -> Bool {
        canNavigate && source.page == menuPage && source.request == revision && source.section == section
    }
    func openTask(_ task: MemberNavigation.Quick,from source: MenuSource) {
        guard acceptsMenu(source), navigation.shortcuts.contains(task) else { return }
        switch task {
        case .pending:
            calendar(ClubAgenda.current(),familyChoice?.id ?? "",unanswered:true)
        case .unread:
            if screen != .alerts && screen != .home { show(.home) }
            alerts(0,unread:true)
        case .due,.receipts:
            let target = screen == .finance ? childFilter : familyChoice?.id
            if screen != .finance && screen != .home { show(.home) }
            finances(target,filter:task == .due ? .due : .receipts)
        case .position(let position):
            #if PLAYER_X
            if external { subscription(practice:.position(position)) }
            else {
                if screen != .home { show(.home) }
                readGuide(position.rawValue,startNext:false)
            }
            #else
            return
            #endif
        }
    }
    func navigate(_ destination: MemberNavigation.Route,verified: Bool = false) {
        guard canNavigate, navigation.menu.contains(destination), section != destination else { return }
        // No client-side subscription cache can authorize a different learning task.
        if external && !verified && [.journey,.practice,.lesson,.updates,.awards,.progress].contains(destination) {
            subscription(continuing:destination)
            return
        }
        // Open the same attendance detail from the calendar button, dock or menu.
        if destination == .report && screen == .calendar {
            attendanceReport(min(result["month"],ClubAgenda.current()))
            return
        }
        // Home-only API handlers keep their original ownership and screen checks.
        if !external && screen != .home && [.news,.alerts,.finance,.report,.parents,.practice].contains(destination) {
            show(.home)
        }
        switch destination {
        case .home: home()
        case .children,.team,.players,.oversight:
            guard destination == navigation.roleTab else { return }
            if screen != .home { home() }
            homePanel = true
            menuPage += 1
        case .messages:
            #if !PLAYER_X
            show(.directory)
            #else
            return
            #endif
        case .polls:
            #if !PLAYER_X
            show(.polls)
            loadPolls()
            #else
            return
            #endif
        case .more: return  // Presentation belongs to the dock.
        case .account: show(.account)
        case .calendar,.today:
            calendar(ClubAgenda.current(),role == "parent" ? familyChoice?.id ?? "" : "",today:destination == .today)
        case .finance: finances(familyChoice?.id)
        case .report: attendanceReport()
        case .news: announcements()
        case .alerts: alerts()
        case .parents,.lesson: article(.academy)
        case .playerX: launchSchool()
        case .journey: journey()
        case .classes: show(.classes)
        case .practice:
            #if PLAYER_X
            readingList()
            #else
            return
            #endif
        case .progress,.awards:
            #if PLAYER_X
            openProgress(destination)
            #else
            return
            #endif
        case .updates: schoolUpdates()
        }
    }

    enum ClassTask { case classroom, lesson, quiz }
    func openClass(_ owner: ClassroomOwner, _ task: ClassTask) {
        guard canNavigate, screen == .classes, owner.allowsClassroom(role) else { return }
        show(.home)
        switch task {
        case .classroom: classroom(owner)
        case .lesson: article(owner)
        case .quiz: weekly(owner)
        }
    }

    func back(discard: Bool = false) {
        guard hasHeader, !busy, queued == nil, receiptData == nil, answers.isEmpty || discard else { return }
        #if !PLAYER_X
        if visit != nil { exitVisit(); return }
        if screen == .report, reportGame != nil {
            loadReports(reportMonth,games:true,offset:gamesOffset)
            return
        }
        if screen == .coachRoster || screen == .coachNotes || screen == .clubAwards || (screen == .report && role == "management") {
            home()
            homePanel = true
            return
        }
        if screen == .directory, directoryLanding != nil, role == "management" {
            show(.clubGroups)
            return
        }
        #endif
        if schoolReview != nil { cancelSchoolReview(); return }
        if matchReview != nil { cancelReview(); return }
        if matchTarget != nil {
            #if PLAYER_X
            closeMatch()
            #else
            matchBack()
            #endif
            return
        }
        if activeReplies != nil { closeResponses(); return }
        if alertDetail != nil { closeAlert(); return }
        if screen == .announcements && fullNotice != nil { closeNotice(); return }
        if screen == .calendar && postgame != nil { postgame = nil; return }
        if screen == .report, let origin = reportOrigin, role == "coach", identity == origin.actor {
            calendar(origin.month,"",origin.offset,returning:true)
            return
        }
        if Client.school && role == "player" && [.classroom,.lesson,.weekly].contains(screen) {
            show(.classes)
            return
        }
        #if PLAYER_X
        if case .reading(let page) = screen {
            switch page {
            case .track:
                if reviewOrigin { schoolLink(.progress) } else { readingList() }
            case .tutor(let step),.feedback(let step,_,_),.video(let step): readingList(step.position)
            case .scan,.decide:
                if let previous = page.previousObservation { readingStep(previous) }
            default: home()
            }
            return
        }
        #endif
        home()
    }
    func selectRole(_ choice: String) {
        guard !Client.school, available.contains(choice) else { return }
        consent = nil
        send(MemberAPI.mobile+"switch-role","POST",["role":choice]) { [self] r in
            if r.flag("noop") { refresh() } else { try accept(r,expected:choice) }
        }
    }
    func selectOrganization(_ id: String) {
        guard role == "management", screen == .home, let current = organization,
              !current.combined, current.options.contains(id) else { return }
        send("/api/mobile/management/organization","POST",["organization_id":id]) { [self] r in
            guard let next = ClubWorkspace(r), next.owner == id else { throw ApiError.denied }
            organization = next
            organizationFilter = nil
            home()
        }
    }
    /// A slow calendar must never block the other home actions.
    func glance() { glance(confirmed:nil) }
    private func glance(confirmed: Record?) {
        summarySequence += 1
        summaryTask?.cancel()
        badgeTask?.cancel()
        homeUnread = 0
        homeAgenda = nil
        homeCounts = nil
        homeReadFailed = false
        dailySummary = "Έλεγχος προγράμματος…"
        let preference = role == "parent" ? familyChoice : nil
        let childID = preference?.id ?? ""
        guard screen == .home, agendaReady, !revisit, let token, !identity.isEmpty,
              let path = ClubAgenda.path(role,month:ClubAgenda.current(),child:childID,offset:0) else { return }
        let sequence = summarySequence, actor = identity, viewer = role
        let scope = organization, filter = organizationFilter, day = ClubDay.today()
        let current = { [weak self] in
            guard let self else { return false }
            return self.screen == .home && self.summarySequence == sequence && !self.revisit &&
                self.identity == actor && self.role == viewer && self.token == token &&
                self.organization == scope && self.organizationFilter == filter
        }
        // A filtered workspace cannot use a combined unread total.
        if filter == nil {
            badgeTask = Task { [weak self] in
                guard let self,
                      let page = try? await transport.send("/api/mobile/app/notifications?offset=0","GET",nil,token),
                      current(), ClubDay.today() == day, !Task.isCancelled,
                      let inbox = ClubDay.Inbox(page,offset:0,role:viewer,scope:scope,filter:nil), inbox.enabled
                else { return }
                homeUnread = inbox.unread
            }
        }
        summaryTask = Task { [weak self] in
            guard let self else { return }
            do {
                let page: Record
                if let confirmed { page = confirmed }
                else { page = try await transport.send(path,"GET",nil,token) }
                guard current(), !Task.isCancelled else { return }
                guard day == ClubDay.today() else { glance(); return }
                guard ClubAgenda.accepts(page,role:viewer,identity:actor,workspace:scope,month:String(day.prefix(7)),child:childID),
                      preference == nil || preference?.organization == page["organization_id"]
                else { throw ApiError.denied }
                let visible = page.rows("items").filter { filter == nil || $0["organization_id"] == filter }
                let today = visible.filter { ClubDay.onDay($0,day) }
                let active = today.filter { !$0.flag("is_cancelled") }
                let pending = ClubAgenda.unanswered(visible,role:viewer,selected:page["selected_player_id"])
                var lines = [String]()
                let family = viewer == "parent" ? MemberNavigation.Family(page.values,expected:preference) : nil
                guard viewer != "parent" || family != nil else { throw ApiError.denied }
                let partial = !(page.values["next_offset"] is NSNull)
                if partial { lines.append("Στοιχεία πρώτης σελίδας") }
                if !active.isEmpty {
                    lines.append("Σήμερα · \(active.count) "+(active.count == 1 ? "δραστηριότητα" : "δραστηριότητες"))
                } else if !partial { lines.append("Δεν υπάρχει ενεργή δραστηριότητα σήμερα.") }
                if today.count > active.count { lines.append("Ακυρώσεις σήμερα · \(today.count-active.count)") }
                let upcoming = ClubDay.upcoming(visible)
                var calendar = Calendar(identifier:.gregorian)
                calendar.timeZone = TimeZone(identifier:"Asia/Nicosia")!
                let midnight = calendar.dateInterval(of:.day,for:Date())!.end
                // Bind the schedule and fee shortcuts to the same validated projection.
                if let family, familyChoice != family.current?.child {
                    familyChoice = family.current?.child
                    menuPage += 1
                }
                let goalTarget = ClubDay.GoalTarget(page,role:viewer,actor:actor)
                homeAgenda = HomeAgenda(day:day,selected:page["selected_player_id"],family:family,
                                        goalTarget:goalTarget,sequence:sequence,pending:pending.count,
                                        next:upcoming?.item,expires:min(midnight,upcoming?.start ?? midnight),
                                        items:visible,partial:partial,owner:page["organization_id"])
                dailySummary = lines.joined(separator:"\n")
                // Only publish complete counts, from the exact event in this workspace.
                if viewer == "coach", let item = upcoming?.item, let target = responseTarget(item),
                   let data = try? await transport.send(target.path,"GET",nil,token),
                   current(), !Task.isCancelled, homeAgenda?.sequence == sequence,
                   let replies = ClubAgenda.Replies(data,target:target), replies.next == nil {
                    homeCounts = replies.names.mapValues { $0.count }
                }
            } catch {
                if current() && !Task.isCancelled {
                    homeReadFailed = true
                    dailySummary = "Δεν επιβεβαιώθηκε το πρόγραμμα. Δοκίμασε ξανά."
                }
            }
        }
    }

    private func clubRequest(_ path: String,_ method: String = "GET",_ body: Payload? = nil,
                             then: @escaping (Record) throws -> Void) {
        guard agendaReady, signedIn, !identity.isEmpty, !revisit, !busy else { return }
        let origin = screen, key = agendaRevision, actor = identity, viewer = role
        let scope = organization, filter = organizationFilter
        send(path,method,body) { [self] data in
            guard screen == origin, agendaRevision == key, agendaReady, signedIn, !revisit,
                  actor == identity, viewer == role, scope == organization, filter == organizationFilter else { return }
            try then(data)
        }
    }

    #if !PLAYER_X
    func openKit() {
        guard screen == .home, canNavigate, agendaReady, ["player","parent"].contains(role) else { return }
        show(.kit)
    }

    func roster(sequence: Int,team: Record? = nil,then: @escaping ([Record]) -> Void) {
        guard screen == .home, homePanel, let card = homeAgenda, card.sequence == sequence,
              role == "player", canNavigate else { return }
        var path = "/api/mobile/player/teams"
        if let team {
            let id = team["id"], kind = team["kind"]
            guard ["team","academy_group"].contains(kind), !id.isEmpty, id.utf16.count <= 128,
                  id != ".", !id.contains(".."), !id.contains("/"), !id.contains("\\"),
                  let segment = id.addingPercentEncoding(withAllowedCharacters:.alphanumerics) else { return }
            path += "/"+kind+"/"+segment
        }
        clubRequest(path) { [self] data in
            guard screen == .home, homePanel, homeAgenda?.sequence == sequence else { return }
            guard !card.selected.isEmpty, data["identity_id"] == identity,
                  data["player_id"] == card.selected, data["organization_id"] == card.owner,
                  ClubAgenda.owners[card.owner] != nil else { throw ApiError.changed }
            if let team {
                guard let returned = data.nested("team"), returned["kind"] == team["kind"],
                      returned["id"] == team["id"] else { throw ApiError.changed }
            }
            let key = team == nil ? "teams" : "roster"
            guard let records = data.values[key] as? [Payload], records.count <= 5000 else { throw ApiError.invalid }
            let rows = records.map(Record.init)
            guard rows.allSatisfy({ row in
                !row["id"].isEmpty && !row["name"].isEmpty &&
                (team != nil || ["team","academy_group"].contains(row["kind"]))
            }) else { throw ApiError.invalid }
            then(rows)
        }
    }

    // The local team filter can narrow the current management workspace only.
    var managedClubs: [String] {
        guard role == "management", signedIn, agendaReady, !revisit, let organization else { return [] }
        return ["lefteria_fc_academy","lefteria_fc"].filter {
            organization.allows($0) && (organizationFilter == nil || organizationFilter == $0)
        }
    }

    func openTeams() {
        guard canNavigate, !managedClubs.isEmpty, screen == .home || screen == .clubGroups else { return }
        show(.clubGroups)
    }

    func loadTeams(_ then: @escaping ([ClubChat.Room]) -> Void) {
        guard canNavigate, screen == .clubGroups, !managedClubs.isEmpty else { return }
        clubRequest(ClubChat.groups) { [self] data in
            let rooms = try ClubChat.rooms(data) { managedClubs.contains($0) }
            then(rooms)
        }
    }

    func openTeamChat(_ room: ClubChat.Room) {
        guard managedClubs.contains(room.owner), navigation.tabs.contains(.messages) else { return }
        loadTeams { [self] rooms in
            guard let fresh = rooms.first(where:{ $0.id == room.id && $0.name == room.name }) else {
                warning = "Η ομάδα άλλαξε. Ανανέωσε τη λίστα."
                return
            }
            show(.directory)
            directoryLanding = fresh
        }
    }

    @Published private(set) var pollOwners: [String] = []
    @Published private(set) var pollOwner = ""
    @Published private(set) var ballots: [ClubPolls.Poll]?
    @Published private(set) var pollRevision = 0
    @Published private(set) var pollMessage = ""

    private func clearBallots() {
        pollRevision += 1
        pollOwners = []
        pollOwner = ""
        ballots = nil
        pollMessage = ""
    }

    private func scopesForPolls(_ then: @escaping ([String]) throws -> Void) {
        guard screen == .polls, canNavigate, agendaReady else { return }
        if role == "management" {
            do { try then(managedClubs) } catch { warning = ApiError.changed.explanation }
        } else if role == "coach" {
            clubRequest(ClubChat.groups) { data in
                let rooms = try ClubChat.rooms(data) { _ in true }
                let owners = Set(rooms.map(\.owner))
                try then(["lefteria_fc_academy","lefteria_fc"].filter { owners.contains($0) })
            }
        } else if role == "parent" || role == "player" {
            let child = familyChoice?.id ?? "", month = ClubAgenda.current()
            guard let path = ClubAgenda.path(role,month:month,child:child,offset:0) else { return }
            clubRequest(path) { [self] data in
                guard ClubAgenda.accepts(data,role:role,identity:identity,workspace:organization,
                                        month:month,child:child),
                      role != "parent" || MemberNavigation.Family(data.values,expected:familyChoice) != nil
                else { throw ApiError.changed }
                let owner = data["organization_id"]
                try then(ClubAgenda.owners[owner] == nil ? [] : [owner])
            }
        }
    }

    func loadPolls(_ preferred: String? = nil) {
        guard screen == .polls, canNavigate, agendaReady else { return }
        let requested = preferred ?? pollOwner
        clearBallots()
        let revision = pollRevision
        scopesForPolls { [self] owners in
            guard screen == .polls, revision == pollRevision else { return }
            guard let first = owners.first else { ballots = []; return }
            let owner = owners.contains(requested) ? requested : first
            guard let path = ClubPolls.listPath(owner) else { throw ApiError.changed }
            pollOwners = owners
            pollOwner = owner
            clubRequest(path) { [self] data in
                guard revision == pollRevision, owner == pollOwner else { return }
                ballots = try ClubPolls.page(data,owner:owner,role:role,now:Date())
            }
        }
    }

    func confirmVote(_ shown: ClubPolls.Poll,picks: Set<UUID>,revision: Int) {
        guard screen == .polls, canNavigate, revision == pollRevision, pollOwner == shown.owner,
              let source = ballots?.first(where:{ $0.id == shown.id }),
              shown.sameQuestion(source), source.previous == shown.previous,
              let path = ClubPolls.listPath(shown.owner) else { return }
        // Retire controls before any request. An uncertain reply can only be checked by reading.
        ballots = nil
        pollMessage = "Αν η σύνδεση διακοπεί, έλεγξε πρώτα την καταχωρισμένη ψήφο σου."
        pollRevision += 1
        let attempt = pollRevision
        scopesForPolls { [self] owners in
            guard screen == .polls, attempt == pollRevision else { return }
            guard owners.contains(shown.owner) else { loadPolls(); return }
            pollOwners = owners
            clubRequest(path) { [self] data in
                guard attempt == pollRevision, shown.owner == pollOwner else { return }
                let now = Date()
                var latest = try ClubPolls.page(data,owner:shown.owner,role:role,now:now)
                guard let position = latest.firstIndex(where:{ $0.id == shown.id }),
                      shown.canSubmit(latest[position],picks,at:now),
                      let choices = shown.command(picks,at:now) else {
                    ballots = latest
                    pollMessage = "Η δημοσκόπηση ή η ψήφος άλλαξε. Έλεγξε ξανά τις επιλογές."
                    return
                }
                clubRequest(shown.votePath,"POST",["option_ids":choices]) { [self] reply in
                    guard attempt == pollRevision, shown.owner == pollOwner else { return }
                    let received = try ClubPolls.read(reply.values,owner:shown.owner,role:role)
                    guard shown.sameQuestion(received), received.previous == picks else {
                        pollMessage = "Δεν επιβεβαιώθηκε το αποτέλεσμα. Έλεγξε την καταχωρισμένη ψήφο."
                        return
                    }
                    latest[position] = received
                    ballots = latest
                    pollMessage = "Η ψήφος σου καταχωρίστηκε."
                }
            }
        }
    }


    private(set) var directoryLanding: ClubChat.Room?
    var directoryActor: String? { directoryIdentity == nil ? nil : identity }
    var directoryIdentity: String? {
        guard screen == .directory, agendaReady, signedIn, !identity.isEmpty, !revisit else { return nil }
        let scopes = organization?.options.sorted().joined(separator:",") ?? ""
        let parts: [String] = [identity,role,organization?.owner ?? "",scopes,organizationFilter ?? "",String(menuPage)]
        return parts.joined(separator:"|")
    }

    func directoryOwner(_ owner: String) -> Bool {
        guard directoryIdentity != nil, ClubAgenda.owners[owner] != nil else { return false }
        return role != "management" || (organization?.allows(owner) == true &&
            (organizationFilter == nil || organizationFilter == owner))
    }

    func directoryRequest(_ path: String, body: Payload? = nil, then: @escaping (Record) throws -> Void) {
        let root = "/api/mobile/chat/groups"
        guard let actor = directoryIdentity,
              path == root || path.hasPrefix(root+"/") || path.hasPrefix("/api/mobile/private/"),
              !path.contains(".."), !path.contains("#") else { return }
        clubRequest(path,body == nil ? "GET" : "POST",body) { [self] data in
            guard directoryIdentity == actor else { return }
            try then(data)
        }
    }
    #endif

    func reviewSchoolUpdates() {
        guard screen == .schoolNotices, external, signedIn, !busy, !revisit,
              let review = schoolInbox?.review(actor:identity,code:schoolCode,topic:schoolTopic,query:inboxQuery)
        else { return }
        schoolReview = review
        agendaRevision += 1
    }
    func cancelSchoolReview() {
        schoolReview = nil
        agendaRevision += 1
    }
    func schoolUpdates(mark: Bool = false) {
        guard external, signedIn, !identity.isEmpty, !schoolCode.isEmpty, !busy, !revisit,
              screen == .subscription || screen == .schoolNotices else { return }
        let expected = schoolCode, actor = identity
        var through: Int64 = 0
        if mark {
            guard screen == .schoolNotices, let page = schoolInbox, let review = schoolReview,
                  review.matches(page,actor:actor,code:expected,topic:schoolTopic,query:inboxQuery)
            else { return }
            through = review.through
        }
        let limit = through
        let body: Payload? = mark ? ["action":"seen", "through":limit] : nil
        show(.schoolNotices)
        send(MemberAPI.playerx+"subscription/center",mark ? "POST" : "GET",body) { [self] response in
            guard screen == .schoolNotices, external, signedIn, !revisit,
                  actor == identity, schoolCode == expected else { return }
            guard let page = SchoolNotices(response.values,code:expected,through:limit)
            else { throw ApiError.transport }
            schoolInbox = page
        }
    }

    func alerts(_ offset: Int = 0,unread: Bool = false) {
        guard (screen == .home || screen == .alerts), !busy, (0...100000).contains(offset), offset % 30 == 0 else { return }
        show(.alerts)
        inboxOffset = offset
        if unread { unreadOnly = true; inboxQuery = "" }
        clubRequest("/api/mobile/app/notifications?offset=\(offset)") { [self] response in
            guard let page = ClubDay.Inbox(response,offset:offset,role:role,scope:organization,filter:organizationFilter)
            else { throw ApiError.denied }
            inbox = page
            agendaRevision += 1
        }
    }
    func openAlert(_ item: ClubAnnouncements.Notice) {
        guard screen == .alerts, !busy, item.alert, inbox?.visible.contains(item) == true else { return }
        alertDetail = nil
        clubRequest(item.path) { [self] response in
            guard inbox?.visible.contains(item) == true, let body = item.fullText(response) else { throw ApiError.denied }
            alertDetail = (item,body)
            agendaRevision += 1
        }
    }
    func markSeen() {
        guard screen == .alerts, !busy, let item = alertDetail?.item, let inbox,
              item.alert, inbox.visible.contains(item), inbox.unseen.contains(item.id) else { return }
        alertDetail = nil
        clubRequest(item.seenPath,"POST") { [self] reply in
            guard reply["announcement_id"] == item.id, ClubAgenda.boolean(reply.values["seen"]) == true
            else { throw ApiError.changed }
            alerts(inbox.offset)
        }
    }
    func closeAlert() {
        guard screen == .alerts, !busy else { return }
        alertDetail = nil
        agendaRevision += 1
    }
    #if !PLAYER_X
    var coachActor: String? {
        guard screen == .coachRoster, role == "coach", signedIn, !revisit,
              agendaReady, !identity.isEmpty else { return nil }
        return identity
    }
    func openCoachRoster(sequence: Int) {
        guard role == "coach", screen == .home, homePanel, homeAgenda?.sequence == sequence,
              canNavigate, agendaReady else { return }
        show(.coachRoster)
    }
    func coachRequest(_ path: String,body: Payload? = nil,then: @escaping (Record) throws -> Void) {
        guard let actor = coachActor, canNavigate, ClubCoachFeedback.allowed(path,write:body != nil) else { return }
        clubRequest(path,body == nil ? "GET" : "POST",body) { [self] data in
            guard actor == coachActor else { return }
            try then(data)
        }
    }

    struct NoteTarget {
        let actor,role,player,owner,name: String
    }
    @Published private(set) var notesTarget: NoteTarget?
    @Published private(set) var coachNotes: [ClubReports.Note]?
    private(set) var notesOffset = 0

    @Published private(set) var awardTarget: NoteTarget?
    @Published private(set) var clubAwards: ClubAwards?
    private(set) var awardOffset = 0

    func openPlayerDetail(sequence: Int,awards: Bool) {
        guard screen == .home, homePanel, !revisit, canNavigate, agendaReady,
              role == "parent" || role == "player", let card = homeAgenda, card.sequence == sequence,
              !card.selected.isEmpty, ClubAgenda.owners[card.owner] != nil else { return }
        let profile = card.family?.current
        if role == "parent" {
            guard let profile, profile.id == card.selected, profile.child == familyChoice,
                  profile.child.organization == card.owner else { return }
        }
        let target = NoteTarget(actor:identity,role:role,player:card.selected,owner:card.owner,
                                name:profile?.label ?? name)
        if awards {
            show(.clubAwards)
            awardTarget = target
            loadAwards(0)
            return
        }
        show(.coachNotes)
        notesTarget = target
        loadCoachingNotes(0)
    }

    func acknowledgeAwards(_ page: ClubAwards) {
        guard role == "player", clubAwards?.id == page.id, !page.notices.isEmpty else { return }
        loadAwards(0,acknowledging:page)
    }

    func loadAwards(_ offset: Int,acknowledging: ClubAwards? = nil) {
        guard screen == .clubAwards, canNavigate, !revisit, let target = awardTarget,
              identity == target.actor, role == target.role, let path = ClubAwards.path(offset),
              acknowledging == nil || (role == "player" && clubAwards?.id == acknowledging?.id)
        else { return }
        clubAwards = nil
        awardOffset = offset
        agendaRevision += 1
        verifyProfile(target) { [self] in
            clubRequest(path) { [self] page in
                guard screen == .clubAwards, identity == target.actor, role == target.role,
                      role != "parent" || familyChoice == MemberNavigation.Child(target.player,target.owner)
                else { throw ApiError.changed }
                let fresh = try ClubAwards(actor:identity,role:role,player:target.player,owner:target.owner,
                                           offset:offset,page:page)
                guard let acknowledging else { clubAwards = fresh; return }
                let body = try acknowledging.acknowledge(fresh)
                clubRequest(ClubAwards.base+"/acknowledge","POST",body) { [self] reply in
                    guard fresh.accepts(reply) else { throw ApiError.transport }
                    loadAwards(0)
                }
            }
        }
    }

    private func verifyProfile(_ target: NoteTarget,then: @escaping () -> Void) {
        let month = ClubAgenda.current(), child = role == "parent" ? target.player : ""
        guard let calendar = ClubAgenda.path(role,month:month,child:child,offset:0) else { return }
        clubRequest(calendar) { [self] page in
            guard ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,month:month,child:child),
                  target.player == page["selected_player_id"], target.owner == page["organization_id"]
            else { throw ApiError.changed }
            if role == "parent" {
                guard let choice = familyChoice, choice.id == target.player, choice.organization == target.owner,
                      let active = MemberNavigation.Family(page.values,expected:choice)?.current,
                      active.label == target.name else { throw ApiError.changed }
            }
            then()
        }
    }

    func loadCoachingNotes(_ offset: Int) {
        guard screen == .coachNotes, canNavigate, !revisit, let target = notesTarget,
              identity == target.actor, role == target.role,
              let path = ClubReports.notesPath(role,player:target.player,owner:target.owner,offset:offset)
        else { return }
        coachNotes = nil
        notesOffset = offset
        verifyProfile(target) { [self] in
            clubRequest(path) { [self] data in
                guard role != "parent" || familyChoice == MemberNavigation.Child(target.player,target.owner)
                else { throw ApiError.changed }
                coachNotes = try ClubReports.notes(data,role:role,player:target.player,owner:target.owner,offset:offset)
            }
        }
    }
    #endif

    @Published private(set) var reportGames: [ClubReports.Game]?
    @Published private(set) var reportGame: ClubReports.Game?
    @Published private(set) var staffReview: ClubReports.Review?
    private(set) var gamesOffset = 0
    private(set) var gamesNext: Int?
    private(set) var gamesMode = false

    func attendanceReport(_ month: String = ClubAgenda.current()) {
        loadReports(month,games:false)
    }

    func loadReports(_ month: String,games: Bool,offset: Int = 0,focus: ClubReports.Game? = nil) {
        guard agendaReady, canNavigate, !revisit, ClubAgenda.month(month) == month, month <= ClubAgenda.current(),
              [.home,.calendar,.report].contains(screen), role == "coach" || (games && role == "management"),
              (0...100000).contains(offset), offset % 200 == 0, games || offset == 0 else { return }
        let origin = screen == .calendar ?
            ReportOrigin(actor:identity,month:result["month"],query:calendarQuery,offset:pageOffset,
                         pin:pinnedDay,today:dayOnly,kind:calendarKind) : reportOrigin
        show(.report)
        reportMonth = month
        reportOrigin = origin
        gamesMode = games
        gamesOffset = offset
        if games {
            readGames { [self] list,next in
                gamesNext = next
                reportGames = list
                if let focus, list.contains(focus) { inspectGame(focus) }
            }
        } else {
            clubRequest("/api/mobile/coach/attendance/stats?month="+month) { [self] data in
                guard let summary = ClubDay.Report(data,role:role,month:month) else { throw ApiError.denied }
                report = summary
            }
        }
    }

    private func readGames(_ then: @escaping ([ClubReports.Game],Int?) -> Void) {
        let month = reportMonth, offset = gamesOffset
        guard screen == .report, gamesMode, role == "coach" || role == "management",
              let path = ClubAgenda.path(role,month:month,child:"",offset:offset) else { return }
        clubRequest(path) { [self] page in
            guard ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,month:month,child:"")
            else { throw ApiError.denied }
            let games = try ClubReports.games(page.rows("items"),month:month,role:role,scope:organization,
                                              filter:organizationFilter)
            try then(games,ClubReports.next(page,offset:offset))
        }
    }

    func inspectGame(_ selected: ClubReports.Game) {
        guard screen == .report, gamesMode, canNavigate, !revisit,
              reportGames?.contains(selected) == true else { return }
        staffReview = nil
        reportGame = selected
        readReport(selected) { [self] review in staffReview = review }
    }

    private func readReport(_ selected: ClubReports.Game,then: @escaping (ClubReports.Review) -> Void) {
        readGames { [self] fresh,next in
            gamesNext = next
            reportGames = fresh
            guard fresh.contains(selected) else {
                reportGame = nil
                warning = "Ο αγώνας άλλαξε. Έλεγξε ξανά τη λίστα."
                return
            }
            clubRequest(selected.path) { [self] data in
                guard reportGame == selected else { return }
                try then(ClubReports.read(data,game:selected))
            }
        }
    }

    #if !PLAYER_X
    var reportActor: String? {
        guard screen == .report, gamesMode, signedIn, !revisit, queued == nil, !identity.isEmpty,
              role == "management", agendaReady, let game = reportGame,
              organization?.allows(game.owner) == true, organizationFilter == nil || organizationFilter == game.owner
        else { return nil }
        return identity
    }

    func openWindow(_ shown: ClubReports.Review,time: String,proposal: ClubReports.Window) {
        let actor = identity, viewer = role, filter = organizationFilter, game = shown.game
        guard screen == .report, gamesMode, signedIn, !revisit, canNavigate, agendaReady,
              !actor.isEmpty, viewer == "coach" || reportActor == actor, reportGame == game,
              staffReview?.snapshot == shown.snapshot, shown.unopened(), let start = proposal.finished,
              ClubReports.Window.propose(day:game.day,time:time) == proposal else { return }
        staffReview = nil
        readReport(game) { [self] fresh in
            guard shown.host == fresh.host, fresh.unopened() else {
                warning = "Το χρονικό όριο άλλαξε. Ανανέωσε τις αναφορές."
                return
            }
            let base = String(game.path.dropLast("matchday/staff".count))
            clubRequest(base+"workspace") { [self] raw in
                guard canNavigate, agendaReady, actor == identity, role == viewer, filter == organizationFilter,
                      reportGame == game, let sheet = ClubMatch(raw,id:game.id,owner:game.owner,date:game.day,role:role),
                      sheet.host == shown.host, sheet.completed, sheet.confirmed, !sheet.stale, !sheet.present.isEmpty,
                      ClubReports.Window.propose(day:game.day,time:time) == proposal else {
                    warning = "Έλεγξε ξανά την ώρα λήξης και τις παρουσίες του αγώνα."
                    return
                }
                clubRequest(base+"matchday/open","POST",["finished_at":ISO8601DateFormatter().string(from:start)]) { [self] reply in
                    guard reportGame == game, proposal.accepts(reply,game:game) else { throw ApiError.transport }
                    inspectGame(game)
                }
            }
        }
    }

    /// Keep a potentially stale decision off screen during revalidation and after any lost reply.
    func decideReport(_ decision: ClubReports.Decision) {
        guard canNavigate, let actor = reportActor, let game = reportGame, staffReview != nil,
              decision.begin(as:actor,filter:organizationFilter,game:game) else { return }
        staffReview = nil
        readReport(game) { [self] fresh in
            guard actor == reportActor, canNavigate else { return }
            let body: Payload
            do {
                body = try decision.claim(as:reportActor,filter:organizationFilter,fresh:fresh)
            } catch {
                warning = "Η αναφορά άλλαξε. Ανανέωσε τη λίστα και έλεγξε ξανά τα στοιχεία."
                return
            }
            clubRequest(game.path,"POST",body) { [self] reply in
                guard actor == reportActor, reportGame == game else { return }
                let receipt = try ClubReports.read(reply,game:game)
                guard decision.accept(as:reportActor,filter:organizationFilter,receipt:receipt) else {
                    throw ApiError.transport
                }
                staffReview = receipt
                warning = decision.approve ? "Η αναφορά εγκρίθηκε." : "Η αναφορά απορρίφθηκε."
            }
        }
    }
    #endif

    private func ownsGoals(_ target: ClubDay.GoalTarget) -> Bool {
        guard !Client.school, agendaReady, signedIn, !revisit, queued == nil,
              identity == target.actor, role == target.role else { return false }
        return role == "player" || (role == "parent" && familyChoice?.academy == true && familyChoice?.id == target.player)
    }

    func openGoals(sequence: Int) {
        guard screen == .home, canNavigate, let card = homeAgenda, card.sequence == sequence,
              let target = card.goalTarget, card.selected == target.player, ownsGoals(target) else { return }
        guard card.day == ClubDay.today() else { glance(); return }
        show(.goals)
        goalTarget = target
        refreshGoals()
    }

    func refreshGoals() {
        guard screen == .goals, !busy, let target = goalTarget, ownsGoals(target), let token else { return }
        goals = nil
        // clubRequest also checks generation, role, actor, screen and workspace after the read.
        clubRequest(target.path) { [self] response in
            guard screen == .goals, self.token == token, goalTarget == target, ownsGoals(target),
                  UIApplication.shared.applicationState == .active else { return }
            guard let verified = target.goals(response) else {
                warning = "Δεν επιβεβαιώθηκαν οι αθλητικοί στόχοι."
                return
            }
            goals = verified
        }
    }

    func finances(_ selected: String?,filter: ClubFinance.Filter? = nil) {
        guard role == "parent", agendaReady, !busy, screen == .home || screen == .finance else { return }
        let requested = filter ?? (screen == .finance ? feeFilter : .all)
        show(.finance)
        feeFilter = requested
        // Keep a failed request's target distinct from an explicit family-wide choice.
        childFilter = selected
        if let selected, let familyChoice, selected == familyChoice.id, !familyChoice.academy {
            feeChoiceUnavailable = true
            return
        }
        clubRequest(ClubFinance.familyPath) { [self] family in
            guard let children = ClubFinance.family(family,role:role) else { throw ApiError.denied }
            if let selected, !children.contains(where:{ $0.id == selected }) {
                feeChoiceUnavailable = true
                return
            }
            clubRequest(ClubFinance.feesPath) { [self] data in
                guard let verified = ClubFinance(data,role:role,family:children) else { throw ApiError.denied }
                wallet = verified
                // The family-wide wallet is a filter, not a calendar child change.
                if let selected { familyChoice = MemberNavigation.Child(selected,"lefteria_fc_academy") }
                agendaRevision += 1
            }
        }
    }
    func dismissPDF() { receiptData = nil }
    func receipt(_ fee: ClubFinance.Fee) {
        guard !busy, !revisit, let token, screen == .finance, role == "parent", agendaReady,
              wallet?.allows(fee,childFilter) == true, let path = fee.receipt else { return }
        let actor = identity, child = childFilter
        busy = true
        receiptData = nil
        warning = ""
        revision += 1
        let key = revision
        Task {
            defer {
                if !busy && revisit && UIApplication.shared.applicationState == .active { resume() }
                if !busy, let url = queued { queued = nil; route(url) }
            }
            do {
                let bytes = try await transport.receipt(path,token)
                guard key == revision else { return }
                busy = false
                guard screen == .finance, !revisit, self.token == token, role == "parent", identity == actor,
                      child == childFilter, wallet?.allows(fee,child) == true, queued == nil else { return }
                receiptData = bytes
            } catch {
                guard key == revision else { return }
                busy = false
                if (error as? ApiError) == .expired { clear() }
                else if (error as? ApiError) == .denied { show(.blocked) }
                warning = "Η λήψη της απόδειξης δεν ολοκληρώθηκε."
            }
        }
    }

    #if !PLAYER_X
    struct FieldVisit: Identifiable {
        let id = UUID()
        let event: Record
        let actor,role,player,path: String
        let sheet: ClubMatch?
        var training: Bool { event["kind"] == "training" }
        var title: String { event["title"] }
        var today: Bool { event["date"] == ClubDay.today() }
        var watchPath: String { path + (training ? "training-watch" : "rotation-watch") }

        func matches(_ row: Record) -> Bool {
            ClubAgenda.boolean(row.values["is_cancelled"]) == false &&
                !["cancelled","canceled","postponed","abandoned"].contains(row["status"].lowercased()) &&
                ["id","kind","organization_id","title","date","end_date","start_time","status"]
                    .allSatisfy { event[$0] == row[$0] }
        }
        func participant(_ raw: Record) -> ClubParticipation? {
            ClubParticipation(actor:actor,role:role,match:event["id"],owner:event["organization_id"],
                              player:player,date:event["date"],page:raw)
        }
    }

    @Published private(set) var visit: FieldVisit?
    @Published private(set) var participation: ClubParticipation?
    @Published private(set) var workout: ClubTraining?
    @Published private(set) var watchLink: ClubTraining.Watch?
    @Published private(set) var linking = false
    private(set) var pairingAllowed = false

    private func clearVisit() {
        visit = nil
        participation = nil
        workout = nil
        watchLink = nil
        linking = false
        pairingAllowed = false
        postgame = nil
    }
    private func exitVisit() {
        if linking, let item = visit, item.training {
            linking = false
            reloadVisit()
            return
        }
        clearVisit()
        warning = ""
        agendaRevision += 1
    }
    func canTrain(_ event: Record) -> Bool {
        role == "coach" && event["organization_id"] == "lefteria_fc_academy" &&
            event["kind"] == "training" && event["date"] == ClubDay.today() &&
            !["postponed","abandoned","cancelled","canceled"].contains(event["status"].lowercased()) &&
            responseTarget(event) != nil
    }

    func openVisit(_ event: Record) {
        guard screen == .calendar, canNavigate, !revisit, activeReplies == nil,
              result["identity_id"] == identity, result["role"] == role,
              let original = calendarItems.first(where:{ $0["id"] == event["id"] &&
                  $0["kind"] == event["kind"] && $0["organization_id"] == event["organization_id"] })
        else { return }
        let player = result["selected_player_id"]
        let base: String
        if canTrain(original), let target = responseTarget(original) {
            base = String(target.path.dropLast("responses?offset=0".count))
        } else if let path = ClubDay.recapPath(original,role:role,player:player),
                  original["organization_id"] == result["organization_id"] {
            base = String(path.dropLast("matchday".count))
        } else { return }
        let next = FieldVisit(event:original,actor:identity,role:role,player:player,path:base,sheet:nil)
        guard next.matches(event) else { return }
        clearVisit()
        visit = next
        reloadVisit()
    }
    func openMatchWatch() {
        guard !busy, matchActor != nil, let sheet = match, ClubRotation.eligible(sheet),
              matchPanel == .overview, let target = matchTarget, let path = ClubMatch.path(target),
              let row = calendarItems.first(where:{ responseTarget($0) == target }) else { return }
        clearVisit()
        visit = FieldVisit(event:row,actor:identity,role:role,player:"",
                           path:String(path.dropLast("workspace".count)),sheet:sheet)
        openWatch()
    }
    private func currentVisit(_ item: FieldVisit) -> Bool {
        guard screen == .calendar, signedIn, !revisit, queued == nil, !identity.isEmpty,
              visit?.id == item.id, identity == item.actor, role == item.role, result["role"] == role,
              result["identity_id"] == identity, result["selected_player_id"] == item.player,
              calendarItems.contains(where:item.matches) else { return false }
        if item.training { return canTrain(item.event) }
        if let sheet = item.sheet { return matchActor == item.actor && match?.sameSheet(sheet) == true }
        return !item.player.isEmpty && (role == "player" ||
            (role == "parent" && familyChoice?.id == item.player && familyChoice?.organization == item.event["organization_id"]))
    }
    private func verifyVisit(_ item: FieldVisit,_ then: @escaping () throws -> Void) {
        guard currentVisit(item), !busy else { return }
        if let sheet = item.sheet, let target = matchTarget {
            freshMatch(target,before:sheet) { [self] _,_ in if currentVisit(item) { try then() } }
            return
        }
        let month = result["month"]
        guard let path = ClubAgenda.path(role,month:month,child:item.player,offset:pageOffset) else { return }
        clubRequest(path) { [self] page in
            guard currentVisit(item),
                  ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,month:month,child:item.player),
                  page["selected_player_id"] == item.player,
                  item.training || page["organization_id"] == item.event["organization_id"],
                  page.rows("items").filter(item.matches).count == 1 else {
                warning = "Η δραστηριότητα άλλαξε. Έλεγξε ξανά το πρόγραμμα."
                return
            }
            try then()
        }
    }
    func reloadVisit() {
        guard let item = visit, !busy else { return }
        if linking { openWatch(); return }
        if item.training && !item.today { warning = "Το πλάνο είναι διαθέσιμο την ημέρα της προπόνησης.";return }
        participation = nil
        workout = nil
        watchLink = nil
        postgame = nil
        agendaRevision += 1
        verifyVisit(item) { [self] in
            if item.training {
                readPlan(item) { [self] clock in workout = clock }
            } else {
                clubRequest(item.path+"matchday") { [self] page in
                    guard currentVisit(item) else { return }
                    if page.values["open"] == nil && page.values["closes_at"] == nil,
                       let lines = ClubDay.recap(page,item:item.event,role:role,player:item.player) {
                        postgame = (item.event["id"],item.event["organization_id"],lines)
                        return
                    }
                    guard let view = item.participant(page) else { throw ApiError.denied }
                    participation = view
                }
            }
        }
    }

    func commitParticipation(_ edit: ClubParticipation.Edit) {
        guard let item = visit, currentVisit(item), !busy, let view = participation,
              edit.begin(actor:identity,shown:view) else { return }
        participation = nil
        verifyVisit(item) { [self] in
            let path = item.path+"matchday"
            clubRequest(path) { [self] page in
                guard currentVisit(item), let current = item.participant(page),
                      let payload = try? edit.claim(actor:identity,fresh:current) else { throw ApiError.changed }
                clubRequest(path,"POST",payload) { [self] reply in
                    guard currentVisit(item), let saved = item.participant(reply),
                          edit.accept(actor:identity,saved:saved) else { throw ApiError.transport }
                    participation = saved
                    warning = edit.action == "vote" ? "Η ψήφος καταχωρίστηκε." : "Η αναφορά υποβλήθηκε για έλεγχο."
                }
            }
        }
    }

    private func readPlan(_ item: FieldVisit,_ done: @escaping (ClubTraining) -> Void) {
        guard item.training, currentVisit(item) else { return }
        clubRequest(item.path+"training-clock","POST",["action":"read"]) { [self] page in
            guard currentVisit(item), let plan = ClubTraining(page) else { throw ApiError.changed }
            done(plan)
        }
    }
    func controlPlan(_ shown: ClubTraining,action: String) {
        guard let item = visit, currentVisit(item), !busy, !linking, workout?.id == shown.id else { return }
        workout = nil
        verifyVisit(item) { [self] in
            readPlan(item) { [self] fresh in
                guard let payload = shown.command(action,fresh:fresh) else {
                    workout = fresh
                    warning = "Το χρονόμετρο άλλαξε. Έλεγξε την τρέχουσα άσκηση."
                    return
                }
                clubRequest(item.path+"training-clock","POST",payload) { [self] reply in
                    guard currentVisit(item), let saved = ClubTraining(reply),
                          fresh.accepts(saved,action:action) else { throw ApiError.transport }
                    workout = saved
                    agendaRevision += 1
                }
            }
        }
    }
    func openWatch() {
        guard let item = visit, role == "coach", item.training || item.sheet != nil,
              !busy, currentVisit(item) else { return }
        linking = true
        watchLink = nil
        workout = nil
        agendaRevision += 1
        verifyVisit(item) { [self] in
            readWatch(item) { [self] state,available in
                pairingAllowed = available
                watchLink = state
            }
        }
    }
    private func readWatch(_ item: FieldVisit,_ done: @escaping (ClubTraining.Watch,Bool) -> Void) {
        let status: (Bool) -> Void = { [self] allowed in
            clubRequest(item.watchPath,"POST",["action":"status"]) { [self] reply in
                guard currentVisit(item), linking, let state = ClubTraining.Watch(reply) else { throw ApiError.transport }
                done(state,allowed && item.today)
            }
        }
        if item.training { readPlan(item) { status($0.status != "finished") } }
        else { status(item.sheet?.completed == false && item.sheet?.state == "selected") }
    }
    func changeWatch(_ link: ClubTraining.Watch,action: String,code: String?) {
        guard let item = visit, currentVisit(item), linking, !busy, watchLink?.id == link.id,
              action != "pair" || pairingAllowed else { return }
        watchLink = nil
        verifyVisit(item) { [self] in
            readWatch(item) { [self] fresh,available in
                guard let body = link.command(action,code:code,fresh:fresh,canPair:available) else {
                    warning = "Η σύνδεση άλλαξε. Ανανέωσε την κατάσταση."
                    return
                }
                clubRequest(item.watchPath,"POST",body) { [self] reply in
                    guard currentVisit(item), linking, let saved = ClubTraining.Watch(reply),
                          fresh.accepts(saved,action:action) else { throw ApiError.transport }
                    pairingAllowed = available
                    watchLink = saved
                    warning = saved.paired ? "Το ρολόι συνδέθηκε." : "Η σύνδεση ανακλήθηκε."
                }
            }
        }
    }
    #endif

    #if !PLAYER_X
    enum MatchPanel { case overview, squad, formation, attendance, clock, statistics }
    @Published private(set) var matchPanel = MatchPanel.overview
    @Published private(set) var lineup: ClubLineup?
    @Published private(set) var rotation: ClubRotation?
    private var reportReturn: (game: ClubReports.Game, origin: ReportOrigin?)?
    private var matchContext: (actor:String,role:String,scope:ClubWorkspace?,filter:String?)?

    var matchActor: String? {
        guard screen == .calendar, signedIn, !revisit, queued == nil, !identity.isEmpty,
              let context = matchContext, context.actor == identity, context.role == role,
              context.scope == organization, context.filter == organizationFilter,
              let target = matchTarget, agendaReady, result["identity_id"] == identity,
              result["role"] == role, visibleRows("items").contains(where:{ responseTarget($0) == target })
        else { return nil }
        return identity
    }

    private func clearMatchData() {
        lineup = nil
        rotation = nil
        match = nil
        checked = []
        matchReview = nil
        matchSaved = false
        squadQuery = ""
        agendaRevision += 1
    }

    private func bindMatch(_ sheet: ClubMatch,_ page: Record) {
        match = sheet
        checked = sheet.present
        lineup = ClubLineup(sheet:sheet,page:page)
    }

    func matchBack() {
        guard !busy, matchTarget != nil else { return }
        if matchReview != nil { cancelReview(); return }
        if matchPanel == .overview || reportReturn != nil { closeMatch(); return }
        if matchPanel == .formation && lineup?.canSelect == true {
            matchPanel = .squad
            agendaRevision += 1
            return
        }
        rotation = nil
        matchPanel = .overview
        checked = match?.present ?? []
        squadQuery = ""
        warning = ""
        agendaRevision += 1
    }

    func matchSection(_ panel: MatchPanel) {
        guard !busy, matchActor != nil, let sheet = match, matchReview == nil,
              let target = matchTarget else { return }
        agendaRevision += 1
        switch panel {
        case .overview: break
        case .squad: guard lineup != nil else { return }
        case .formation: guard matchPanel == .squad, lineup?.canSelect == true else { return }
        case .attendance: guard !sheet.stale, !sheet.squad.isEmpty else { return }
        case .statistics: guard sheet.completed, lineup != nil else { return }
        case .clock:
            guard ClubRotation.eligible(sheet), let path = clockPath(target) else { return }
            rotation = nil
            readClock(sheet,path:path) { [self] value in rotation = value }
        }
        matchPanel = panel
    }

    /// The calendar, not a local ID, establishes the game on a staff report page.
    func openTeamStatistics(_ game: ClubReports.Game) {
        guard screen == .report, gamesMode, reportGame == game, canNavigate, !revisit,
              let path = ClubAgenda.path(role,month:reportMonth,child:"",offset:gamesOffset) else { return }
        let offset = gamesOffset, origin = reportOrigin
        clubRequest(path) { [self] page in
            guard reportGame == game, ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,
                                                         month:reportMonth,child:""),
                  try ClubReports.games(page.rows("items"),month:reportMonth,role:role,scope:organization,
                                         filter:organizationFilter).contains(game),
                  let row = page.rows("items").first(where:{ $0["kind"] == "match" && $0["id"] == game.id }),
                  let target = responseTarget(row), target.owner == game.owner else { throw ApiError.changed }
            pageOffset = offset
            show(.calendar,page)
            reportReturn = (game,origin)
            openMatch(target)
        }
    }

    func individualReports() {
        guard !busy, let actor = matchActor, actor == identity, let sheet = match, sheet.completed,
              let target = matchTarget, let game = try? ClubReports.games(visibleRows("items"),month:result["month"],
                role:role,scope:organization,filter:organizationFilter).first(where:{ $0.id == target.id }),
              game.owner == target.owner, result["month"] <= ClubAgenda.current() else { return }
        matchTarget = nil
        loadReports(result["month"],games:true,offset:pageOffset,focus:game)
    }

    /// Require the same calendar page, assignment, kickoff and host before each staff write.
    private func freshMatch(_ target: ClubAgenda.ResponseTarget,before: ClubMatch,
                            then: @escaping (ClubMatch,Record) throws -> Void) {
        let month = result["month"]
        guard let actor = matchActor, let path = ClubMatch.path(target),
              let calendar = ClubAgenda.path(role,month:month,child:"",offset:pageOffset),
              let old = visibleRows("items").first(where:{ responseTarget($0) == target }) else { return }
        clubRequest(calendar) { [self] page in
            guard actor == matchActor, matchTarget == target,
                  ClubAgenda.accepts(page,role:role,identity:actor,workspace:organization,month:month,child:""),
                  let item = page.rows("items").first(where:{ responseTarget($0) == target }),
                  item["start_time"] == old["start_time"], item["status"] == old["status"],
                  !["postponed","abandoned","cancelled","canceled"].contains(item["status"].lowercased())
            else { warning = "Ο αγώνας άλλαξε. Έλεγξε ξανά το πρόγραμμα."; return }
            clubRequest(path) { [self] current in
                guard actor == matchActor, matchTarget == target,
                      let sheet = ClubMatch(current,id:target.id,owner:target.owner,date:target.date,role:role),
                      before.sameSheet(sheet) else {
                    warning = "Η αποστολή άλλαξε. Ανανέωσε τα στοιχεία του αγώνα."
                    return
                }
                try then(sheet,current)
            }
        }
    }

    func commitLineup(_ edit: ClubLineup.Edit) {
        guard !busy, let actor = matchActor, let original = lineup, let target = matchTarget,
              matchPanel == .squad || matchPanel == .formation || matchPanel == .statistics,
              let path = ClubMatch.path(target), edit.begin(actor:actor,shown:original) else { return }
        clearMatchData()
        freshMatch(target,before:original.sheet) { [self] fresh,page in
            guard let before = ClubLineup(sheet:fresh,page:page),
                  let payload = try? edit.claim(actor:actor,fresh:before) else {
                warning = "Τα στοιχεία άλλαξαν. Έλεγξε ξανά την αποστολή."
                return
            }
            clubRequest(path,"POST",payload) { [self] response in
                guard matchActor == actor, matchTarget == target,
                      let saved = ClubMatch(response,id:target.id,owner:target.owner,date:target.date,role:role),
                      let next = ClubLineup(sheet:saved,page:response), edit.accept(actor:actor,saved:next)
                else { throw ApiError.transport }
                bindMatch(saved,response)
                matchPanel = reportReturn == nil ? .overview : .statistics
                warning = ["save_squad":"Το προσχέδιο αποθηκεύτηκε.","select_squad":"Η αποστολή επιβεβαιώθηκε.",
                           "submit_statistics":"Τα στατιστικά στάλθηκαν για έλεγχο.",
                           "approve":"Τα στατιστικά εγκρίθηκαν. Δεν έγινε δημόσια ανάρτηση.",
                           "reject":"Τα στατιστικά επιστράφηκαν για διόρθωση."][edit.action] ?? ""
            }
        }
    }

    private func clockPath(_ target: ClubAgenda.ResponseTarget) -> String? {
        guard let path = ClubMatch.path(target), role == "coach", target.owner == "lefteria_fc_academy" else { return nil }
        return String(path.dropLast("workspace".count))+"rotation-clock"
    }
    private func readClock(_ sheet: ClubMatch,path: String,then: @escaping (ClubRotation) -> Void) {
        guard let actor = matchActor, ClubRotation.eligible(sheet) else { return }
        clubRequest(path,"POST",["action":"read"]) { [self] data in
            guard actor == matchActor, let clock = ClubRotation(data,sheet:sheet) else { throw ApiError.transport }
            then(clock)
        }
    }

    func changeClock(_ shown: ClubRotation,action: String) {
        guard matchPanel == .clock, !busy, let actor = matchActor, rotation?.id == shown.id,
              let target = matchTarget, let path = clockPath(target), shown.allows(action,at:shown.seconds()) else { return }
        rotation = nil
        freshMatch(target,before:shown.sheet) { [self] sheet,_ in
            readClock(sheet,path:path) { [self] fresh in
                guard let payload = shown.command(action,fresh:fresh) else {
                    warning = "Το χρονόμετρο άλλαξε. Ανανέωσε για να δεις την τρέχουσα φάση."
                    return
                }
                clubRequest(path,"POST",payload) { [self] response in
                    guard actor == matchActor, let saved = ClubRotation(response,sheet:sheet),
                          fresh.accepts(saved,action:action) else { throw ApiError.transport }
                    if action == "finish" {
                        // The whistle changes the private calendar status. Discard the pre-whistle snapshot.
                        clearMatchData()
                        matchTarget = nil
                        calendar(result["month"],"",pageOffset,keepFilter:true,afterWhistle:target)
                    } else { rotation = saved }
                }
            }
        }
    }
    #endif


    func openMatch(_ target: ClubAgenda.ResponseTarget) {
        guard screen == .calendar, !busy, activeReplies == nil,
              result["role"] == role, result["identity_id"] == identity,
              calendarItems.contains(where:{ responseTarget($0) == target }),
              let path = ClubMatch.path(target), matchTarget != nil || currentActivity() else { return }
        #if !PLAYER_X
        matchContext = (identity,role,organization,organizationFilter)
        matchPanel = reportReturn == nil ? .overview : .statistics
        lineup = nil
        rotation = nil
        #endif
        matchReview = nil
        squadQuery = ""
        matchTarget = target
        matchSaved = false
        checked = []
        match = nil
        agendaRevision += 1
        clubRequest(path) { [self] page in
            guard matchTarget == target,
                  let verified = ClubMatch(page,id:target.id,owner:target.owner,date:target.date,role:role)
            else { throw ApiError.denied }
            #if !PLAYER_X
            bindMatch(verified,page)
            #else
            match = verified
            checked = verified.present
            #endif
        }
    }
    func togglePlayer(_ id: String) {
        guard screen == .calendar, !busy, !revisit, matchReview == nil, let match, match.canEdit(), match.squad.contains(where:{ $0.id == id })
        else { return }
        if !checked.insert(id).inserted { checked.remove(id) }
    }
    func reviewPlayers() {
        guard screen == .calendar, role == "coach", !busy, !revisit, signedIn, agendaReady,
              matchReview == nil, let match, result["identity_id"] == identity else { return }
        matchReview = match.review(checked,actor:identity,request:revision)
        if matchReview == nil { warning = "Ανανέωσε την αποστολή πριν συνεχίσεις." }
    }
    func cancelReview() { matchReview = nil }
    func confirmPlayers(_ review: ClubMatch.Review) {
        guard matchReview?.id == review.id else { return }
        matchReview = nil
        guard screen == .calendar, role == "coach", !busy, !revisit, signedIn, agendaReady,
              result["identity_id"] == identity, result["role"] == role,
              let target = matchTarget, let before = match, let path = ClubMatch.path(target),
              visibleRows("items").contains(where:{ responseTarget($0) == target }),
              before.current(review,checked:checked,actor:identity,request:revision),
              let command = before.command(review.ids) else {
            warning = "Ανανέωσε την αποστολή πριν συνεχίσεις."
            return
        }
        let selected = review.ids
        squadQuery = ""
        // Discard the write affordance before sending. A lost response requires a fresh GET.
        match = nil
        checked = []
        #if !PLAYER_X
        lineup = nil
        freshMatch(target,before:before) { [self] fresh,_ in
            guard fresh.canEdit() else { warning = "Η καταχώριση παρουσιών έκλεισε."; return }
            clubRequest(path,"POST",command) { [self] data in
                guard matchTarget == target, let saved = ClubMatch(data,id:target.id,owner:target.owner,date:target.date,role:role),
                      before.accepts(saved,selected) else { throw ApiError.changed }
                bindMatch(saved,data)
                matchSaved = true
                matchPanel = .overview
                agendaRevision += 1
            }
        }
        #endif
    }
    func closeMatch() {
        guard screen == .calendar, !busy, matchTarget != nil else { return }
        matchReview = nil
        squadQuery = ""
        matchTarget = nil
        match = nil
        checked = []
        matchSaved = false
        agendaRevision += 1
        #if !PLAYER_X
        lineup = nil
        rotation = nil
        matchContext = nil
        matchPanel = .overview
        if let source = reportReturn {
            reportReturn = nil
            loadReports(result["month"],games:true,offset:pageOffset,focus:source.game)
            reportOrigin = source.origin
            return
        }
        #endif
        calendar(result["month"],"",pageOffset,keepFilter:true)
    }

    private func closeNotice() {
        fullNotice = nil
        noticeGeneration += 1
    }
    func searchNotices(_ value: String) {
        guard screen == .announcements else { return }
        closeNotice()
        noticeQuery = String(value.prefix(120))
    }
    var matchingNotices: [ClubAnnouncements.Notice] {
        archive?.visible.filter { $0.matches(noticeQuery) } ?? []
    }
    private func noticeRead(_ path: String, consume: @escaping (Record) throws -> Void) {
        guard agendaReady, signedIn, !identity.isEmpty, !revisit, !busy,
              screen == .home || screen == .announcements || screen == .alerts else { return }
        let viewer = role, actor = identity, filter = organizationFilter, scope = organization
        let origin = screen, page = agendaRevision
        send(path) { [self] response in
            guard screen == origin, agendaRevision == page, !revisit, signedIn, agendaReady,
                  role == viewer, identity == actor, organization == scope, organizationFilter == filter
            else { return }
            try consume(response)
        }
    }
    func announcements(_ offset: Int = 0) {
        guard ClubAnnouncements.validOffset(offset), !busy else { return }
        closeNotice()
        noticeRead("/api/mobile/app/announcements?offset=\(offset)") { [self] result in
            guard let page = ClubAnnouncements(result,offset:offset,role:role,
                                               scope:organization,filter:organizationFilter)
            else { throw ApiError.denied }
            show(.announcements)
            archive = page
        }
    }
    func toggleNotice(_ item: ClubAnnouncements.Notice) {
        guard screen == .announcements, !busy, item.expandable, matchingNotices.contains(item) else { return }
        let closing = fullNotice?.id == item.id
        closeNotice()
        if closing { return }
        let generation = noticeGeneration
        noticeRead(item.path) { [self] response in
            guard generation == noticeGeneration, matchingNotices.contains(item) else { return }
            guard let text = item.fullText(response) else { throw ApiError.denied }
            fullNotice = (item.id,text)
        }
    }
    func chooseHomeChild(_ id: String,sequence: Int) {
        guard role == "parent", screen == .home, canNavigate, let card = homeAgenda, card.sequence == sequence,
              let choice = card.family?.profiles.first(where:{ $0.id == id })?.child,
              let path = ClubAgenda.path(role,month:ClubAgenda.current(),child:id,offset:0) else { return }
        guard card.day == ClubDay.today() else { glance(); return }
        if choice == familyChoice { navigate(.calendar); return }
        clubRequest(path) { [self] page in
            guard summarySequence == sequence, card.day == ClubDay.today() else { glance(); return }
            guard ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,
                                     month:ClubAgenda.current(),child:id),
                  MemberNavigation.Family(page.values,expected:choice) != nil else { throw ApiError.changed }
            familyChoice = choice
            glance(confirmed:page)
        }
    }

    func retryHomeAgenda() {
        guard screen == .home, canNavigate, homeReadFailed else { return }
        glance()
    }

    func resetHomeChild() {
        guard screen == .home, canNavigate, role == "parent", homeSelectionFailed else { return }
        familyChoice = nil
        menuPage += 1
        glance()
    }

    /// The view cancels this one-shot refresh as soon as the card leaves the screen.
    func expireAgenda(_ expires: Date) async {
        let delay = max(0,expires.timeIntervalSinceNow)
        do { try await Task.sleep(nanoseconds:UInt64(delay*1_000_000_000)+1_000_000) }
        catch { return }
        guard !Task.isCancelled, screen == .home, !revisit, homeAgenda?.expires == expires else { return }
        // Invalidate immediately even when another read owns the navigation transition.
        if busy { homeAgenda = nil; dailySummary = ""; return }
        glance()
    }

    /// Re-read the current page. Never open the row or send a reply from a Home snapshot.
    enum NextAction { case details, reply(String), squad, players }
    func openAgenda(_ link: AgendaLink,sequence: Int,action: NextAction = .details) {
        guard screen == .home, canNavigate, agendaReady, let card = homeAgenda, card.sequence == sequence,
              navigation.menu.contains(link == .today ? .today : .calendar) else { return }
        guard card.day == ClubDay.today() else { glance(); return }
        if link == .pending && (card.pending == 0 || card.selected.isEmpty || !["parent","player"].contains(role)) { return }
        if link == .next && card.next == nil { return }
        let month = String(card.day.prefix(7)), revision = summarySequence
        guard let path = ClubAgenda.path(role,month:month,child:card.selected,offset:0) else { return }
        clubRequest(path) { [self] page in
            guard summarySequence == revision, card.day == ClubDay.today() else { glance(); return }
            guard ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,
                                     month:month,child:card.selected),
                  page["selected_player_id"] == card.selected,
                  role != "parent" || MemberNavigation.Family(page.values,expected:familyChoice) != nil
            else { throw ApiError.changed }
            pageOffset = 0
            show(.calendar,page)
            dayOnly = link == .today
            pendingOnly = link == .pending
            if link == .next, let wanted = card.next {
                focusActivity(wanted)
                guard let focus = calendarFocus else { return }
                switch action {
                case .details: break
                case .reply(let status):
                    // A concurrent edit must be shown before it can be overwritten.
                    guard ClubAgenda.Answer.writable(status),
                          let prior = ClubDay.ownReply(wanted,selected:card.selected),
                          prior.rawValue != status, prior == ClubDay.ownReply(focus.item,selected:card.selected),
                          ClubAgenda.canReply(focus.item,role:role,selected:card.selected)
                    else { warning = "Η συμμετοχή άλλαξε. Έλεγξε τη νέα απάντηση."; return }
                    submitReply(focus.item,status,selected:card.selected)
                case .squad:
                    if let target = responseTarget(focus.item), ClubMatch.path(target) != nil { openMatch(target) }
                case .players:
                    if let target = responseTarget(focus.item) { responses(target) }
                }
            }
        }
    }

    private func focusActivity(_ wanted: Record) {
        calendarFocus = ClubDay.Focus(wanted,rows:visibleRows("items"))
        if calendarFocus == nil {
            warning = "Το πρόγραμμα άλλαξε. Δες τις ενημερωμένες δραστηριότητες."
        }
    }

    func fullCalendar(revision: Int) {
        guard screen == .calendar, canNavigate, revision == agendaRevision, calendarFocus != nil else { return }
        if verifyingReply != nil { refreshActivity(); return }
        calendarFocus = nil
        agendaRevision += 1
        menuPage += 1
    }

    func refreshActivity() {
        guard screen == .calendar, canNavigate, calendarFocus != nil else { return }
        calendar(result["month"],result["selected_player_id"],pageOffset,keepFilter:true)
    }

    /// The start time can pass while the screen is open. Refresh instead of sending
    /// a stale action. The regular calendar has its own reply and staff policies.
    private func currentActivity() -> Bool {
        guard let focus = calendarFocus, focus.start <= Date() else { return true }
        fullCalendar(revision:agendaRevision)
        calendar(result["month"],result["selected_player_id"],pageOffset,keepFilter:true)
        return false
    }

    func calendar(_ month: String = ClubAgenda.current(), _ child: String = "", _ offset: Int = 0,
                  keepFilter: Bool = false, today: Bool = false, picking: MemberNavigation.Child? = nil,
                  unanswered: Bool = false, returning: Bool = false, afterWhistle: ClubAgenda.ResponseTarget? = nil) {
        guard agendaReady, let path = ClubAgenda.path(role,month: month,child: child,offset: offset)
        else { return }
        let expected = picking ?? familyChoice
        if let expected, role != "parent" || child != expected.id { return }
        let pending = unanswered || (keepFilter && pendingOnly)
        let origin = returning ? reportOrigin : nil
        if returning {
            guard screen == .report, role == "coach", let origin, origin.actor == identity,
                  origin.month == month, origin.offset == offset, child.isEmpty else { return }
        }
        let preserve = keepFilter && picking == nil && result["month"] == month
        let day = today || ((origin?.today == true || (keepFilter && dayOnly)) && month == ClubAgenda.current())
        let pin = origin?.pin ?? (preserve && !day && !pending ? pinnedDay : nil)
        let query = origin?.query ?? (preserve ? calendarQuery : "")
        let kind = origin?.kind ?? (preserve ? calendarKind : .all)
        let previousPlayer = result["selected_player_id"], previousOwner = result["organization_id"]
        let checkingReply = verifyingReply
        let previousFocus = preserve && pageOffset == offset && !pending && !day ? calendarFocus?.item : nil
        clubRequest(path) { [self] r in
            guard !revisit else { return }
            guard ClubAgenda.accepts(r,role: role,identity: identity,workspace: organization,
                                    month: month,child: child),
                  expected == nil || expected?.organization == r["organization_id"] else { throw ApiError.denied }
            if role == "parent" {
                // A calendar request can race the initial home read. Do not replace a newly
                // confirmed selection with a different default from the older request.
                guard let family = MemberNavigation.Family(r.values,expected:expected ?? familyChoice)
                else { throw ApiError.changed }
                familyChoice = family.current?.child
            }
            pageOffset = offset
            show(.calendar,r)
            pendingOnly = pending && !r["selected_player_id"].isEmpty
            dayOnly = day
            if previousPlayer == r["selected_player_id"], previousOwner == r["organization_id"] {
                pinnedDay = pin
                calendarQuery = query
                calendarKind = kind
                if let afterWhistle {
                    if calendarItems.contains(where:{ responseTarget($0) == afterWhistle }) {
                        openMatch(afterWhistle)
                    } else { warning = "Ο αγώνας έληξε. Ανανέωσε το πρόγραμμα για τις αναφορές." }
                } else if let previousFocus {
                    focusActivity(previousFocus)
                    if let checkingReply, let focus = calendarFocus {
                        let same = ClubDay.ownReply(focus.item,selected:previousPlayer)?.rawValue == checkingReply
                        warning = same ? "Η απάντηση καταχωρίστηκε." : "Η απάντηση άλλαξε. Έλεγξε τη συμμετοχή σου."
                    }
                }
            }
        }
    }
    func chooseCalendarChild(_ id: String,revision: Int) {
        guard role == "parent", screen == .calendar, canNavigate, revision == agendaRevision,
              let profile = result.rows("players").first(where:{ $0["id"] == id }),
              let choice = MemberNavigation.Child(id,profile["organization_id"]), choice != familyChoice else { return }
        calendar(result["month"],id,keepFilter:true,picking:choice)
    }
    func changeMonth(_ delta: Int) {
        guard let month = ClubAgenda.month(result["month"],shift: delta) else { return }
        calendar(month,result["selected_player_id"],keepFilter:delta == 0)
    }
    func filterCalendar(_ query: String,kind: ClubDay.Kind,revision: Int) {
        guard screen == .calendar, canNavigate, agendaReady, revision == agendaRevision else { return }
        calendarFocus = nil
        postgame = nil
        calendarQuery = String(query.prefix(120))
        calendarKind = kind
    }
    var calendarRange: [Record] {
        let rows = visibleRows("items")
        if pendingOnly { return ClubAgenda.unanswered(rows,role:role,selected:result["selected_player_id"]) }
        guard let day = dayOnly ? ClubDay.today() : pinnedDay else { return rows }
        return rows.filter { ClubDay.onDay($0,day) }
    }
    var calendarItems: [Record] {
        if let focus = calendarFocus { return [focus.item] }
        return calendarRange.filter { ClubDay.matches($0,kind:calendarKind,query:calendarQuery) }
    }
    func pickDay(_ date: String?,revision: Int) {
        guard screen == .calendar, canNavigate, agendaReady, revision == agendaRevision else { return }
        if let date, !calendarDays.contains(where:{ $0.date == date }) { return }
        postgame = nil
        calendarFocus = nil
        pinnedDay = date
        dayOnly = false
        pendingOnly = false
        agendaRevision += 1
    }
    func toggleDay() {
        guard screen == .calendar, canNavigate, result["month"] == ClubAgenda.current() else { return }
        postgame = nil
        calendarFocus = nil
        pinnedDay = nil
        dayOnly.toggle()
        pendingOnly = false
        agendaRevision += 1
    }
    func togglePending() {
        guard screen == .calendar, canNavigate, ["player","parent"].contains(role) else { return }
        postgame = nil
        calendarFocus = nil
        pinnedDay = nil
        pendingOnly.toggle()
        dayOnly = false
        agendaRevision += 1
    }
    func responseTarget(_ item: Record, _ offset: Int = 0) -> ClubAgenda.ResponseTarget? {
        ClubAgenda.ResponseTarget(item,role:role,workspace:organization,filter:organizationFilter,offset:offset)
    }
    func responses(_ target: ClubAgenda.ResponseTarget) {
        guard screen == .calendar, !busy, !revisit, signedIn, agendaReady,
              result["role"] == role, result["identity_id"] == identity,
              (activeReplies == nil ? calendarItems : visibleRows("items")).contains(where: { responseTarget($0,target.offset) == target }),
              activeReplies != nil || currentActivity()
        else { return }
        let actor = identity, currentRole = role, scope = organization, filter = organizationFilter
        let month = result["month"], offset = pageOffset
        staffReplies = nil
        activeReplies = target
        agendaRevision += 1
        send(target.path) { [self] data in
            guard screen == .calendar, !revisit, signedIn, activeReplies == target,
                  actor == identity, currentRole == role, scope == organization, filter == organizationFilter,
                  result["month"] == month, pageOffset == offset else { return }
            guard let page = ClubAgenda.Replies(data,target:target) else { throw ApiError.denied }
            staffReplies = page
        }
    }
    func changeResponses(_ offset: Int) {
        guard let active = activeReplies,
              offset == active.offset - 200 || offset == staffReplies?.next,
              let item = visibleRows("items").first(where: { responseTarget($0,active.offset) == active }),
              let target = responseTarget(item,offset) else { return }
        responses(target)
    }
    func closeResponses() {
        guard !busy, activeReplies != nil else { return }
        staffReplies = nil
        activeReplies = nil
        agendaRevision += 1
        calendar(result["month"],"",pageOffset,keepFilter:true)
    }
    func reply(_ item: Record, _ status: String, revision: Int? = nil) {
        let selected = result["selected_player_id"]
        guard screen == .calendar, canNavigate, agendaReady, revision == nil || revision == agendaRevision,
              verifyingReply == nil, ClubAgenda.Answer.writable(status),
              let existing = ClubDay.ownReply(item,selected:selected), existing.rawValue != status,
              ClubAgenda.canReply(item,role: role,selected: selected),
              calendarItems.contains(where: {
                  $0["id"] == item["id"] && $0["kind"] == item["kind"] &&
                  $0["organization_id"] == item["organization_id"] && ClubAgenda.canReply($0,role: role,selected: selected)
              }), currentActivity() else { return }
        let month = result["month"], day = ClubDay.today(), owner = result["organization_id"]
        let focused = calendarFocus != nil, offset = pageOffset
        guard let path = ClubAgenda.path(role,month:month,child:selected,offset:offset) else { return }
        clubRequest(path) { [self] page in
            guard ClubAgenda.accepts(page,role:role,identity:identity,workspace:organization,
                                     month:month,child:selected),
                  page["selected_player_id"] == selected, page["organization_id"] == owner,
                  role != "parent" || MemberNavigation.Family(page.values,expected:familyChoice) != nil
            else { throw ApiError.changed }
            guard day == ClubDay.today(), let latest = ClubDay.confirmedReply(item,rows:page.rows("items"),
                    role:role,selected:selected,focused:focused) else {
                calendar(month,selected,offset,keepFilter:true)
                warning = "Το πρόγραμμα ή η συμμετοχή άλλαξε. Έλεγξε ξανά τη δραστηριότητα."
                return
            }
            submitReply(latest,status,selected:selected)
        }
    }

    private func submitReply(_ item: Record,_ status: String,selected: String) {
        guard screen == .calendar, canNavigate, agendaReady, verifyingReply == nil,
              selected == result["selected_player_id"], ClubAgenda.Answer.writable(status),
              ClubAgenda.canReply(item,role:role,selected:selected), currentActivity(),
              let prior = ClubDay.ownReply(item,selected:selected), prior.rawValue != status else { return }
        let data = ["player_id":selected,"event_id":item["id"],"event_type":item["kind"],"status":status]
        // An interrupted write leaves only a read action until a new reply is verified.
        if calendarFocus != nil {
            verifyingReply = status
            agendaRevision += 1
        }
        clubRequest("/api/mobile/availability","POST",data) { [self] r in
            guard data.allSatisfy({ r[$0.key] == $0.value }) else { throw ApiError.changed }
            calendar(result["month"],selected,pageOffset,keepFilter:true)
        }
    }
    #if PLAYER_X
    private var readingAllowed: Bool {
        guard signedIn, !busy, !revisit, Client.school else { return false }
        switch screen {
        case .home: return role == "player"
        case .subscription: return external && result["status"] == "active"
        case .reading: return role == "player" || (external && subscriptionActive)
        default: return false
        }
    }

    /// One scoped request for the weekly sheet. Keep the transient code out of
    /// the published session, quiz data, sign-in form and navigation history.
    func weeklyExercise(from source: MenuSource, position: WeeklyAssignment.Position?, version: Int?) async throws -> Record {
        guard let token, source.section == .home, acceptsMenu(source), readingAllowed, canStudy,
              schoolPopup == nil, !Task.isCancelled, UIApplication.shared.applicationState == .active,
              version == nil || position != nil && (version ?? 0) > 0 else { throw ApiError.changed }
        let actor = identity, currentRole = role
        func current() -> Bool {
            !Task.isCancelled && self.token == token && identity == actor && role == currentRole &&
                acceptsMenu(source) && readingAllowed && canStudy && schoolPopup == nil &&
                UIApplication.shared.applicationState == .active
        }
        let body: Payload = ["position":position?.rawValue as Any? ?? NSNull(), "version":version as Any? ?? NSNull()]
        do {
            let reply = try await transport.send(MemberAPI.playerx+"reading/assignment","POST",body,token)
            guard current() else { throw ApiError.changed }
            return reply
        } catch {
            guard current() else { throw ApiError.changed }
            switch error as? ApiError {
            case .expired: clear()
            case .denied, .changed: show(.blocked)
            default: break
            }
            throw error
        }
    }

    func resumePractice(_ target: PracticeTarget) {
        guard readingAllowed, section == .home, canNavigate, let lastPosition,
              target == .track || target == .next else { return }
        if external { subscription(practice:target) }
        else { readGuide(lastPosition.rawValue,startNext:target == .next) }
    }

    func choosePracticeFilter(_ value: ReadingGuide.Filter) {
        guard readingAllowed, case .reading(.track(let track)) = screen,
              track.position == lastPosition?.rawValue else { return }
        practiceFilter = value
    }

    private func rememberPosition(_ track: ReadingGuide.Track) {
        let position = MemberNavigation.Position(rawValue:track.position)
        practiceFilter = practiceFilter.forPosition(track.position,previous:lastPosition?.rawValue)
        lastPosition = position
    }

    func practiceListTitle(_ position: String) -> String {
        practiceFilter.forPosition(position,previous:lastPosition?.rawValue).listTitle
    }
    func readingList(_ position: String? = nil) { readGuide(position,startNext:false) }

    func reviewPractice(_ position: MemberNavigation.Position) {
        guard screen == .progress, canStudy, canNavigate, let count = reviews[position.rawValue] else { return }
        let target = PracticeTarget.reviews(position,count > 0)
        if external { subscription(practice:target) }
        else { show(.home); openPractice(target) }
    }
    func afterPractice(_ item: ReadingGuide.Step, again: Bool) {
        guard readingAllowed, canStudy, schoolPopup == nil, case .reading(.feedback(let current,_,_)) = screen,
              current == item, let position = lastPosition, position.rawValue == item.position else { return }
        let lesson = current.lesson
        let follow = ReadingGuide.Follow(topic:lesson.topic,revision:lesson.revision,version:lesson.version,again:again)
        let target = PracticeTarget.follow(position,follow)
        if external { subscription(practice:target) } else { openPractice(target) }
    }
    private func openPractice(_ target: PracticeTarget) {
        switch target {
        case .position(let position): readGuide(position.rawValue,startNext:false)
        case .track,.next:
            if let lastPosition { readGuide(lastPosition.rawValue,startNext:target == .next) }
        case .reviews(let position,_),.follow(let position,_):
            readGuide(position.rawValue,startNext:false,jump:target)
        }
    }
    func retryPractice() {
        guard readingAllowed, screen == .reading(.waiting), let target = practiceRetry else { return }
        if let jump = target.jump, external { subscription(practice:jump) }
        else { readGuide(target.position,startNext:target.startNext,jump:target.jump) }
    }

    private func readGuide(_ position: String?,startNext: Bool,jump: PracticeTarget? = nil) {
        guard readingAllowed else { return }
        show(.reading(.waiting))
        practiceRetry = (position,startNext,jump)
        send(MemberAPI.playerx+"reading/guided") { [self] data in
            guard readingAllowed, screen == .reading(.waiting) else { return }
            let guide = try ReadingGuide(data.values)
            if guide.lessons.isEmpty {
                lastPosition = nil
                practiceFilter = .all
            }
            guard let track = guide.tracks.first(where: { $0.position == position }), track.recommendation != nil else {
                show(.reading(.list(guide)))
                return
            }
            if startNext {
                show(.reading(.list(guide)))
                startRecommended(track)
            } else {
                rememberPosition(track)
                show(.reading(.track(track)))
                if case .reviews(_,let review) = jump {
                    practiceFilter = review ? .review : .all
                    reviewOrigin = true
                }
                if case .follow(_,let follow) = jump {
                    guard let next = track.resolve(follow,filter:practiceFilter) else {
                        warning = follow.again ? "Η φάση άλλαξε. Διάλεξε από τη νέα λίστα." :
                            "Δεν υπάρχει άλλη φάση σε αυτή τη λίστα."
                        return
                    }
                    readingStep(.tutor(next))
                }
            }
        }
    }

    func pickedFilm(_ result: Result<URL,Error>) {
        guard readingAllowed, case .reading(.video(let step)) = screen else { return }
        guard case .success(let local) = result, local.isFileURL else {
            readingList(step.position)
            return
        }
        send(MemberAPI.playerx+"reading/guided") { [self] data in
            guard readingAllowed, screen == .reading(.video(step)) else { return }
            guard try ReadingGuide(data.values).contains(step) else { throw ApiError.changed }
            film.open(local)
        }
    }

    /// The shortcut traverses the same two validated transitions as opening the track first.
    func startRecommended(_ track: ReadingGuide.Track) {
        guard readingAllowed, case .reading(.list(let guide)) = screen, guide.tracks.contains(track),
              let first = track.recommendation else { return }
        readingStep(.track(track))
        readingStep(.tutor(first))
    }

    func readingStep(_ next: ReadingPage) {
        guard readingAllowed, case .reading(let current) = screen else { return }
        switch (current,next) {
        case let (.list(guide),.track(track)) where guide.tracks.contains(track) && track.recommendation != nil:
            rememberPosition(track)
        case let (.track(track),.tutor(item)) where track.steps.contains(item): break
        case let (.tutor(item),.video(source)) where item == source: break
        case let (.tutor(item),.scan(source,0)) where item == source: break
        case _ where current.previousObservation == next || current.nextObservation == next: break
        case let (.scan(item,_),.tutor(source)) where item == source: break
        case let (.decide(item),.tutor(source)) where item == source: break
        case let (.decide(item),.scan(lesson,0)) where item == lesson: break
        default: return
        }
        show(.reading(next))
    }

    func submitReading(_ choice: ReadingLesson.Choice) {
        guard readingAllowed, case .reading(.decide(let step)) = screen,
              let data = try? step.lesson.submission(choice) else { return }
        // A timeout leaves only a read action. Never resend a choice implicitly.
        show(.reading(.waiting))
        practiceRetry = (step.position,false,nil)
        send(MemberAPI.playerx+"reading/answer","POST",data) { [self] response in
            guard readingAllowed, screen == .reading(.waiting) else { return }
            let result = try step.lesson.feedback(response.values)
            show(.reading(.feedback(step,choice,result)))
            finished(result.correct ? "Ωραία επιλογή!" : "Δες ξανά τη φάση",result.explanation,retry:!result.correct)
        }
    }
    #endif

    // A validated response holds the owner of the current view. Going home
    // drops both the response and all answers. There is no global team selector.
    var classroomOwner: ClassroomOwner? { ClassroomOwner(rawValue:result["organization_id"]) }
    func article(_ owner: ClassroomOwner) {
        guard owner.allowsLesson(role),
              screen == .home || screen == .subscription ||
                  ((screen == .lesson || screen == .classroom) && classroomOwner == owner)
        else { return }
        let actor = role
        let audience = external ? "player" : role
        let path = external ? MemberAPI.playerx+"lessons/next" : MemberAPI.hub+"learning/next"+owner.query
        send(path) { [self] r in
            guard actor == role, r["audience"] == audience, r["organization_id"] == owner.rawValue else { throw ApiError.denied }
            if let item = r.nested("next") {
                guard item["audience"] == audience, item["organization_id"] == owner.rawValue,
                      !item["id"].isEmpty, !item["revision_id"].isEmpty else { throw ApiError.denied }
            }
            show(.lesson,r)
        }
    }
    func complete(_ item: Record) {
        let audience = external ? "player" : role
        guard screen == .lesson, let owner = classroomOwner, owner.allowsLesson(role),
              item["organization_id"] == owner.rawValue, item["audience"] == audience,
              let current = result.nested("next"), current["id"] == item["id"],
              current["revision_id"] == item["revision_id"] else { return }
        let path = external ? MemberAPI.playerx+"lessons/complete" : MemberAPI.hub+"learning/complete"+owner.query
        #if PLAYER_X
        guard canStudy, !busy else { return }
        show(.checkingLesson,Record(["organization_id":owner.rawValue]))
        #endif
        send(path,"POST",["content_id":item["id"],"revision_id":item["revision_id"]]) { [self] r in
            guard classroomOwner == owner, r["organization_id"] == owner.rawValue, r["audience"] == audience,
                  r["completed_id"] == item["id"], r["completed_revision_id"] == item["revision_id"]
            else { throw ApiError.changed }
            #if PLAYER_X
            guard canStudy, screen == .checkingLesson else { return }
            show(.learned,Record(["organization_id":owner.rawValue,"title":item["title"]]))
            finished("Μπράβο!","Ολοκλήρωσες το μάθημα «"+item["title"]+"».")
            #else
            article(owner)
            #endif
        }
    }
    #if PLAYER_X
    func classContinuation(_ owner: ClassroomOwner, weeklyQuiz: Bool = false) {
        guard canStudy, !busy, [.learned,.checkingLesson].contains(screen), classroomOwner == owner else { return }
        if external { schoolLink(.lesson); return }
        guard owner.allowsClassroom(role) else { return }
        show(.home)
        if weeklyQuiz { weekly(owner) } else { article(owner) }
    }
    #endif
    func classroom(_ owner: ClassroomOwner) {
        guard screen == .home, owner.allowsClassroom(role) else { return }
        send(MemberAPI.hub+"player-classrooms"+owner.query) { [self] r in
            guard owner.allowsClassroom(role), r["organization_id"] == owner.rawValue,
                  r["audience"] == "player" else { throw ApiError.denied }
            show(.classroom,r)
        }
    }
    func weekly(_ owner: ClassroomOwner, start: Bool = false) {
        guard owner.allowsClassroom(role),
              screen == .home || ((screen == .classroom || screen == .weekly) && classroomOwner == owner),
              !start || (screen == .weekly && !result.flag("started")) else { return }
        send(MemberAPI.hub+"player-quizzes/"+(start ? "start":"next")+owner.query,start ? "POST":"GET") { [self] r in
            guard owner.allowsClassroom(role), r["organization_id"] == owner.rawValue else { throw ApiError.denied }
            guard !revisit, signedIn else { return }
            if start { weekly(owner) } else { show(.weekly,r) }
        }
    }
    func journey(_ enroll: Bool = false) {
        #if PLAYER_X
        guard canStudy, !busy else { return }
        if !enroll { show(.checkingUnit) }
        #endif
        send(MemberAPI.hub+"training-enrollment"+(enroll ? "/start" : ""),enroll ? "POST":"GET") { [self] r in
            if enroll { journey() }
            else if r["status"] == "enrolled" { delivery("read") }
            else { show(.enrollment,r) }
        }
    }
    func delivery(_ operation: String, locale: String? = nil) {
        guard operation != "submit" else { return }
        sendDelivery(operation,locale:locale)
    }
    private func sendDelivery(_ operation: String,locale: String? = nil,replies: [Payload]? = nil) {
        var data: Payload = ["operation":operation]
        if let locale { data["locale"] = locale }
        if let replies { data["answers"] = replies }
        let current = result
        if ["complete","advance","assessment","submit"].contains(operation) {
            data["assignment_id"] = current["assignment_id"]
            data["unit_version_id"] = current["unit_version_id"]
        }
        #if PLAYER_X
        guard canStudy, !busy else { return }
        if ["complete","advance","assessment"].contains(operation) {
            guard screen == .unit, schoolPopup == nil, let plan = PlayerProgress.journey(current.values),
                  (operation == "complete" && plan.stage == .read) ||
                  (operation == "assessment" && plan.stage == .test) ||
                  (operation == "advance" && plan.stage == .checkNext) else { return }
        }
        if operation == "complete" { show(.checkingUnit) }
        #endif
        send(MemberAPI.hub+"training-delivery","POST",data) { [self, data] r in
            guard !revisit, signedIn, Client.school else { return }
            let status = r["status"]
            if ["ready","assessed"].contains(status) || (operation == "complete" && status == "released") {
                guard !current["assignment_id"].isEmpty, r["assignment_id"] == current["assignment_id"],
                      r["unit_version_id"] == current["unit_version_id"] else { throw ApiError.changed }
            }
            #if PLAYER_X
            if operation == "submit", status == "assessed" {
                guard canStudy, screen == .questions, quiz?.sent == true,
                      let grade = PlayerProgress.assessment(r.values,source:current.values,submission:data)
                else { throw ApiError.changed }
                show(.score,r)
                assessment = grade
                try finishAssessment(r,personal:true)
                return
            }
            #endif
            #if PLAYER_X
            if operation == "complete", status == "released" {
                guard let plan = PlayerProgress.journey(r.values), plan.stage != .read else { throw ApiError.changed }
                show(.unit,r)
                finished("Μπράβο!","Ολοκλήρωσες το μάθημα «"+plan.title+"».",personal:true)
                return
            }
            #endif
            show(status == "ready" ? .questions : status == "assessed" ? .score : .unit,r)
        }
    }
    #if PLAYER_X
    private func finishAssessment(_ page: Record, personal: Bool) throws {
        guard let hits = Int(page["score"]), let count = Int(page["total"]),
              count > 0, (0...count).contains(hits) else { throw ApiError.changed }
        let message = personal ? "Ολοκλήρωσες την αξιολόγηση." : "Ολοκλήρωσες το εβδομαδιαίο κουίζ."
        finished("Μπράβο!",message+"\n"+String(hits)+" / "+String(count)+" σωστές απαντήσεις",personal:personal)
    }
    #endif

    private var currentQuiz: (QuizSource, Record)? {
        guard Client.school, signedIn, !revisit else { return nil }
        if screen == .weekly, let owner = classroomOwner, owner.allowsClassroom(role),
           result.flag("started"), let payload = result.nested("quiz"), !payload["id"].isEmpty {
            return (.weekly(owner,payload["id"]),payload)
        }
        if screen == .questions, role == "player" || (external && subscriptionActive),
           !result["assignment_id"].isEmpty, !result["unit_version_id"].isEmpty {
            return (.unit(result["assignment_id"],result["unit_version_id"]),result)
        }
        return nil
    }

    private func prepareQuiz() {
        guard let (scope,payload) = currentQuiz else { return }
        let items = payload.rows("questions")
        guard (1...50).contains(items.count), items.allSatisfy({ item in
            !item["prompt"].trimmingCharacters(in:.whitespacesAndNewlines).isEmpty &&
                item.options("choices").allSatisfy { !$0.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty }
        }), let state = MemberForm.Quiz(items.map { $0["id"] },sizes:items.map { $0.options("choices").count })
        else { return }
        quizSource = scope
        quiz = state
    }

    private func activeQuiz(_ id: UUID,at position: Int) -> MemberForm.Quiz? {
        guard !busy, queued == nil, let state = quiz, state.id == id, state.position == position, !state.sent,
              let source = quizSource, currentQuiz?.0 == source else { return nil }
        return state
    }
    func chooseAnswer(_ id: UUID,at position: Int,choice: Int) {
        guard var state = activeQuiz(id,at:position), state.choose(position,choice) else { return }
        quiz = state
    }
    func moveQuestion(_ id: UUID,from position: Int,to target: Int) {
        guard var state = activeQuiz(id,at:position), state.move(target) else { return }
        quiz = state
    }
    func checkSubmission(_ id: UUID) {
        guard !busy, queued == nil, let state = quiz, state.id == id, state.sent,
              let source = quizSource, currentQuiz?.0 == source else { return }
        switch source {
        case .weekly(let owner,_): weekly(owner)
        case .unit: journey()
        }
    }
    func submitQuiz(_ id: UUID) {
        guard let source = quizSource, let page = quiz, page.reviewing,
              var state = activeQuiz(id,at:page.position), let ordered = state.take() else { return }
        // A lost response leaves only a read. No action replays the old answers.
        quiz = state
        let replies: [Payload] = zip(state.keys,ordered).map { ["question_id":$0.0,"selected_index":$0.1] }
        switch source {
        case .unit:
            sendDelivery("submit",replies:replies)
        case .weekly(let owner,let quizID):
            send(MemberAPI.hub+"player-quizzes/submit"+owner.query,"POST",["quiz_id":quizID,"answers":replies]) { [self] r in
                guard !revisit, quiz?.id == id, currentQuiz?.0 == source else { return }
                guard r["organization_id"] == owner.rawValue, r["quiz_id"] == quizID, r.flag("submitted")
                else { throw ApiError.changed }
                show(.score,r)
                #if PLAYER_X
                try finishAssessment(r,personal:false)
                #endif
            }
        }
    }
}
