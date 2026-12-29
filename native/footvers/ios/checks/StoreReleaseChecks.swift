import Foundation

// Run with AppStoreRelease.swift. No account, app installation or store lookup.
@main
struct StoreReleaseChecks {
    static func main() throws {
        let product = "cy.lefteria.footvers"
        let os = OperatingSystemVersion(majorVersion: 17, minorVersion: 5, patchVersion: 0)
        let id = "1234567890"
        let app = AppStoreRelease(expected: product, identifier: product, storeID: id, installedVersion: "2.9")!
        precondition(AppStoreRelease(expected: product, identifier: "other", storeID: id, installedVersion: "2.9") == nil)
        precondition(AppStoreRelease.storeID("0") == nil && AppStoreRelease.storeID("1234567890?query") == nil)
        precondition(AppStoreRelease.country("CYP") == "CY" && AppStoreRelease.country("GRC") == "GR")
        precondition(app.storeURL.absoluteString == "https://apps.apple.com/app/id1234567890")
        func check(_ version: String, _ minimum: String = "17.0", bundle: String? = nil,
                   track: String = "1234567890") throws -> AppStoreRelease.Availability {
            let item = """
            {"resultCount":1,"results":[{"trackId":\(track),"bundleId":"\(bundle ?? product)",
              "kind":"software","minimumOsVersion":"\(minimum)","version":"\(version)"}]}
            """
            return try app.availability(data: Data(item.utf8), system: os)
        }
        let current = try check("2.9.0")
        let older = try check("2.8.12")
        let newer = try check("2.10")
        let unsupported = try check("3.0","18.0")
        let missing = try app.availability(data: Data(#"{"resultCount":0,"results":[]}"#.utf8), system: os)
        precondition(current == .current && older == .current && newer == .newer("2.10"))
        precondition(unsupported == .incompatible("18.0") && missing == .unlisted)
        precondition((try? check("3.1", bundle: "other")) == nil)
        precondition((try? check("3.1", track: "1234567891")) == nil)
        precondition((try? check("3.beta")) == nil)
        print("\(product) Apple release checks passed")
    }
}
