using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    // The three material references are an explicit kit-only allowlist. It is
    // unsafe to infer the shirt from renderer order or a name such as "body".
    [DisallowMultipleComponent, RequireComponent(typeof(Animator), typeof(PlayerAnimationController))]
    public sealed class PlayerAppearance : MonoBehaviour
    {
        [SerializeField] internal Material shirt, shorts, socks;
        [SerializeField, HideInInspector] internal SkinnedMeshRenderer footwear;
        [SerializeField, HideInInspector] internal Mesh fittedBoots;
        [SerializeField] private Color home = new Color32(209, 27, 54, 255);
        [SerializeField] private Color homeShorts = new Color32(124, 17, 40, 255);
        [SerializeField] private Color away = new Color32(24, 93, 226, 255);
        [SerializeField] private Color awayShorts = new Color32(14, 41, 106, 255);

        private Renderer[] surfaces;
        internal PlayerAnimationController Motion { get; private set; }
        internal int TriangleCount { get; private set; }
        private static readonly int BaseColour = Shader.PropertyToID("_BaseColor");
        private static readonly int Colour = Shader.PropertyToID("_Color");

        // The bundled PlayerX shader uses a single atlas and dedicated dye inputs.
        // Never set the base colour of this atlas. That would recolour the face.
        internal static void DressAcademy(SkinnedMeshRenderer body, Color jersey, Color trim)
        {
            // Academy materials are unique per athlete. The separate hair renderer
            // and the single-pass quality variant share this same athlete material.
            var kit = body.sharedMaterial;
            kit.SetColor("_Jersey", jersey);
            kit.SetColor("_Trim", trim);
            var block = new MaterialPropertyBlock();
            body.GetPropertyBlock(block);
            block.SetColor("_Jersey", jersey);
            block.SetColor("_Trim", trim);
            body.SetPropertyBlock(block);
        }

        internal void CheckSource()
        {
            var animator = GetComponent<Animator>();
            if (!enabled || !gameObject.activeSelf || !animator || !animator.enabled || !animator.avatar ||
                !animator.avatar.isValid || !animator.avatar.isHuman || !animator.runtimeAnimatorController ||
                !GetComponent<PlayerAnimationController>() || !GetComponent<PlayerAnimationController>().enabled ||
                GetComponentsInChildren<Animator>(true).Length != 1 || transform.localScale != Vector3.one)
                throw new InvalidOperationException("Use one active, unit-scale Humanoid root with an Avatar and controller.");
            if (!shirt || !shorts || !socks || shirt == shorts || shirt == socks || shorts == socks)
                throw new InvalidOperationException("Assign separate materials for the shirt, shorts and socks.");
            var map = Resources.Load<Texture2D>(FootballerData.Decoded.BootMap);
            var pair = footwear ? footwear.sharedMaterial : null;
            if (!map || !footwear || !footwear.transform.IsChildOf(transform) || !pair || pair.mainTexture != map ||
                pair == shirt || pair == shorts || pair == socks || !fittedBoots || footwear.sharedMesh != fittedBoots ||
                fittedBoots.vertexCount != 2*FootballerData.Decoded.BootVertices || fittedBoots.subMeshCount != 1 ||
                fittedBoots.GetIndexCount(0) != 6*FootballerData.Decoded.BootFaces || fittedBoots.bindposeCount != 2)
                throw new InvalidOperationException("Rebuild the reviewed prefab with its dedicated PlayerX boot renderer.");
            // A player clone must never add physics, scripts, cameras or event handlers to the drill.
            foreach (var component in GetComponentsInChildren<Component>(true))
                if (!(component is Transform || component is MeshFilter || component is MeshRenderer ||
                      component is SkinnedMeshRenderer || component is Animator || component == this ||
                      component == GetComponent<PlayerAnimationController>()))
                    throw new InvalidOperationException("Use a visual-only prefab without gameplay or extra components.");
            PlayerAnimationController.CheckClips(animator.runtimeAnimatorController.animationClips);
        }

        // The same initializer is used by the prefab builder and by every outfield slot.
        public void Configure(int number, bool isAway)
        {
            CheckSource();
            var dimensions = HumanoidMotion.Dimensions(number, isAway);
            transform.localScale = new Vector3(dimensions.width, dimensions.height, dimensions.width);
            Dress(isAway);
            Motion = GetComponent<PlayerAnimationController>();
            Motion.Bind();
            var feet = footwear.bones;
            if (feet.Length!=2 || feet[0]!=Motion.Bones[10] || feet[1]!=Motion.Bones[13])
                throw new InvalidOperationException("PlayerX boots must follow the mapped left and right feet.");
        }

        internal void Dress(bool isAway)
        {
            TriangleCount = 0;
            surfaces = GetComponentsInChildren<Renderer>(true);
            var block = new MaterialPropertyBlock();
            long triangles = 0;
            int clothing = 0;
            bool hasOtherSurfaces = false;
            foreach (var surface in surfaces)
            {
                if (!surface.enabled || !surface.gameObject.activeInHierarchy)
                    throw new InvalidOperationException("Only a single, visible full-detail model may be assigned.");
                var body = surface as SkinnedMeshRenderer;
                var mesh = body ? body.sharedMesh : surface.GetComponent<MeshFilter>()?.sharedMesh;
                var materials = surface.sharedMaterials;
                if (!mesh || mesh.subMeshCount == 0 || materials.Length != mesh.subMeshCount)
                    throw new InvalidOperationException("Missing mesh or a material for a submesh.");
                if (body)
                {
                    if (body.bones.Length == 0 || body.bones.Length != mesh.bindposeCount)
                        throw new InvalidOperationException("Skinned mesh must have a complete bind pose.");
                    foreach (var bone in body.bones)
                        if (!bone || !bone.IsChildOf(transform))
                            throw new InvalidOperationException("All skin bones must belong to this player.");
                    body.quality = SkinQuality.Bone4;
                }
                surface.shadowCastingMode = ShadowCastingMode.On;
                surface.receiveShadows = true;
                for (int i = 0; i < materials.Length; ++i)
                {
                    var mat = materials[i];
                    if (!mat || !mat.shader || !mat.shader.isSupported || mesh.GetTopology(i) != MeshTopology.Triangles ||
                        mesh.GetIndexCount(i) == 0)
                        throw new InvalidOperationException("Incomplete player surface or unsupported shader.");
                    int faces = checked((int)(mesh.GetIndexCount(i) / 3));
                    TriangleCount = checked(TriangleCount + faces);
                    if (body) triangles += faces;
                    if (body==footwear) continue;
                    int piece = mat == shirt ? 1 : mat == shorts ? 2 : mat == socks ? 4 : 0;
                    if (piece == 0) { hasOtherSurfaces = true; continue; }
                    int id = mat.HasColor(BaseColour) ? BaseColour : Colour;
                    if (!body || !mat.HasColor(id))
                        throw new InvalidOperationException("Kit requires skinned, tintable material slots.");
                    clothing |= piece;
                    var dye = piece == 2 ? (isAway ? awayShorts : homeShorts) : (isAway ? away : home);
                    surface.GetPropertyBlock(block, i);
                    block.SetColor(id, dye);
                    surface.SetPropertyBlock(block, i);
                }
            }
            if (clothing != 7 || !hasOtherSurfaces || triangles < VisualBudget.BodyTriangles)
                throw new InvalidOperationException("Check the separate kit, non-kit surfaces and full-detail skinned geometry.");
        }

        internal void Show(bool visible)
        {
            foreach (var surface in surfaces) surface.enabled = visible;
        }

        internal bool IsVisible(bool visible)
        {
            foreach (var surface in surfaces)
                if (!surface || !surface.gameObject.activeInHierarchy || surface.enabled != visible ||
                    surface.shadowCastingMode != ShadowCastingMode.On)
                    return false;
            return true;
        }
    }
}
