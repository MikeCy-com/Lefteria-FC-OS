import Foundation
import CoreFoundation

/// The preview contains no redemption credential. Only the visible transfer
/// panel holds a Pass, which cannot be used to reconstruct a session.
struct WeeklyAssignment: Equatable {
    enum Position: String, CaseIterable {
        case goalkeeper, defender, fullback, midfielder, winger, striker
        var label: String {
            switch self {
            case .goalkeeper: return "Τερματοφύλακας"
            case .defender: return "Αμυντικός"
            case .fullback: return "Πλάγιος αμυντικός"
            case .midfielder: return "Μέσος"
            case .winger: return "Εξτρέμ"
            case .striker: return "Επιθετικός"
            }
        }
        var art: String {
            switch self {
            case .fullback: return "defender"
            case .winger, .striker: return "forward"
            default: return rawValue
            }
        }
    }

    let monday: Date
    let position: Position?
    let fixed: Bool
    let version: Int?
    let title, objective: String?
    let size: Int?

    private static var calendar: Calendar {
        var calendar = Calendar(identifier:.gregorian)
        calendar.timeZone = TimeZone(identifier:"Asia/Nicosia")!
        return calendar
    }
    private static func formatter(_ format: String) -> DateFormatter {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier:"en_US_POSIX")
        formatter.calendar = calendar
        formatter.timeZone = calendar.timeZone
        formatter.dateFormat = format
        return formatter
    }
    var date: String { Self.formatter("dd.MM.yyyy").string(from:monday) }

    private static func number(_ value: Any?) -> Int? {
        guard let n = value as? NSNumber, CFGetTypeID(n) != CFBooleanGetTypeID(),
              !["d","f"].contains(String(cString:n.objCType)) else { return nil }
        return Int(n.stringValue)
    }

    private static func line(_ value: Any?,_ limit: Int) -> String? {
        guard let s = value as? String, !s.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
              s.utf16.count <= limit, s.rangeOfCharacter(from:.controlCharacters) == nil,
              s.rangeOfCharacter(from:CharacterSet(charactersIn:"<>\u{2028}\u{2029}")) == nil
        else { return nil }
        return s
    }
    private static func missing(_ value: Any?) -> Bool { value == nil || value is NSNull }

    private static func read(_ row: [String:Any], selected: Position?) -> WeeklyAssignment? {
        let parse = formatter("yyyy-MM-dd")
        guard let stamp = line(row["week_start"],10), let monday = parse.date(from:stamp),
              parse.string(from:monday) == stamp, calendar.component(.weekday,from:monday) == 2,
              let fixed = PlayerProgress.boolean(row["fixed_position"]) else { return nil }
        let position = (row["position"] as? String).flatMap(Position.init(rawValue:))
        guard position != nil || (!fixed && missing(row["position"])), selected == nil || position == selected
        else { return nil }
        if missing(row["version"]) {
            guard missing(row["title"]), missing(row["objective"]), missing(row["size"]) else { return nil }
            return Self(monday:monday,position:position,fixed:fixed,version:nil,title:nil,objective:nil,size:nil)
        }
        guard position != nil, let version = number(row["version"]), (1...2147483647).contains(version),
              let size = number(row["size"]), [5,7,9,11].contains(size),
              let title = line(row["title"],96), let goal = line(row["objective"],240) else { return nil }
        return Self(monday:monday,position:position,fixed:fixed,version:version,title:title,objective:goal,size:size)
    }
    static func preview(_ row: [String:Any], selected: Position?) -> WeeklyAssignment? {
        guard missing(row["code"]), missing(row["expires_at"]) else { return nil }
        return read(row,selected:selected)
    }

    struct Pass {
        let code: String
        let expires: Date
        private let deadline: TimeInterval
        fileprivate init(code: String, expires: Date, now: Date) {
            self.code = code
            self.expires = expires
            deadline = ProcessInfo.processInfo.systemUptime + expires.timeIntervalSince(now)
        }
        var remaining: Int {
            let time = min(expires.timeIntervalSinceNow,deadline - ProcessInfo.processInfo.systemUptime)
            return max(0,Int(ceil(time)))
        }
        var grouped: String {
            stride(from:0,to:16,by:4).map { String(code.dropFirst($0).prefix(4)) }.joined(separator:" ")
        }
    }

    func verify(_ row: [String:Any], now: Date = Date()) -> Pass? {
        guard version != nil, Self.read(row,selected:position) == self,
              let code = row["code"] as? String, code.utf8.count == 16,
              code.utf8.allSatisfy({ (48...57).contains($0) || (65...70).contains($0) }),
              let raw = Self.line(row["expires_at"],48),
              raw.range(of:#"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,9})?(Z|[+-][0-9]{2}:[0-9]{2})$"#,
                        options:.regularExpression) != nil,
              let end = Self.calendar.date(byAdding:.day,value:7,to:monday)
        else { return nil }
        let fractional = ISO8601DateFormatter()
        fractional.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        guard let expires = fractional.date(from:raw) ?? ISO8601DateFormatter().date(from:raw),
              now >= monday, expires > now, expires.timeIntervalSince(now) <= 300, expires <= end else { return nil }
        return Pass(code:code,expires:expires,now:now)
    }
}
