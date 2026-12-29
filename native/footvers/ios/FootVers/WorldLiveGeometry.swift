import ARKit
import CoreVideo
import SceneKit

// Consume a sampled frame synchronously. No ARFrame, camera texture,
// depth buffer or confidence map escapes the call.
extension LiveScanCloud {
    private static func xyz(_ column: SIMD4<Float>) -> Point {
        Point(column.x, column.y, column.z)
    }

    mutating func integrate(_ frame: ARFrame) -> (measured: Bool, depth: Bool, surface: LiveScanSurface?) {
        let pose = frame.camera.transform.columns
        let eye = Self.xyz(pose.3)
        var measured = false
        if let features = frame.rawFeaturePoints {
            let points = features.points
            let step = max(1, (points.count + 1023) / 1024)
            for i in stride(from: 0, to: points.count, by: step) {
                if add(points[i], from: eye) { measured = true }
            }
        }
        guard let scene = frame.sceneDepth, let confidence = scene.confidenceMap else { return (measured, false, nil) }
        let map = scene.depthMap
        let width = CVPixelBufferGetWidth(map), height = CVPixelBufferGetHeight(map)
        let depthBytes = CVPixelBufferGetBytesPerRow(map)
        let confidenceBytes = CVPixelBufferGetBytesPerRow(confidence)
        guard (1...4096).contains(width), (1...4096).contains(height),
              CVPixelBufferGetPixelFormatType(map) == kCVPixelFormatType_DepthFloat32,
              CVPixelBufferGetPixelFormatType(confidence) == kCVPixelFormatType_OneComponent8,
              CVPixelBufferGetWidth(confidence) == width, CVPixelBufferGetHeight(confidence) == height,
              depthBytes >= width * MemoryLayout<Float>.stride, confidenceBytes >= width,
              CVPixelBufferLockBaseAddress(map, .readOnly) == kCVReturnSuccess else { return (measured, false, nil) }
        defer { CVPixelBufferUnlockBaseAddress(map, .readOnly) }
        guard CVPixelBufferLockBaseAddress(confidence, .readOnly) == kCVReturnSuccess else { return (measured, false, nil) }
        defer { CVPixelBufferUnlockBaseAddress(confidence, .readOnly) }
        guard let depths = CVPixelBufferGetBaseAddress(map), let scores = CVPixelBufferGetBaseAddress(confidence)
        else { return (measured, false, nil) }

        let k = frame.camera.intrinsics.columns
        let size = frame.camera.imageResolution
        let calibration = LiveDepthCamera(
            focal: SIMD2(k.0.x, k.1.y), centre: SIMD2(k.2.x, k.2.y),
            scale: SIMD2(Float(size.width) / Float(width), Float(size.height) / Float(height)),
            right: Self.xyz(pose.0), up: Self.xyz(pose.1), back: Self.xyz(pose.2), origin: eye)
        let step = max(1, (max(width, height) + 31) / 32)
        var sampled = false
        for y in stride(from: step / 2, to: height, by: step) {
            let row = depths.advanced(by: y * depthBytes).assumingMemoryBound(to: Float.self)
            let score = scores.advanced(by: y * confidenceBytes).assumingMemoryBound(to: UInt8.self)
            for x in stride(from: step / 2, to: width, by: step) {
                if let p = calibration.world(x: x, y: y, depth: row[x], confidence: score[x]),
                   add(p, from: eye) { sampled = true }
            }
        }
        let surface = LiveScanSurface(width: width, height: height, camera: calibration) { x, y in
            let row = depths.advanced(by: y * depthBytes).assumingMemoryBound(to: Float.self)
            let score = scores.advanced(by: y * confidenceBytes).assumingMemoryBound(to: UInt8.self)
            return (row[x], score[x])
        }
        return (measured || sampled, sampled, surface)
    }

    // Render measured vertices in the AR camera's own world coordinate
    // system. SceneKit keeps them aligned between sampled frames.
    @MainActor func overlay() -> SCNGeometry? {
        guard !vertices.isEmpty else { return nil }
        let source = SCNGeometrySource(vertices: vertices.map { SCNVector3($0.x, $0.y, $0.z) })
        let element = SCNGeometryElement(indices: vertices.indices.map { UInt16($0) }, primitiveType: .point)
        element.pointSize = 0.012
        element.minimumPointScreenSpaceRadius = 1.4
        element.maximumPointScreenSpaceRadius = 3.2
        let geometry = SCNGeometry(sources: [source], elements: [element])
        let material = SCNMaterial()
        material.lightingModel = .constant
        material.diffuse.contents = UIColor.systemYellow
        geometry.materials = [material]
        return geometry
    }
}

extension LiveScanSurface {
    @MainActor func overlay() -> SCNGeometry {
        let source = SCNGeometrySource(vertices: vertices.map { SCNVector3($0.x, $0.y, $0.z) })
        let element = SCNGeometryElement(indices: indices, primitiveType: .triangles)
        let geometry = SCNGeometry(sources: [source], elements: [element])
        let material = SCNMaterial()
        material.lightingModel = .constant
        material.diffuse.contents = UIColor.systemMint
        material.transparency = 0.27
        material.isDoubleSided = true
        material.writesToDepthBuffer = false
        geometry.materials = [material]
        return geometry
    }
}
