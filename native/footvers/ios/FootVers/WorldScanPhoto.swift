import CoreTransferable
import Foundation
import ImageIO
import UniformTypeIdentifiers
import CoreGraphics

// Reads only explicitly picked files, one at a time. The imported file URL
// is valid only inside the transfer callback and is never retained.
struct WorldScanPhoto: Transferable {
    let jpeg: Data
    let preview: CGImage

    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(importedContentType: .image) { file in
            try Task.checkCancellation()
            return try autoreleasepool { try prepare(file.file) }
        }
    }

    private static func prepare(_ file: URL) throws -> Self {
        guard let size = try file.resourceValues(forKeys: [.fileSizeKey]).fileSize,
              (1...67_108_864).contains(size),
              let source = CGImageSourceCreateWithURL(file as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary)
        else { throw ClientFailure.invalidInput }
        return try prepare(source)
    }

    // The camera path works entirely in memory. Orientation is applied before
    // cropping, and both sources go through the same metadata-free encoder.
    static func camera(_ bytes: Data) throws -> Self {
        guard (1...67_108_864).contains(bytes.count),
              let source = CGImageSourceCreateWithData(bytes as CFData, [kCGImageSourceShouldCache: false] as CFDictionary)
        else { throw ClientFailure.invalidInput }
        return try autoreleasepool { try prepare(source) }
    }

    private static func prepare(_ source: CGImageSource) throws -> Self {
        guard let type = CGImageSourceGetType(source),
              [UTType.jpeg.identifier, UTType.heic.identifier, UTType.png.identifier].contains(type as String),
              let metadata = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let w = metadata[kCGImagePropertyPixelWidth] as? Int,
              let h = metadata[kCGImagePropertyPixelHeight] as? Int, ScanCrop(w, h) != nil,
              w * h <= 100_000_000 else { throw ClientFailure.invalidInput }
        let edge = min(max(w, h), max(3840, Int(ceil(Double(max(w, h)) * 2160 / Double(min(w, h)))) + 8))
        guard let bitmap = CGImageSourceCreateThumbnailAtIndex(source, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceCreateThumbnailWithTransform: true,
                kCGImageSourceThumbnailMaxPixelSize: edge
              ] as CFDictionary),
              let crop = ScanCrop(bitmap.width, bitmap.height),
              let cut = bitmap.cropping(to: crop.source),
              let colors = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: crop.width, height: crop.height, bitsPerComponent: 8,
                                      bytesPerRow: 0, space: colors, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)
        else { throw ClientFailure.invalidInput }
        context.interpolationQuality = .high
        context.draw(cut, in: CGRect(x: 0, y: 0, width: crop.width, height: crop.height))
        guard let clean = context.makeImage() else { throw ClientFailure.invalidInput }

        for quality in [0.92, 0.84, 0.75, 0.65, 0.54] {
            try Task.checkCancellation()
            if let result: Self = autoreleasepool(invoking: { encode(clean, quality: quality) }) { return result }
        }
        throw ClientFailure.invalidInput
    }

    private static func encode(_ image: CGImage, quality: Double) -> Self? {
        let data = NSMutableData()
        guard let output = CGImageDestinationCreateWithData(data, UTType.jpeg.identifier as CFString, 1, nil)
        else { return nil }
        CGImageDestinationAddImage(output, image, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
        guard CGImageDestinationFinalize(output),
              data.length <= ScanJPEG.maxBytes + 65_536,
              let jpeg = ScanJPEG.withoutMetadata(data as Data, width: image.width, height: image.height),
              let source = CGImageSourceCreateWithData(jpeg as CFData, nil),
              let preview = CGImageSourceCreateThumbnailAtIndex(source, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceThumbnailMaxPixelSize: 720
              ] as CFDictionary) else { return nil }
        return Self(jpeg: jpeg, preview: preview)
    }
}
