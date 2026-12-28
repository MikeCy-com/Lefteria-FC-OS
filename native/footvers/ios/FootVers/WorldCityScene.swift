import SwiftUI
import SceneKit

// Only static public geometry is shared. The renderer never receives a user,
// a token, a business, a private position or a media reference.
@MainActor
final class CityGeometry: ObservableObject {
    static let shared = CityGeometry()
    @Published private(set) var model: SCNGeometry?
    @Published private(set) var failed = false
    private var started = false

    func prepare() async {
        guard !started else { return }
        started = true
        let result = await Task.detached(priority: .userInitiated) { CityMesh.bundled() }.value
        guard let mesh = result else { failed = true; return }
        let vertices = SCNGeometrySource(data: mesh.data, semantic: .vertex, vectorCount: mesh.count,
                                         usesFloatComponents: true, componentsPerVector: 3, bytesPerComponent: 4,
                                         dataOffset: 48, dataStride: 16)
        let colors = SCNGeometrySource(data: mesh.colors, semantic: .color, vectorCount: mesh.count,
                                      usesFloatComponents: true, componentsPerVector: 4, bytesPerComponent: 4,
                                      dataOffset: 0, dataStride: 16)
        let faces = SCNGeometryElement(indices: Array(0..<UInt32(mesh.count)), primitiveType: .triangles)
        let city = SCNGeometry(sources: [vertices, colors], elements: [faces])
        let finish = SCNMaterial()
        finish.lightingModel = .constant
        finish.diffuse.contents = UIColor.white
        finish.isDoubleSided = true
        city.materials = [finish]
        model = city
    }
}

@MainActor
struct WorldCityScene: UIViewRepresentable {
    let model: SCNGeometry
    @Binding var lens: CityLens

    func makeCoordinator() -> Navigation { Navigation($lens) }

    func makeUIView(context: Context) -> SCNView {
        let view = SCNView(frame: .zero)
        view.isOpaque = true
        view.isAccessibilityElement = false
        view.antialiasingMode = .multisampling4X
        view.rendersContinuously = false
        let scene = SCNScene()
        scene.background.contents = UIColor(red: 0.045, green: 0.097, blue: 0.125, alpha: 1)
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
        var last: CityLens?

        init(_ value: Binding<CityLens>) { _lens = value }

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
            guard let view = action.view, view.bounds.width > 0 else { return }
            let delta = action.translation(in: view)
            let scale = lens.width / Double(view.bounds.width)
            lens.pan(right: -Double(delta.x) * scale, forward: Double(delta.y) * scale / sin(lens.pitch))
            action.setTranslation(.zero, in: view)
        }

        @objc private func scale(_ action: UIPinchGestureRecognizer) {
            lens.zoom(Double(action.scale))
            action.scale = 1
        }

        @objc private func orbit(_ action: UIRotationGestureRecognizer) {
            lens.rotate(-Double(action.rotation))
            action.rotation = 0
        }
    }
}
