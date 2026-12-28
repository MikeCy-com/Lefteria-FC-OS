import SwiftUI

struct CitySign: Identifiable {
    let id: CitySelection
    let name: String
    let copy: String?
    let anchor: CityPoint
}

extension WorldSnapshot {
    // All callers pass the business from this snapshot. An ad is optional
    // and never creates a venue in the absence of its active paid listing.
    func selection(for business: WorldBusiness) -> CitySelection? {
        let now = clock.now
        guard listings, deliveryCurrent,
              let listing = business.live("listing", at: now) else { return nil }
        var offer: CitySelection.Offer?
        if ads, !business.mine, let ad = business.live("ad", at: now),
           !ad.copy.trimmed.isEmpty, let delivery = ad.delivery_id {
            offer = .init(campaign: .init(id: ad.id, revision: ad.revision), delivery: delivery)
        }
        return CitySelection(venue: .init(id: business.id, revision: business.revision),
                             listing: .init(id: listing.id, revision: listing.revision), offer: offer)
    }

    func sign(for business: WorldBusiness) -> CitySign? {
        guard let point = business.point?.city, let selection = selection(for: business) else { return nil }
        var copy: String?
        if let offer = selection.offer {
            guard let active = business.live("ad", at: clock.now),
                  active.id == offer.campaign.id, active.revision == offer.campaign.revision,
                  active.delivery_id == offer.delivery else { return nil }
            copy = active.copy
        }
        return CitySign(id: selection, name: business.name, copy: copy, anchor: point)
    }
}

struct CitySignPosition: Identifiable {
    var id: CitySelection { sign.id }
    let sign: CitySign
    let frame: CGRect
    let selected: Bool
}

// Map signage never owns an exposure or click reporter. Activating a board
// only asks the map to validate the current selection and reveal the card.
struct WorldCitySign: View {
    let placement: CitySignPosition
    let select: (CitySelection) -> Void

    private var sign: CitySign { placement.sign }
    private var accent: Color { placement.selected ? .white : gold }
    private var plate: RoundedRectangle { RoundedRectangle(cornerRadius: 9, style: .continuous) }

    private func advert(_ copy: String) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: 5) {
                Image(systemName: "megaphone.fill")
                Text("ΔΙΑΦΗΜΙΣΗ").tracking(0.7)
                Spacer(minLength: 0)
                Image(systemName: "arrow.up.right.circle.fill").font(.system(size: 14))
            }
            .font(.system(size: 10, weight: .bold)).foregroundStyle(accent)
            Text(sign.name).font(.system(size: 15, weight: .bold)).lineLimit(1)
            Text(copy).font(.system(size: 12, weight: .medium)).lineLimit(2)
                .foregroundStyle(Color.white.opacity(0.92))
            Spacer(minLength: 0)
        }
        .multilineTextAlignment(.leading)
        .foregroundStyle(Color.white)
        .padding(.horizontal, 11).padding(.vertical, 9)
        .background {
            LinearGradient(colors: [Color.white.opacity(0.12), .clear, gold.opacity(0.17)],
                           startPoint: .topLeading, endPoint: .bottomTrailing)
        }
        .overlay(alignment: .bottom) {
            Capsule().fill(accent).frame(width: 42, height: 2).padding(.bottom, 4)
        }
    }

    private var listing: some View {
        VStack(spacing: 1) {
            Text("Χορηγούμενος χώρος").font(.system(size: 10, weight: .medium)).foregroundStyle(gold)
            Text(sign.name).font(.system(size: 13, weight: .bold)).foregroundStyle(.white)
        }
        .lineLimit(1).padding(.horizontal, 5)
    }

    var body: some View {
        let frame = placement.frame
        let label = sign.copy.map { "Διαφήμιση · \(sign.name) · \($0)" } ?? "Χορηγούμενος χώρος · \(sign.name)"
        return Button { select(sign.id) } label: {
            Group {
                if let copy = sign.copy { advert(copy) }
                else { listing }
            }
            .frame(width: frame.width, height: frame.height)
            .background(Color.black.opacity(0.97))
            .clipShape(plate)
            .overlay { plate.strokeBorder(accent, lineWidth: placement.selected ? 2 : 1) }
            .background(alignment: .bottom) {
                VStack(spacing: 0) {
                    Rectangle().fill(accent).frame(width: 3, height: CitySignLayout.stalk)
                    Ellipse().fill(accent).frame(width: 13, height: 6).offset(y: -3)
                }.offset(y: CitySignLayout.stalk + 6)
            }
            .shadow(color: .black.opacity(0.48), radius: 3, y: 3)
        }
        .buttonStyle(.plain)
        .accessibilityLabel(label)
        .accessibilityHint(sign.copy == nil ? "Εμφάνιση κάρτας χώρου" : "Εμφάνιση κάρτας διαφήμισης")
        .accessibilityAddTraits(placement.selected ? .isSelected : [])
        .position(x: frame.midX, y: frame.midY)
    }
}
