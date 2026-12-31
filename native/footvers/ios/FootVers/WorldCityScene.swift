import SwiftUI
import SceneKit
import ImageIO
import MetalKit

// Load the matching pair once, away from the render thread. A directly
// supplied Metal texture keeps the FVU1 top row and its sRGB colour space.
private struct CityAtlas {
    let coordinates: CityTextureCoordinates
    let texture: MTLTexture

    init?(vertices: Int) {
        guard let uv = Bundle.main.url(forResource: "limassol", withExtension: "fvu"),
              let photo = Bundle.main.url(forResource: "limassol", withExtension: "jpg"),
              let size = try? uv.resourceValues(forKeys: [.fileSizeKey]).fileSize,
              size == 8 + vertices * 4,
              let length = try? photo.resourceValues(forKeys: [.fileSizeKey]).fileSize,
              (1...33_554_432).contains(length),
              let uvData = try? Data(contentsOf: uv, options: .mappedIfSafe),
              let pairs = CityTextureCoordinates(uvData, vertices: vertices),
              let jpeg = try? Data(contentsOf: photo, options: .mappedIfSafe),
              let source = CGImageSourceCreateWithData(jpeg as CFData, nil),
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              properties[kCGImagePropertyPixelWidth] as? Int == 4096,
              properties[kCGImagePropertyPixelHeight] as? Int == 4096,
              let device = MTLCreateSystemDefaultDevice() else { return nil }
        let loader = MTKTextureLoader(device: device)
        let options: [MTKTextureLoader.Option: Any] = [
            .origin: MTKTextureLoader.Origin.topLeft.rawValue,
            .SRGB: true, .generateMipmaps: true
        ]
        guard let atlas = try? loader.newTexture(data: jpeg, options: options),
              atlas.width == 4096, atlas.height == 4096, atlas.mipmapLevelCount > 1 else { return nil }
        coordinates = pairs
        texture = atlas
    }
}

// Only static public geometry is shared. The renderer never receives a user,
// a token, a business, a private position or a media reference.
@MainActor
final class CityGeometry: ObservableObject {
    static let shared = CityGeometry()
    @Published private(set) var model: SCNGeometry?
    @Published private(set) var failed = false
    private var started = false
    // SceneKit accepts a 2:1 equirectangular image for the background.
    // Keep the solid horizon as the no-texture and low-memory fallback.
    private(set) var sky: UIImage?

    func prepare() async {
        guard !started else { return }
        started = true
        let result = await Task.detached(priority: .userInitiated) { () -> (CityMesh, CityAtlas?)? in
            guard let mesh = CityMesh.bundled() else { return nil }
            return (mesh, CityAtlas(vertices: mesh.count))
        }.value
        guard let (mesh, atlas) = result else { failed = true; return }
        let vertices = SCNGeometrySource(data: mesh.data, semantic: .vertex, vectorCount: mesh.count,
                                         usesFloatComponents: true, componentsPerVector: 3, bytesPerComponent: 4,
                                         dataOffset: 48, dataStride: 16)
        let colors = SCNGeometrySource(data: mesh.colors, semantic: .color, vectorCount: mesh.count,
                                      usesFloatComponents: true, componentsPerVector: 4, bytesPerComponent: 4,
                                      dataOffset: 0, dataStride: 16)
        let faces = SCNGeometryElement(indices: Array(0..<UInt32(mesh.count)), primitiveType: .triangles)
        var sources = [vertices, colors]
        let finish = SCNMaterial()
        finish.lightingModel = .constant
        finish.diffuse.contents = UIColor.white
        finish.isDoubleSided = true
        if let atlas {
            sources.append(SCNGeometrySource(data: atlas.coordinates.pairs, semantic: .texcoord,
                                            vectorCount: mesh.count, usesFloatComponents: true,
                                            componentsPerVector: 2, bytesPerComponent: 4, dataOffset: 0, dataStride: 8))
            // Modulate the baked vertex pigment. Neutral texels stay white.
            let detail = finish.multiply
            detail.contents = atlas.texture
            detail.mappingChannel = 0
            detail.wrapS = .clamp
            detail.wrapT = .clamp
            detail.minificationFilter = .linear
            detail.magnificationFilter = .linear
            detail.mipFilter = .linear
            detail.maxAnisotropy = 8
            if !ProcessInfo.processInfo.isLowPowerModeEnabled,
               let url = Bundle.main.url(forResource: "sky", withExtension: "jpg"),
               let bytes = try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize,
               (1...1_048_576).contains(bytes),
               let panorama = UIImage(contentsOfFile: url.path),
               let raster = panorama.cgImage, raster.width == 2048, raster.height == 1024 {
                sky = panorama
            }
        }
        let city = SCNGeometry(sources: sources, elements: [faces])
        city.materials = [finish]
        model = city
    }
}

@MainActor
struct WorldCityScene: UIViewRepresentable {
    let model: SCNGeometry
    @Binding var lens: CityLens
    @Binding var navigating: Bool

    func makeCoordinator() -> Navigation { Navigation($lens, $navigating) }

    func makeUIView(context: Context) -> SCNView {
        let view = SCNView(frame: .zero)
        view.isOpaque = true
        view.isAccessibilityElement = false
        view.antialiasingMode = .multisampling4X
        view.rendersContinuously = false
        let scene = SCNScene()
        let horizon = UIColor(red: 0.76, green: 0.815, blue: 0.85, alpha: 1)
        scene.background.contents = horizon
        if let sky = CityGeometry.shared.sky { scene.background.contents = sky }
        scene.fogColor = horizon
        scene.fogDensityExponent = 2
        let district = SCNNode(geometry: model)
        // The FVW asset uses east / north / up. SceneKit uses Y for up.
        district.eulerAngles.x = -.pi / 2
        scene.rootNode.addChildNode(district)
        let optics = SCNCamera()
        optics.projectionDirection = .horizontal
        optics.fieldOfView = CGFloat(CityLens.field)
        optics.zNear = 0.4
        optics.zFar = 5000
        let eye = SCNNode()
        eye.camera = optics
        scene.rootNode.addChildNode(eye)
        view.scene = scene
        view.pointOfView = eye
        context.coordinator.attach(view)
        return view
    }

    func updateUIView(_ view: SCNView, context: Context) {
        let navigation = context.coordinator
        guard navigation.last != lens, let eye = view.pointOfView else { return }
        navigation.last = lens
        let x = lens.east, z = -lens.north
        let horizontal = lens.distance * cos(lens.pitch)
        let dx = sin(lens.bearing), dz = -cos(lens.bearing)
        SCNTransaction.begin()
        SCNTransaction.disableActions = true
        // Scale the near plane for fine pitch markings at distant zoom levels.
        eye.camera?.zNear = max(1, lens.distance * 0.06)
        // Scale atmospheric perspective with zoom, keeping the focus and the
        // entire overhead map clear. Native place labels sit above this scene.
        view.scene?.fogStartDistance = lens.flat ? 5000 : CGFloat(lens.distance * 1.08)
        view.scene?.fogEndDistance = lens.flat ? 5001 : CGFloat(lens.distance * 3.55)
        eye.position = SCNVector3(Float(x - dx * horizontal), Float(lens.distance * sin(lens.pitch)), Float(z - dz * horizontal))
        eye.look(at: SCNVector3(Float(x), 0, Float(z)), up: SCNVector3(Float(dx), 0, Float(dz)),
                 localFront: SCNVector3(0, 0, -1))
        SCNTransaction.commit()
        view.setNeedsDisplay()
    }

    static func dismantleUIView(_ view: SCNView, coordinator: Navigation) {
        view.pointOfView = nil
        view.scene = nil
    }

    @MainActor
    final class Navigation: NSObject, UIGestureRecognizerDelegate {
        @Binding private var lens: CityLens
        @Binding private var navigating: Bool
        private var gestures = Set<ObjectIdentifier>()
        var last: CityLens?

        init(_ value: Binding<CityLens>, _ moving: Binding<Bool>) {
            _lens = value
            _navigating = moving
        }

        private func track(_ gesture: UIGestureRecognizer) {
            let key = ObjectIdentifier(gesture)
            switch gesture.state {
            case .began, .changed: gestures.insert(key)
            default: gestures.remove(key)
            }
            let moving = !gestures.isEmpty
            if navigating != moving { navigating = moving }
        }

        func attach(_ view: UIView) {
            let pan = UIPanGestureRecognizer(target: self, action: #selector(move(_:)))
            let pinch = UIPinchGestureRecognizer(target: self, action: #selector(scale(_:)))
            let turn = UIRotationGestureRecognizer(target: self, action: #selector(orbit(_:)))
            for gesture in [pan, pinch, turn] as [UIGestureRecognizer] {
                gesture.delegate = self
                view.addGestureRecognizer(gesture)
            }
        }

        func gestureRecognizer(_ gestureRecognizer: UIGestureRecognizer,
                               shouldRecognizeSimultaneouslyWith other: UIGestureRecognizer) -> Bool {
            gestureRecognizer.view === other.view
        }

        @objc private func move(_ action: UIPanGestureRecognizer) {
            track(action)
            guard let view = action.view, view.bounds.width > 0 else { return }
            let delta = action.translation(in: view)
            let scale = lens.width / Double(view.bounds.width)
            lens.pan(right: -Double(delta.x) * scale, forward: Double(delta.y) * scale / sin(lens.pitch))
            action.setTranslation(.zero, in: view)
        }

        @objc private func scale(_ action: UIPinchGestureRecognizer) {
            track(action)
            lens.zoom(Double(action.scale))
            action.scale = 1
        }

        @objc private func orbit(_ action: UIRotationGestureRecognizer) {
            track(action)
            lens.rotate(-Double(action.rotation))
            action.rotation = 0
        }
    }
}
